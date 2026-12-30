using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Watches cells whose skill gives no white ready flash (the burst and mini burst buttons) and publishes
/// <see cref="SkillReady"/> once when a cell goes from showing its cooldown (the number, or the dark strip of the last
/// seconds) to plainly bright with neither, and <see cref="SkillUsed"/> when a ready cell starts showing a cooldown.
/// A cell that was never seen on cooldown doesn't alert; nor does one that is dimmed without a number (a whole-bar fade),
/// because a ready cell has to be at least as bright as it was during the cooldown and, once seen ready, nearly as
/// bright as it was then. A cell with the white line over it (<see cref="CooldownSlotReading.HasLine"/>, a sequence
/// that can't be used) never alerts, and has to be seen on cooldown again before it can. While much of the bar is
/// covered (<see cref="QuickslotCoverGuard"/>) or the bar isn't showing (<see cref="QuickslotBarDetector"/>) nothing is
/// published. When the bar is back (as the shared <see cref="QuickslotBarTracker"/> tells, also to a detector rebuilt
/// meanwhile), a cell that was cooling when the bar went and is first seen ready alerts once, with
/// <see cref="SkillReady.Missed"/>: it came ready meanwhile. One that was ready before stays ready without alerting, so a
/// use after the return is seen as usual; one never seen cooling stays quiet as at any other time.
/// </summary>
public sealed class CooldownReadyDetector : IDetector
{
    public const string DetectorId = "cooldown-ready";

    /// <summary>Clear frames in a row needed to call a cell ready.</summary>
    public const int ReadyFrames = 2;

    /// <summary>Frames in a row reading the same time needed to publish it.</summary>
    public const int ReadFrames = 2;

    /// <summary>How often <see cref="CooldownMinutesRead"/> comes while a cell shows whole minutes.</summary>
    public static readonly TimeSpan MinutesInterval = TimeSpan.FromSeconds(0.25);

    /// <summary>Frames in a row showing a cooldown needed to call a ready cell used.</summary>
    public const int UsedFrames = 2;

    /// <summary>A ready cell must be at least this share of the brightest level it was seen ready at.</summary>
    public const double ReadyLevelShare = 0.85;

    private readonly IQuickslotWatchSource _source;
    private readonly QuickslotBarDetector? _bar;
    private readonly Dictionary<string, CellState> _states = new(StringComparer.Ordinal);
    private readonly QuickslotCoverGuard _guard;
    private QuickslotWatchConfig? _config;
    private IReadOnlyList<QuickslotBox> _barCells = [];
    private int _shownSeen;

    /// <param name="source">The cells to watch.</param>
    /// <param name="bar">Tells whether the bar is showing at all and when it comes back; null always counts it as showing.</param>
    public CooldownReadyDetector(IQuickslotWatchSource source, QuickslotBarDetector? bar = null, ReadRate? rate = null)
    {
        _guard = new QuickslotCoverGuard(rate: rate);
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _bar = bar;
        _shownSeen = bar?.Tracker.ShownCount ?? 0;
    }

    public string Id => DetectorId;

    /// <summary>Only the quickslot region; the cells are the player's picks, found by slot.</summary>
    public CalibrationRequirements CalibrationRequirements { get; } = new(
        [new RegionRequirement(KnownRegions.Quickslots, "Quickslots", IsOptional: true)],
        []);

