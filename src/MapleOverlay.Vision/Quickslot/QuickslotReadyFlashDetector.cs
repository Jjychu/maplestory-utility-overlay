using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Watches the player's chosen quickslot cells and publishes <see cref="SkillReady"/> when one shows the
/// bright white ready flash. Each cell's mean grey level is tracked frame to frame: the flash fires once
/// when the level rises to the cell's threshold, and the cell is re-armed only after it drops back below
/// the threshold minus the re-arm margin. The optional last-5 s cooldown blink stays at or below the
/// at-rest level, far under the threshold, so it never fires. A cell is not armed until it has been seen
/// below the re-arm level, so an icon that is already bright when watching starts doesn't fire.
/// After the flash a cell is ready; when it then goes markedly dark (the cooldown overlay) for a few frames in a row
/// it publishes <see cref="SkillUsed"/> once (see <see cref="TrackUse"/>).
/// </summary>
public sealed class QuickslotReadyFlashDetector : IDetector
{
    public const string DetectorId = "quickslot-ready-flash";

    private readonly IQuickslotWatchSource _source;
    private readonly Dictionary<string, CellState> _states = new(StringComparer.Ordinal);
    private QuickslotWatchConfig? _config;

    public QuickslotReadyFlashDetector(IQuickslotWatchSource source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public string Id => DetectorId;

    /// <summary>
    /// Only the quickslot region. The watched skill icons are declared by the module that lets the player
    /// pick them (the skill notifier).
    /// </summary>
    public CalibrationRequirements CalibrationRequirements { get; } = new(
        [new RegionRequirement(KnownRegions.Quickslots, "Quickslots")],
        []);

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
            return;
        }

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
            if (mean >= threshold)
            {
                if (state.Armed)
                {
                    state.Armed = false;
                    state.MarkReady();
                    events.Publish(new SkillReady(cell.SkillId, frame.Timestamp));
                }
            }
            else if (mean < threshold - config.RearmMargin)
            {
                state.Armed = true;
            }

            // Once the flash has faded (re-armed), a ready cell is watched for the cooldown darkening.
            if (state.Ready && state.Armed)
            {
                TrackUse(frame, cell, state, config, events);
            }
        }
    }

    /// <summary>
    /// A ready cell's level (mean brightest channel) is compared with its ready level, the lowest level seen since the
    /// flash faded that wasn't itself dark. <see cref="QuickslotWatchConfig.UsedFrames"/> frames in a row at least
    /// <see cref="QuickslotWatchConfig.UsedDropShare"/> darker publish <see cref="SkillUsed"/> once; a shorter dip
    /// resets the count. Only cells that showed the ready flash are watched, so the last-5 s cooldown blink (before
    /// the flash) never counts.
    /// </summary>
    private static void TrackUse(
        CapturedFrame frame, WatchedQuickslotCell cell, CellState state, QuickslotWatchConfig config, IEventPublisher events)
    {
        var level = QuickslotBrightness.MeanValue(frame, cell.Box);
        if (state.ReadyLevel is not { } ready)
        {
            state.ReadyLevel = level;
            return;
        }
        if (level <= ready * (1 - config.UsedDropShare))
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
        state.ReadyLevel = Math.Min(ready, level);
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

        public void MarkReady()
        {
            Ready = true;
            ReadyLevel = null;
            DarkFrames = 0;
        }

        /// <summary>Forget the state: the cell can't be seen (wrong frame size, off the frame).</summary>
        public void Reset()
        {
            Armed = false;
            Ready = false;
            ReadyLevel = null;
            DarkFrames = 0;
        }
    }
}
