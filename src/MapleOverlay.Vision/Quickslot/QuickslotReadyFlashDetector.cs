using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;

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

    /// <summary>The cooldown number believed on the cell since its last flash, in seconds; null if none.</summary>
    public int? Cooldown { get; init; }

    /// <summary>The cooldown number read on this frame, in seconds; null if the cell wasn't read or nothing read.</summary>
    public int? CooldownRead { get; init; }

    /// <summary>
    /// While the cells are looked at for a fight start: what this frame showed of the cell (flash, strip, number, dark,
    /// up), or what was decided (is up, not up); null otherwise.
    /// </summary>
    public string? Look { get; init; }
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
/// <see cref="SkillReady.Skipped"/> when the cell hasn't gone dark since the one before, or when it comes while the
/// cooldown number read on the cell (only on cells that ask for it, <see cref="WatchedQuickslotCell.ReadsCooldown"/>) says at least <see cref="LateSkipLeft"/> was still to go (a cooldown reset some
/// time after the skill was used; see <see cref="ReadCooldown"/>).
/// From the flash on a cell is ready; when it then goes markedly dark (the cooldown overlay) for a few frames in a row,
/// even while the flash is still fading if the cell's ready level is known, it publishes <see cref="SkillUsed"/> once
/// (see <see cref="TrackUse"/>).
/// While a large part of the bar is covered (<see cref="QuickslotCoverGuard"/>), the whole bar has dimmed at once (a
/// screen fade, <see cref="QuickslotFadeGuard"/>) or the bar isn't showing at all
/// (<see cref="QuickslotBarDetector"/>) it publishes nothing: cells have to be seen at rest again before they can fire,
/// and ready cells stay ready. When the bar comes back (as the shared <see cref="QuickslotBarTracker"/> tells, also to a
/// detector rebuilt meanwhile), a cell that was cooling when the bar went and is ready now, showing neither a cooldown
/// number nor the dark strip for <see cref="ReturnFrames"/> frames, publishes <see cref="SkillReady"/> once with
/// <see cref="SkillReady.Missed"/>: it came ready while the bar was gone (see <see cref="CheckReturn"/>). A cell that was
/// ready before the bar went publishes nothing and is still ready, so a use after the return is seen as usual; nor does a
/// cell whose state isn't known (never seen cooling since watching started). Such a cell, found at rest and up the same
/// way (no number, no strip, not dimmed, for <see cref="ReturnFrames"/> frames) while the bar shows, publishes
/// <see cref="SkillSeenReady"/> once (no alert) and is ready from then on; one found cooling waits for its flash.
/// When a boss fight starts (as the shared <see cref="BossFightTracker"/> tells), every watched cell is looked at the same
/// way, whatever was seen of it before, and <see cref="SkillsUpAtFightStart"/> says which are up (see <see cref="Look"/>).
/// </summary>
public sealed class QuickslotReadyFlashDetector : IDetector
{
    public const string DetectorId = "quickslot-ready-flash";

    /// <summary>How far a fading flash must fall, and then rise again, to count as a new one.</summary>
    public const double RefreshRise = 15;

    /// <summary>
    /// A flash is a skip when the cooldown read on the cell had at least this long still to go. The number shows whole
    /// seconds rounded up, so at a cooldown's natural end what it last said, less the time since, is under a second.
    /// </summary>
    public static readonly TimeSpan LateSkipLeft = TimeSpan.FromSeconds(1.5);

    /// <summary>Reads in a row of the same number needed to believe it.</summary>
    public const int ReadFrames = 2;

    /// <summary>
    /// How often a cell's cooldown number is read once one is believed (until then, every dark frame is read, so a reset
    /// soon after the use is caught). A read whose pixels changed costs about 2.4 ms on a 64 px cell (0.24 ms at 32 px,
    /// Release build), so it isn't done every frame. A number seen a while ago only makes a flash look less like a skip,
    /// never more.
    /// </summary>
    public static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(0.2);

    /// <summary>Frames in a row a cell must look ready, after the bar came back, to count as having come ready while it was gone.</summary>
    public const int ReturnFrames = 3;

