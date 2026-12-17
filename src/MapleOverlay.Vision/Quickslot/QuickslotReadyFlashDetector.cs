using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>One watched cell as last seen.</summary>
/// <param name="Brightness">Its mean grey level (the ready flash is found on this).</param>
/// <param name="ReadyLevel">Its level while ready, once known.</param>
/// <param name="Ready">It showed the ready flash and hasn't been seen used since.</param>
public sealed record QuickslotCellReading(string SkillId, QuickslotBox Box, double Brightness, double? ReadyLevel, bool Ready)
{
    /// <summary>The grey level the ready flash has to reach.</summary>
    public double Threshold { get; init; }

    /// <summary>The mean brightest channel, compared with <see cref="ReadyLevel"/> to see a use.</summary>
    public double Level { get; init; }

    /// <summary>The cell had been dim enough to fire on a flash when this frame arrived.</summary>
    public bool Armed { get; init; }

    /// <summary>This frame was taken as the ready flash.</summary>
    public bool Fired => Armed && Brightness >= Threshold;
}

/// <summary>
/// Watches the player's chosen quickslot cells and publishes <see cref="SkillReady"/> when one shows the
/// bright white ready flash. Each cell's mean grey level is tracked frame to frame: the flash fires once
/// when the level rises to the cell's threshold, and the cell is re-armed only after it drops back below
/// the threshold minus the re-arm margin. The optional last-5 s cooldown blink stays at or below the
/// at-rest level, far under the threshold, so it never fires. A cell is not armed until it has been seen
/// below the re-arm level, so an icon that is already bright when watching starts doesn't fire.
/// A flash that restarts before it has faded (the skill used during it, skipping its cooldown again) also fires: the
/// level falls by <see cref="RefreshRise"/> from its peak and then rises by as much. A flash is marked
/// <see cref="SkillReady.Skipped"/> when the cell hasn't gone dark since the one before.
/// From the flash on a cell is ready; when it then goes markedly dark (the cooldown overlay) for a few frames in a row,
/// even while the flash is still fading if the cell's ready level is known, it publishes <see cref="SkillUsed"/> once
/// (see <see cref="TrackUse"/>).
/// While a large part of the bar is covered (<see cref="QuickslotCoverGuard"/>) it publishes nothing: cells have to be
/// seen at rest again before they can fire, and ready cells stay ready.
/// </summary>
public sealed class QuickslotReadyFlashDetector : IDetector
{
    public const string DetectorId = "quickslot-ready-flash";

    /// <summary>How far a fading flash must fall, and then rise again, to count as a new one.</summary>
    public const double RefreshRise = 15;

    private readonly IQuickslotWatchSource _source;
    private readonly Dictionary<string, CellState> _states = new(StringComparer.Ordinal);
    private readonly QuickslotCoverGuard _guard = new();
    private QuickslotWatchConfig? _config;
    private IReadOnlyList<QuickslotBox> _barCells = [];
    private volatile bool _covered;

    /// <summary>The last frame was held back because the bar was covered, for the debug view.</summary>
    public bool Covered => _covered;

    public QuickslotReadyFlashDetector(IQuickslotWatchSource source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public string Id => DetectorId;

    private IReadOnlyList<QuickslotCellReading> _readings = [];

    /// <summary>What the last frame showed of each watched cell, for the debug view. Replaced whole every frame.</summary>
    public IReadOnlyList<QuickslotCellReading> LastCells => Volatile.Read(ref _readings);

    /// <summary>
    /// Only the quickslot region. The watched skill icons are declared by the module that lets the player
    /// pick them (the skill notifier).
    /// </summary>
    public CalibrationRequirements CalibrationRequirements { get; } = new(
        [new RegionRequirement(KnownRegions.Quickslots, "Quickslots")],
        []);

    /// <summary>The watched cells and, for the cover guard, the cells of the whole bar. Read from the current config.</summary>
    public IReadOnlyList<ClientRect>? RegionsOfInterest => QuickslotRegions.Of(_source.Current);

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);