    /// <summary>
    /// The watched cells and, for the cover guard, the cells of the whole bar. Read from the current config. The
    /// cooldown number is read up to <see cref="CountdownReader.SideReach"/> pixels either side of its cell
    /// (more than the capture margin at larger UI sizes), so the watched cells grow sideways by that much.
    /// </summary>
    public IReadOnlyList<ClientRect>? RegionsOfInterest =>
        QuickslotRegions.Of(_source.Current, cell => CountdownReader.SideReach(cell.Width));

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
            foreach (var state in _states.Values)
            {
                state.Reset();
            }
            _guard.Reset();
            return;
        }

        var hidden = _bar is not null && !_bar.IsShowing(frame);
        var covered = hidden || (_barCells.Count > 0 && _guard.Check(frame, _barCells));
        var returned = false;
        if (_bar is not null && !hidden && _bar.Tracker.ShownCount != _shownSeen)
        {
            _shownSeen = _bar.Tracker.ShownCount;
            returned = true;
        }
        // In the order the cells were given, so a caller can list the burst before the mini burst.
        foreach (var cell in config.Cells)
        {
            var state = _states[cell.SkillId];
            if (!cell.Box.FitsInside(frame.Width, frame.Height))
            {
                state.Reset();
                continue;
            }
            if (covered)
            {
                state.Hold();
                continue;
            }
            if (returned)
            {
                state.Returning = true; // the bar is back: the cell alerts once if it is up
            }
            var seen = CooldownSlotReader.Read(frame, cell.Box);
            var number = seen.HasLine ? default : state.Countdown.Read(frame, cell.Box.X, cell.Box.Y, cell.Box.Width);
            if (number.InCorner)
            {
                seen = seen with { HasNumber = true }; // white, or too little yellow to be counted as a number
            }
            Track(cell.SkillId, seen, state, frame.Timestamp, events);
            ReadNumber(cell, seen, number, state, frame, events);
        }
    }

    /// <summary>
    /// Publishes <see cref="CooldownRead"/> when the cooldown number is read, once the same time has been read on
    /// <see cref="ReadFrames"/> frames in a row (so one misread frame raises nothing) and again whenever it changes. Whole minutes are no time and are published as <see cref="CooldownMinutesRead"/>, under the same rule
    /// and then every <see cref="MinutesInterval"/>.
    /// </summary>
    private static void ReadNumber(WatchedQuickslotCell cell, CooldownSlotReading seen, IconNumber number, CellState state, CapturedFrame frame, IEventPublisher events)
    {
        ReadMinutes(cell, seen.HasLine ? null : number.Minutes, state, frame.Timestamp, events);
        var read = seen.HasNumber && !seen.HasLine ? number.Time : null;
        if (read is null)
        {
            state.Candidate = null;
            state.CandidateFrames = 0;
            state.Published = null;
            return;
        }
        state.CandidateFrames = state.Candidate == read ? state.CandidateFrames + 1 : 1;
        state.Candidate = read;
        if (state.CandidateFrames >= ReadFrames && state.Published != read)
        {
            state.Published = read;
            events.Publish(new CooldownRead(cell.SkillId, read.Value, frame.Timestamp));
        }
    }

    private static void ReadMinutes(WatchedQuickslotCell cell, int? minutes, CellState state, TimeSpan at, IEventPublisher events)
    {
        state.MinutesFrames = minutes is null ? 0 : state.Minutes == minutes ? state.MinutesFrames + 1 : 1;
        state.Minutes = minutes;
        if (minutes is { } shown && (state.MinutesFrames == ReadFrames || (state.MinutesFrames > ReadFrames && at - state.MinutesAt >= MinutesInterval)))
        {
            state.MinutesAt = at;
            events.Publish(new CooldownMinutesRead(cell.SkillId, shown, at));
        }
    }

    private static void Track(string id, CooldownSlotReading seen, CellState state, TimeSpan at, IEventPublisher events)
    {
        if (seen.HasLine)
        {
            state.Returning = false;
            if (state.Phase == Phase.Ready)
            {
                events.Publish(new SkillUsed(id, at));
            }
            state.Phase = Phase.Unusable;
            state.Hold();
            return;
        }

        if (seen.OnCooldown)
        {
            state.CleanFrames = 0;
            state.CoolingFrames++;
            state.Returning = false; // still cooling: the ready to come is seen as usual
            state.CoolingLevel = Math.Max(state.CoolingLevel, seen.Level);
            if (state.CoolingFrames >= UsedFrames && state.Phase != Phase.Cooling)
            {
                if (state.Phase == Phase.Ready)
                {
                    events.Publish(new SkillUsed(id, at));
                }
                state.Phase = Phase.Cooling;
            }
            return;
        }

        state.CoolingFrames = 0;
        switch (state.Phase)
        {
            case Phase.Cooling:
                // Bright again: as bright as it was while cooling and, once known, as bright as it is ready.
                if (seen.Level >= state.CoolingLevel && (state.ReadyLevel is not { } known || seen.Level >= known * ReadyLevelShare))
                {
                    if (++state.CleanFrames >= ReadyFrames)
                    {
                        state.Phase = Phase.Ready;
                        state.CoolingLevel = 0;
                        state.CleanFrames = 0;
                        state.ReadyLevel = Math.Max(state.ReadyLevel ?? 0, seen.Level);
                        events.Publish(new SkillReady(id, at, Missed: state.Returning));
                        state.Returning = false;
                    }
                }
                else
                {
                    state.CleanFrames = 0;
                }
                break;
            case Phase.Ready:
                // Ready before the bar went, and still up now it is back: nothing to tell.
                state.Returning = false;
                state.ReadyLevel = Math.Max(state.ReadyLevel ?? 0, seen.Level);
                break;
            default:
                // Never seen on cooldown (watching just started, or the line just went): ready, but silently, the bar's
                // return included, as it isn't known to have come ready meanwhile. One whose state wasn't known at all is
                // reported as up (no alert), so what is ready is known; one that was unusable isn't, as it never alerts
                // until seen on cooldown again.
                state.Returning = false;
                if (seen.Level >= (state.ReadyLevel ?? 0) * ReadyLevelShare && ++state.CleanFrames >= ReadyFrames)
                {
                    var unknown = state.Phase == Phase.Unknown;
                    state.Phase = Phase.Ready;
                    state.CleanFrames = 0;
                    state.ReadyLevel = Math.Max(state.ReadyLevel ?? 0, seen.Level);
                    if (unknown)
                    {
                        events.Publish(new SkillSeenReady(id, at));
                    }
                }
                break;
        }
    }

    private void ApplyConfig(QuickslotWatchConfig config)
    {
        // Keep what is known of cells that haven't moved, so adding a skill doesn't make the others miss their ready.
        var next = new Dictionary<string, CellState>(StringComparer.Ordinal);
        foreach (var cell in config.Cells)
        {
            next[cell.SkillId] = _states.TryGetValue(cell.SkillId, out var old) && old.Box == cell.Box
                ? old
                : new CellState(cell.Box);
        }
        _states.Clear();
        foreach (var (id, state) in next)
        {
            _states[id] = state;
        }
        _config = config;
        _barCells = config.BarCells;
    }

    private enum Phase
    {
        /// <summary>Not seen on cooldown yet.</summary>
        Unknown,
        Cooling,
        Ready,
        /// <summary>The white line is over it.</summary>
        Unusable,
    }

    private sealed class CellState(QuickslotBox box)
    {
        public QuickslotBox Box { get; } = box;

        public Phase Phase { get; set; }

        public IconNumberReader Countdown { get; } = new(onSkill: true);

        /// <summary>The bar came back while the cell was cooling: its ready, if seen before it is seen cooling again, came meanwhile.</summary>
        public bool Returning { get; set; }

        public TimeSpan? Candidate { get; set; }

        public int CandidateFrames { get; set; }

        public TimeSpan? Published { get; set; }

        /// <summary>The whole minutes showing, for how many frames in a row, and when they were last published.</summary>
        public int? Minutes { get; set; }

        public int MinutesFrames { get; set; }

        public TimeSpan MinutesAt { get; set; }

        public int CoolingFrames { get; set; }

        public int CleanFrames { get; set; }

        /// <summary>The brightest level seen during this cooldown.</summary>
        public double CoolingLevel { get; set; }

        /// <summary>The brightest level seen while ready.</summary>
        public double? ReadyLevel { get; set; }

        /// <summary>The bar is covered or the cell is unusable: frames in a row start over, what is known stays.</summary>
        public void Hold()
        {
            CoolingFrames = 0;
            CleanFrames = 0;
            if (Phase == Phase.Unusable)
            {
                CoolingLevel = 0;
            }
        }

        /// <summary>The cell can't be seen (wrong frame size, off the frame): forget everything.</summary>
        public void Reset()
        {
            Phase = Phase.Unknown;
            CoolingFrames = 0;
            CleanFrames = 0;
            CoolingLevel = 0;
            ReadyLevel = null;
        }
    }
}