    /// <summary>
    /// A use seen this long before the bar went, with no cooldown number or dark strip on the cell since, is taken back when
    /// it goes: the game greys skills out before a map change or a cutscene (seen in game: two cells flat dark for 2.8 s,
    /// no number, then the bar gone), which reads as a use. A real use that showed nothing still shows its cooldown when
    /// the bar is back and is seen again then.
    /// </summary>
    public static readonly TimeSpan UndoUsesBefore = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long, on frames the bar shows uncovered, the look at a fight start waits for every cell to be judged (one
    /// still flashing, say) before it reports what it has.
    /// </summary>
    public static readonly TimeSpan LookFor = TimeSpan.FromSeconds(1.5);

    private readonly IQuickslotWatchSource _source;
    private readonly QuickslotBarDetector? _bar;
    private readonly BossFightTracker? _fight;
    private int _shownSeen;
    private int _fightsSeen;

    // The look at a fight start: going on, and how long it has looked (frames the bar showed uncovered).
    private bool _looking;
    private bool _lookReported;
    private TimeSpan _lookedFor;
    private TimeSpan? _lookLast;
    private volatile bool _barHidden;
    private readonly Dictionary<string, CellState> _states = new(StringComparer.Ordinal);

    // Only for cells that hold two skills (see WatchedQuickslotCell.Looks); a cell with one skill has no entry.
    private readonly Dictionary<string, QuickslotLookMatcher> _matchers = new(StringComparer.Ordinal);
    private readonly QuickslotCoverGuard _guard;
    private readonly QuickslotFadeGuard _fade = new();
    private QuickslotWatchConfig? _config;
    private IReadOnlyList<QuickslotBox> _barCells = [];
    private volatile bool _covered;

    /// <summary>The last frame was held back because the bar was covered or gone, for the debug view.</summary>
    public bool Covered => _covered;

    /// <summary>The last frame was held back because the bar wasn't showing (<see cref="QuickslotBarDetector"/>).</summary>
    public bool BarHidden => _barHidden;

    /// <param name="source">The cells to watch.</param>
    /// <param name="bar">Tells whether the bar is showing at all and when it comes back; null always counts it as showing.</param>
    /// <param name="fight">Tells when a boss fight starts, to look at every cell then; null never looks.</param>
    public QuickslotReadyFlashDetector(IQuickslotWatchSource source, QuickslotBarDetector? bar = null, BossFightTracker? fight = null,
        ReadRate? rate = null)
    {
        _guard = new QuickslotCoverGuard(rate: rate);
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _bar = bar;
        _fight = fight;
        _shownSeen = bar?.Tracker.ShownCount ?? 0;
        _fightsSeen = fight?.StartedCount ?? 0; // a detector rebuilt during a fight doesn't look again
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

    /// <summary>
    /// The watched cells and, for the cover guard, the cells of the whole bar. Read from the current config. The cooldown
    /// number is read a little past each side of its cell (<see cref="CountdownReader.SideReach"/>), so the watched cells
    /// grow sideways by that much.
    /// </summary>
    public IReadOnlyList<ClientRect>? RegionsOfInterest =>
        QuickslotRegions.Of(_source.Current, cell => CountdownReader.SideReach(cell.Width), c => c.ReadsCooldown);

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
            _fade.Reset();
            _covered = false;
            _barHidden = false;
            return;
        }

        var hidden = _bar is not null && !_bar.IsShowing(frame);
        if (hidden && !_barHidden)
        {
            UndoRecentUses(frame.Timestamp, config, events);
        }
        _barHidden = hidden;
        // A screen fade dims the whole bar with its icon frames still there: not a use (QuickslotFadeGuard).
        _covered = hidden || _guard.Check(frame, _barCells) || _fade.Check(frame, _barCells);
        if (_bar is not null && !hidden && _bar.Tracker.ShownCount != _shownSeen)
        {
            // The bar is back: a skill that was cooling when it went may have come ready meanwhile. One that was ready
            // stays ready, quietly; one never seen cooling isn't known to have come ready.
            _shownSeen = _bar.Tracker.ShownCount;
            foreach (var cell in config.Cells)
            {
                var returning = _states[cell.SkillId];
                returning.ReturnPending = !returning.Ready && returning.WasCooling;
                returning.ReturnFrames = 0;
            }
        }

        if (_fight is not null && _fight.StartedCount != _fightsSeen)
        {
            // A boss fight started: what is up now glows, however it got there (a flash missed, a fade taken for a use).
            _fightsSeen = _fight.StartedCount;
            _looking = true;
            _lookReported = false;
            _lookedFor = TimeSpan.Zero;
            _lookLast = null;
            foreach (var state in _states.Values)
            {
                state.Look = CellLook.Pending;
                state.LookFrames = 0;
            }
        }

        var readings = new List<QuickslotCellReading>(config.Cells.Count);
        foreach (var cell in config.Cells)
        {
            var state = _states[cell.SkillId];
            if (!cell.Box.FitsInside(frame.Width, frame.Height))
            {
                state.Reset();
                state.Look = state.Look == CellLook.Pending ? CellLook.NotUp : state.Look;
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
            if (!state.Ready && state.UsedAt is { } usedAt && !state.UseShown && frame.Timestamp - usedAt <= UndoUsesBefore)
            {
                // Is it a cooldown (a number, the strip) or only greyed out? Read until one shows, for a few seconds at most.
                var box = cell.Box;
                state.UseShown = CooldownSlotReader.Read(frame, box).StripDark
                    || state.Countdown.Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, box.X, box.Y, box.Width, luma: frame.Luma.Span) is not null;
            }
            if (_matchers.TryGetValue(cell.SkillId, out var matcher) && mean < threshold - config.RearmMargin)
            {
                state.KeepAtRest(frame, cell.Box, matcher); // the cell not yet whitened by a flash: what the look is told from
            }
            if (_looking && state.Look == CellLook.Pending)
            {
                readings[^1] = readings[^1] with { Look = Look(frame, cell, state, mean, threshold, config) };
            }
            else if (_looking)
            {
                readings[^1] = readings[^1] with { Look = state.Look == CellLook.Up ? "is up" : "not up" };
            }
            if (state.ReturnPending && CheckReturn(frame, cell, state, mean, threshold, config, events))
            {
                continue;
            }
            if (state.Unknown && !state.ReturnPending && CheckReturn(frame, cell, state, mean, threshold, config, events, quiet: true))
            {
                continue;
            }
            if (cell.ReadsCooldown && (state.HadCooldown || state.CooldownFrames > 0) && mean < threshold)
            {
                var read = ReadCooldown(frame, cell, state);
                readings[^1] = readings[^1] with
                {
                    Cooldown = state.Cooldown is { } left ? (int)left.TotalSeconds : null,
                    CooldownRead = read is { } now ? (int)now.TotalSeconds : null,
                };
            }
            var refreshed = !state.Armed && state.Refreshed(mean, threshold);
            if (mean >= threshold)
            {
                if (state.Armed || refreshed)
                {
                    // Never dark since the last flash (and dark could have been told): the cooldown was skipped.
                    var skipped = (!state.HadCooldown && (state.RestLevel ?? cell.ReadyLevel) is not null)
                        || (cell.ReadsCooldown && state.CooldownLeft(frame.Timestamp) >= LateSkipLeft);
                    state.Armed = false;
                    state.MarkReady(mean);
                    state.ReturnPending = false;
                    events.Publish(new SkillReady(ChooseLook(cell, state), frame.Timestamp, skipped));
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
        if (_looking && !_covered)
        {
            FinishLook(frame.Timestamp, config, events);
        }
    }

    /// <summary>
    /// The bar just went: a cell seen used within <see cref="UndoUsesBefore"/> (and not ready again since) is ready again,
    /// as it was, and reported with <see cref="SkillSeenReady"/> (no alert), so its return doesn't count as having come
    /// ready meanwhile. If it was really used, the cooldown still on it when the bar is back is seen as its use.
    /// </summary>
    private void UndoRecentUses(TimeSpan now, QuickslotWatchConfig config, IEventPublisher events)
    {
        foreach (var cell in config.Cells)
        {
            var state = _states[cell.SkillId];
            if (state.Ready || state.UseShown || state.UsedAt is not { } used || now - used > UndoUsesBefore || now < used)
            {
                continue;
            }
            state.UndoUse();
            events.Publish(new SkillSeenReady(state.IdOf(cell), now));
        }
    }

    /// <summary>
    /// One frame of the look at a fight start, for a cell not yet judged: cooling (a number, the dark strip, markedly
    /// darker than at rest) is not up, and a cell thought ready is so no more; up on <see cref="ReturnFrames"/> frames in a
    /// row is up, and a cell not thought ready is from then on, so its use ends its glow. A flash, or one fading, waits.
    /// Returns what the frame showed, for the detection log.
    /// </summary>
    private string Look(CapturedFrame frame, WatchedQuickslotCell cell, CellState state, double mean, double threshold, QuickslotWatchConfig config)
    {
        var seen = Judge(frame, cell, state, mean, threshold, config);
        switch (seen)
        {
            case Seen.Flash:
                state.LookFrames = 0;
                return "flash";
            case Seen.Up:
                if (++state.LookFrames < ReturnFrames)
                {
                    return "up";
                }
                state.Look = CellLook.Up;
                if (!state.Ready)
                {
                    state.ReturnPending = false;
                    state.Unknown = false;
                    state.MarkReadyAtRest();
                    state.LookId = ChooseLook(cell, state);
                }
                else
                {
                    state.LookId = state.IdOf(cell);
                }
                return "up";
            default:
                state.Look = CellLook.NotUp;
                state.Unknown = false;
                if (state.Ready)
                {
                    state.Ready = false; // its use wasn't seen (or it was never up): its flash will come
                    state.DarkFrames = 0;
                }
                return seen == Seen.Strip ? "strip" : seen == Seen.Number ? "number" : "dark";
        }
    }

    /// <summary>
    /// Reports the look once every cell is judged, or after <see cref="LookFor"/> with what was judged. Cells that are only
    /// recorded (<see cref="WatchedQuickslotCell.RecordOnly"/>) are looked at too, so that their next use is seen, but the
    /// report neither waits for them nor lists them.
    /// </summary>
    private void FinishLook(TimeSpan now, QuickslotWatchConfig config, IEventPublisher events)
    {
        if (_lookLast is { } last && now > last)
        {
            _lookedFor += now - last < TimeSpan.FromSeconds(0.25) ? now - last : TimeSpan.FromSeconds(0.25);
        }
        _lookLast = now;
        var timeUp = _lookedFor >= LookFor;
        if (timeUp || _states.Values.All(s => s.Look != CellLook.Pending))
        {
            _looking = false;
        }
        var cells = config.Cells.Where(c => !c.RecordOnly).Select(c => (Cell: c, State: _states[c.SkillId])).ToList();
        if (_lookReported || cells.Count == 0 || (!timeUp && cells.Any(c => c.State.Look == CellLook.Pending)))
        {
            return;
        }
        _lookReported = true;
        var up = cells.Where(c => c.State.Look == CellLook.Up).Select(c => c.State.LookId ?? c.State.IdOf(c.Cell)).ToList();
        var notUp = cells.Where(c => c.State.Look != CellLook.Up).Select(c => c.State.IdOf(c.Cell)).ToList();
        foreach (var (_, state) in cells)
        {
            state.Look = CellLook.None;
            state.LookId = null;
        }
        events.Publish(new SkillsUpAtFightStart(now, up, notUp));
    }

    /// <summary>
    /// The skill that owns the alert for a cell that just became ready. A cell with one skill is that skill's, at no cost.
    /// For one with two, the cell as it was at rest just before is compared with each look's saved picture (only now, not
    /// every frame; see <see cref="QuickslotLookMatcher"/>); with no clear match, or no picture of the cell at rest, the main
    /// skill (<see cref="WatchedQuickslotCell.SkillId"/>) is used. The choice stands until the cell is ready again, so the use
    /// that ends the glow names the same skill.
    /// </summary>
    private string ChooseLook(WatchedQuickslotCell cell, CellState state)
    {
        if (!_matchers.TryGetValue(cell.SkillId, out var matcher))
        {
            return cell.SkillId;
        }
        var chosen = state.Picked(matcher) ?? cell.SkillId;
        if (state.ActiveId is { } before && before != chosen)
        {
            state.ForgetRest(); // the level at rest of the other look says nothing about this one
        }
        state.ActiveId = chosen;
        return chosen;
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
        if ((state.ReadyLevel ?? state.LevelOf(cell)) is { } ready && level <= ready * (1 - config.UsedDropShare))
        {
            state.DarkFrames++;
            if (state.DarkFrames >= config.UsedFrames)
            {
                state.UsedAt = frame.Timestamp;
                state.UseShown = false;
                state.ReadyLevelAtUse = state.ReadyLevel;
                state.Ready = false;
                events.Publish(new SkillUsed(state.IdOf(cell), frame.Timestamp));
            }
            return;
        }
        state.DarkFrames = 0;
        if (state.Armed)
        {
            state.ReadyLevel = Math.Min(state.ReadyLevel ?? level, level);
        }
    }

    /// <summary>
    /// Reads the yellow cooldown number on a cell that is dark, or has been since its flash: every frame until a number
    /// is believed, then once every <see cref="ReadInterval"/>. A number read <see cref="ReadFrames"/> times in a row is
    /// believed and kept, with the last time it was seen, until the next flash; frames where nothing reads leave it as it
    /// was. Until one is believed, the last single read stands in for it (see <see cref="CellState.CooldownLeft"/>). Only
    /// cells seen dark are read, so a yellow icon at rest costs nothing and can't be taken for a number. Returns what this
    /// frame read, for the debug log.
    /// </summary>
    private static TimeSpan? ReadCooldown(CapturedFrame frame, WatchedQuickslotCell cell, CellState state)
    {
        if (state.Cooldown is not null
            && frame.Timestamp < state.NextReadAt && frame.Timestamp >= state.NextReadAt - ReadInterval)
        {
            return null; // read recently (a timestamp from before the last read means the clock started over)
        }
        state.NextReadAt = frame.Timestamp + ReadInterval;
        var box = cell.Box;
        var read = state.Countdown.Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, box.X, box.Y, box.Width, luma: frame.Luma.Span);
        if (read is null)
        {
            state.CandidateFrames = 0;
            return null;
        }
        state.CandidateFrames = state.Candidate == read ? state.CandidateFrames + 1 : 1;
        state.Candidate = read;
        state.CandidateAt = frame.Timestamp;
        if (state.CandidateFrames >= ReadFrames)
        {
            state.Cooldown = read;
            state.CooldownAt = frame.Timestamp;
        }
        return read;
    }

    /// <summary>
    /// After the bar came back: a cooldown number (read by its digits), the dark strip of the last seconds
    /// (<see cref="CooldownSlotReader"/>), or the cell markedly darker than at rest, means it is cooling, and its flash will
    /// come as usual. A cell bright with neither on <see cref="ReturnFrames"/> frames in a row (a flash, if one is still
    /// fading, doesn't count) is up: it came ready while the bar was gone (only cells cooling when the bar went are checked),
    /// so <see cref="SkillReady"/> with <see cref="SkillReady.Missed"/> once, and the cell is ready from then on, so a use
    /// ends its glow.
    /// Returns true if it published.
    /// </summary>
    /// <remarks>
    /// With <paramref name="quiet"/>, the same check for a cell whose state isn't known (<see cref="CellState.Unknown"/>):
    /// up publishes <see cref="SkillSeenReady"/> instead, and cooling or a flash makes the state known.
    /// </remarks>
    private bool CheckReturn(
        CapturedFrame frame, WatchedQuickslotCell cell, CellState state, double mean, double threshold, QuickslotWatchConfig config,
        IEventPublisher events, bool quiet = false)
    {
        var seen = Judge(frame, cell, state, mean, threshold, config);
        if (seen == Seen.Flash)
        {
            state.ReturnFrames = 0; // its flash, or a fading one: wait for the cell at rest
            return false;
        }
        if (seen != Seen.Up)
        {
            state.ReturnPending = false; // cooling: its flash will come
            state.Unknown = false;
            return false;
        }
        if (++state.ReturnFrames < ReturnFrames)
        {
            return false;
        }
        state.ReturnPending = false;
        state.Unknown = false;
        state.MarkReadyAtRest();
        var id = ChooseLook(cell, state);
        events.Publish(quiet
            ? new SkillSeenReady(id, frame.Timestamp)
            : new SkillReady(id, frame.Timestamp, Skipped: false, Missed: true));
        return true;
    }

    private enum Seen { Flash, Strip, Number, Dark, Up }

    /// <summary>What one frame shows of a cell: its flash (or one fading), cooling (and by what), or up.</summary>
    private static Seen Judge(
        CapturedFrame frame, WatchedQuickslotCell cell, CellState state, double mean, double threshold, QuickslotWatchConfig config)
    {
        if (mean >= threshold)
        {
            return Seen.Flash;
        }
        // The yellow-pixel count alone isn't enough: icons with yellow in them (E and F in the golden screenshots) have as
        // many at rest. The digit reader reads every cooling cell there and none at rest. The white line is no use either:
        // a white diagonal in the icon's art reads as one.
        var look = CooldownSlotReader.Read(frame, cell.Box);
        if (look.StripDark)
        {
            return Seen.Strip;
        }
        var rest = state.ReadyLevel ?? state.RestLevel ?? state.LevelOf(cell);
        if (rest is { } r && look.Level <= r * (1 - config.UsedDropShare))
        {
            return Seen.Dark;
        }
        var box = cell.Box;
        return state.Countdown.Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, box.X, box.Y, box.Width, luma: frame.Luma.Span) is not null
            ? Seen.Number
            : Seen.Up;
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
        _matchers.Clear();
        foreach (var cell in config.Cells)
        {
            if (cell.Looks is { Count: > 1 } looks
                && new QuickslotLookMatcher(cell.Box.Width, cell.Box.Height, looks) is { CanTell: true } matcher)
            {
                _matchers[cell.SkillId] = matcher;
            }
        }
        _config = config;
        _barCells = config.BarCells.Count > 0 ? config.BarCells : [.. config.Cells.Select(c => c.Box)];
    }

    private enum CellLook { None, Pending, Up, NotUp }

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

        /// <summary>The cell's grey pixels from the last frame before its flash, for a cell with two looks only.</summary>
        private float[]? _atRest;

        /// <summary>The look chosen at the last ready (the skill ids of <see cref="WatchedQuickslotCell.Looks"/>); null until one.</summary>
        public string? ActiveId { get; set; }

        /// <summary>The skill to name for this cell now: the look chosen at its last ready, if the cell still has it.</summary>
        public string IdOf(WatchedQuickslotCell cell) =>
            ActiveId is { } id && cell.Looks?.Any(l => l.SkillId == id) == true ? id : cell.SkillId;

        /// <summary>The cell's level at rest for the look now chosen (see <see cref="QuickslotLook.ReadyLevel"/>).</summary>
        public double? LevelOf(WatchedQuickslotCell cell) =>
            cell.Looks?.FirstOrDefault(l => l.SkillId == ActiveId)?.ReadyLevel ?? cell.ReadyLevel;

        public void KeepAtRest(CapturedFrame frame, QuickslotBox box, QuickslotLookMatcher matcher)
        {
            _atRest ??= new float[matcher.Width * matcher.Height];
            if (_atRest.Length != matcher.Width * matcher.Height)
            {
                _atRest = new float[matcher.Width * matcher.Height];
            }
            GrayImage.ToGray(frame.Pixels.Span, frame.Stride, box.X, box.Y, matcher.Width, matcher.Height, _atRest);
            HasAtRest = true;
        }

        public bool HasAtRest { get; private set; }

        /// <summary>The look the cell at rest matches, or null (nothing kept yet, or no clear match).</summary>
        public string? Picked(QuickslotLookMatcher matcher) =>
            HasAtRest && _atRest is not null ? matcher.Pick(_atRest, out _) : null;

        public void ForgetRest() => RestLevel = null;

        public double Threshold { get; } = threshold;

        public bool Armed { get; set; }

        /// <summary>The cell showed the ready flash and hasn't been seen used since.</summary>
        public bool Ready { get; set; }

        /// <summary>The cell's level while ready (lowest non-dark level since the flash faded); null until measured.</summary>
        public double? ReadyLevel { get; set; }

        /// <summary>Dark frames in a row while ready.</summary>
        public int DarkFrames { get; set; }

        /// <summary>The bar came back: the cell alerts once if it is up.</summary>
        public bool ReturnPending { get; set; }

        /// <summary>
        /// Nothing is known of the cell yet (watching just started, or it was reset): neither a flash nor cooling seen.
        /// While set, a cell found up is reported with <see cref="SkillSeenReady"/>.
        /// </summary>
        public bool Unknown { get; set; } = true;

        /// <summary>Frames in a row the cell has looked ready while <see cref="ReturnPending"/>.</summary>
        public int ReturnFrames { get; set; }

        /// <summary>Where the look at a fight start stands for this cell.</summary>
        public CellLook Look { get; set; }

        /// <summary>Frames in a row the cell has looked up during the look.</summary>
        public int LookFrames { get; set; }

        /// <summary>The skill the cell was found up as.</summary>
        public string? LookId { get; set; }

        /// <summary>The last ready level measured, kept through later flashes.</summary>
        public double? RestLevel { get; private set; }

        /// <summary>The cell has been dark for a while since its last flash.</summary>
        public bool HadCooldown { get; set; }

        /// <summary>The cell has been seen cooling since its last flash: dark for a while, or a cooldown number read.</summary>
        public bool WasCooling => HadCooldown || Cooldown is not null || Candidate is not null;

        /// <summary>Dark frames in a row, ready or not.</summary>
        public int CooldownFrames { get; set; }

        /// <summary>Reads the cell's cooldown number.</summary>
        public CountdownReader Countdown { get; } = new();

        /// <summary>The cooldown number last believed since the flash, and when it was last seen; null if none.</summary>
        public TimeSpan? Cooldown { get; set; }

        public TimeSpan CooldownAt { get; set; }

        /// <summary>The number read last, believed or not, and when.</summary>
        public TimeSpan? Candidate { get; set; }

        public TimeSpan CandidateAt { get; set; }

        /// <summary>
        /// How long the cooldown had still to go at <paramref name="now"/> by the number on the cell: the number believed,
        /// or before one is (a reset soon after the use), the one read last; less the time since it was seen. Null if
        /// nothing was read since the flash.
        /// </summary>
        public TimeSpan? CooldownLeft(TimeSpan now) =>
            Cooldown is { } believed ? believed - (now - CooldownAt)
            : Candidate is { } read ? read - (now - CandidateAt)
            : null;

        public int CandidateFrames { get; set; }

        /// <summary>When the number may be read again.</summary>
        public TimeSpan NextReadAt { get; set; }

        // The flash now showing: its highest level and the lowest since; 0 while there is none.
        private double _peak;
        private double _trough;

        /// <summary>When the cell was last seen used (cleared when it is ready again), and its ready level then.</summary>
        public TimeSpan? UsedAt { get; set; }

        public double? ReadyLevelAtUse { get; set; }

        /// <summary>A cooldown number or the dark strip showed on the cell since its last use: a real use.</summary>
        public bool UseShown { get; set; }

        /// <summary>The last use wasn't one (see <see cref="UndoRecentUses"/>): ready again, as before it.</summary>
        public void UndoUse()
        {
            Ready = true;
            ReadyLevel = ReadyLevelAtUse ?? ReadyLevel;
            UsedAt = null;
            DarkFrames = 0;
            HadCooldown = false;
            CooldownFrames = 0;
            ReturnPending = false;
            ForgetCooldown();
            _peak = 0;
        }

        public void MarkReady(double brightness)
        {
            UsedAt = null;
            Unknown = false;
            Ready = true;
            RestLevel = ReadyLevel ?? RestLevel;
            ReadyLevel = null;
            DarkFrames = 0;
            HadCooldown = false;
            CooldownFrames = 0;
            ForgetCooldown();
            _peak = _trough = brightness;
        }

        /// <summary>Seen ready without a flash, when the bar came back.</summary>
        public void MarkReadyAtRest()
        {
            UsedAt = null;
            Ready = true;
            ReadyLevel = null;
            DarkFrames = 0;
            HadCooldown = false;
            CooldownFrames = 0;
            ForgetCooldown();
            _peak = 0;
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
            UsedAt = null;
            Unknown = true;
            Armed = false;
            Ready = false;
            ReturnPending = false;
            ReturnFrames = 0;
            ReadyLevel = null;
            DarkFrames = 0;
            RestLevel = null;
            ActiveId = null;
            HasAtRest = false;
            HadCooldown = false;
            CooldownFrames = 0;
            ForgetCooldown();
            _peak = 0;
        }

        private void ForgetCooldown()
        {
            Cooldown = null;
            Candidate = null;
            CandidateFrames = 0;
            NextReadAt = TimeSpan.Zero;
        }
    }
}