        var config = _source.Current;
        if (!ReferenceEquals(config, _config))
        {
            ApplyConfig(config);
        }

        if (config.ExpectedFrameWidth is { } w && config.ExpectedFrameHeight is { } h
            && (frame.Width != w || frame.Height != h))
        {
            // Wrong resolution: the boxes don't point at the quickslots. Start over once it matches again.
            DisarmAll();
            _guard.Reset();
            _covered = false;
            return;
        }

        _covered = _guard.Check(frame, _barCells);

        var readings = new List<QuickslotCellReading>(config.Cells.Count);
        foreach (var cell in config.Cells)
        {
            var state = _states[cell.SkillId];
            if (!cell.Box.FitsInside(frame.Width, frame.Height))
            {
                state.Reset();
                continue;
            }

            var mean = QuickslotBrightness.MeanGrey(frame, cell.Box);
            var threshold = config.ThresholdFor(cell);
            readings.Add(new QuickslotCellReading(cell.SkillId, cell.Box, mean, state.ReadyLevel ?? cell.ReadyLevel, state.Ready)
            {
                Threshold = threshold,
                Level = QuickslotBrightness.MeanValue(frame, cell.Box),
                Armed = state.Armed && !_covered,
            });
            if (_covered)
            {
                state.Hold();
                continue;
            }
            TrackCooldown(frame, cell, state, config);
            var refreshed = !state.Armed && state.Refreshed(mean, threshold);
            if (mean >= threshold)
            {
                if (state.Armed || refreshed)
                {
                    // Never dark since the last flash (and dark could have been told): the cooldown was skipped.
                    var skipped = !state.HadCooldown && (state.RestLevel ?? cell.ReadyLevel) is not null;
                    state.Armed = false;
                    state.MarkReady(mean);
                    events.Publish(new SkillReady(cell.SkillId, frame.Timestamp, skipped));
                    continue; // the flash frame itself is never a use
                }
            }
            else if (mean < threshold - config.RearmMargin)
            {
                state.Armed = true;
                state.FlashOver();
            }

            // From the ready flash on, a ready cell is watched for the cooldown darkening.
            if (state.Ready)
            {
                TrackUse(frame, cell, state, config, events);
            }
        }
        Volatile.Write(ref _readings, readings);
    }

    /// <summary>
    /// A ready cell's level (mean brightest channel) is compared with its ready level: the lowest level seen at rest
    /// since the flash faded that wasn't itself dark, or before the cell has been seen at rest, the cell's known ready
    /// level (<see cref="WatchedQuickslotCell.ReadyLevel"/>, from calibration). <see cref="QuickslotWatchConfig.UsedFrames"/>
    /// frames in a row at least <see cref="QuickslotWatchConfig.UsedDropShare"/> darker publish <see cref="SkillUsed"/>
    /// once; a shorter dip resets the count. The flash and its fade are brighter than the icon at rest, so they never
    /// count as dark and never set the ready level (only frames after the flash has faded, i.e. re-armed, do). With a
    /// known ready level a use while the flash is still fading is seen; without one, the first frame at rest sets the
    /// level as before. Only cells that showed the ready flash are watched, so the last-5 s cooldown blink (before the
    /// flash) never counts.
    /// </summary>
    private static void TrackUse(
        CapturedFrame frame, WatchedQuickslotCell cell, CellState state, QuickslotWatchConfig config, IEventPublisher events)
    {
        var level = QuickslotBrightness.MeanValue(frame, cell.Box);
        if ((state.ReadyLevel ?? cell.ReadyLevel) is { } ready && level <= ready * (1 - config.UsedDropShare))
        {
            state.DarkFrames++;
            if (state.DarkFrames >= config.UsedFrames)
            {
                state.Ready = false;
                events.Publish(new SkillUsed(cell.SkillId, frame.Timestamp));
            }
            return;
        }
        state.DarkFrames = 0;
        if (state.Armed)
        {
            state.ReadyLevel = Math.Min(state.ReadyLevel ?? level, level);
        }
    }

    // Whether the cooldown overlay has been on the cell since its last flash, watched whether or not it is ready.
    private static void TrackCooldown(CapturedFrame frame, WatchedQuickslotCell cell, CellState state, QuickslotWatchConfig config)
    {
        if ((state.ReadyLevel ?? state.RestLevel ?? cell.ReadyLevel) is not { } rest
            || QuickslotBrightness.MeanValue(frame, cell.Box) > rest * (1 - config.UsedDropShare))
        {
            state.CooldownFrames = 0;
        }
        else if (++state.CooldownFrames >= config.UsedFrames)
        {
            state.HadCooldown = true;
        }
    }

    private void ApplyConfig(QuickslotWatchConfig config)
    {
        // Keep the armed state of cells whose box and threshold are unchanged, so swapping the config
        // (e.g. the player adds a skill) doesn't make the others miss a flash.
        var next = new Dictionary<string, CellState>(StringComparer.Ordinal);
        foreach (var cell in config.Cells)
        {
            var threshold = config.ThresholdFor(cell);
            next[cell.SkillId] = _states.TryGetValue(cell.SkillId, out var old)
                && old.Box == cell.Box && old.Threshold.Equals(threshold)
                    ? old
                    : new CellState(cell.Box, threshold);
        }
        _states.Clear();
        foreach (var (id, state) in next)
        {
            _states[id] = state;
        }
        _config = config;
        _barCells = config.BarCells.Count > 0 ? config.BarCells : [.. config.Cells.Select(c => c.Box)];
    }

    private void DisarmAll()
    {
        foreach (var state in _states.Values)
        {
            state.Reset();
        }
    }

    private sealed class CellState(QuickslotBox box, double threshold)
    {
        public QuickslotBox Box { get; } = box;

        public double Threshold { get; } = threshold;

        public bool Armed { get; set; }

        /// <summary>The cell showed the ready flash and hasn't been seen used since.</summary>
        public bool Ready { get; set; }

        /// <summary>The cell's level while ready (lowest non-dark level since the flash faded); null until measured.</summary>
        public double? ReadyLevel { get; set; }

        /// <summary>Dark frames in a row while ready.</summary>
        public int DarkFrames { get; set; }

        /// <summary>The last ready level measured, kept through later flashes.</summary>
        public double? RestLevel { get; private set; }

        /// <summary>The cell has been dark for a while since its last flash.</summary>
        public bool HadCooldown { get; set; }

        /// <summary>Dark frames in a row, ready or not.</summary>
        public int CooldownFrames { get; set; }

        // The flash now showing: its highest level and the lowest since; 0 while there is none.
        private double _peak;
        private double _trough;

        public void MarkReady(double brightness)
        {
            Ready = true;
            RestLevel = ReadyLevel ?? RestLevel;
            ReadyLevel = null;
            DarkFrames = 0;
            HadCooldown = false;
            CooldownFrames = 0;
            _peak = _trough = brightness;
        }

        /// <summary>True if the fading flash has started again.</summary>
        public bool Refreshed(double brightness, double threshold)
        {
            if (_peak <= 0)
            {
                return false;
            }
            if (brightness > _peak && _peak - _trough < RefreshRise)
            {
                _peak = _trough = brightness; // still rising
                return false;
            }
            _trough = Math.Min(_trough, brightness);
            return brightness >= threshold && _peak - _trough >= RefreshRise && brightness - _trough >= RefreshRise;
        }

        public void FlashOver() => _peak = 0;

        /// <summary>The bar is covered: nothing seen now counts, but a ready skill stays ready.</summary>
        public void Hold()
        {
            Armed = false;
            DarkFrames = 0;
            CooldownFrames = 0;
            _peak = 0;
        }

        /// <summary>Forget the state: the cell can't be seen (wrong frame size, off the frame).</summary>
        public void Reset()
        {
            Armed = false;
            Ready = false;
            ReadyLevel = null;
            DarkFrames = 0;
            RestLevel = null;
            HadCooldown = false;
            CooldownFrames = 0;
            _peak = 0;
        }
    }
}
