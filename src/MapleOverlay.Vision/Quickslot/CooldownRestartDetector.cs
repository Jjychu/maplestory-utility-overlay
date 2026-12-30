using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Publishes <see cref="CooldownRestarted"/> when the cooldown number on a cell goes up. A skill used the moment it comes
/// ready may never show its white flash, so <see cref="QuickslotReadyFlashDetector"/> doesn't see it ready and misses the
/// use; its number goes from the last seconds back to the whole cooldown all the same. Only runs while fights are
/// recorded and shares nothing with the detectors that alert.
/// </summary>
/// <remarks>
/// A number is believed once two frames in a row show it. What was believed is forgotten when the bar goes, or when the
/// cells couldn't be looked at for <see cref="UnseenFor"/>: a use in that time can't be placed.
/// </remarks>
public sealed class CooldownRestartDetector : IDetector
{
    public const string DetectorId = "cooldown-restart";

    /// <summary>How often a cell is read while its number stays the same.</summary>
    public static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(0.2);

    public static readonly TimeSpan UnseenFor = TimeSpan.FromSeconds(2);

    private readonly QuickslotWatchConfig _config;
    private readonly QuickslotBarDetector? _bar;
    private readonly QuickslotCoverGuard _guard;
    private readonly IReadOnlyList<Cell> _cells;
    private TimeSpan? _seenAt;

    /// <param name="config">Cells that hold two skills are left out: which of them was used isn't known.</param>
    /// <param name="bar">Tells whether the bar is showing at all; null always counts it as showing.</param>
    public CooldownRestartDetector(QuickslotWatchConfig config, QuickslotBarDetector? bar = null, ReadRate? rate = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _bar = bar;
        _guard = new QuickslotCoverGuard(rate: rate);
        _cells = [.. config.Cells.Where(c => c.Looks is not { Count: > 1 }).Select(c => new Cell(c.SkillId, c.Box))];
    }

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements { get; } = new(
        [new RegionRequirement(KnownRegions.Quickslots, "Quickslots", IsOptional: true)],
        []);

    public IReadOnlyList<ClientRect>? RegionsOfInterest => QuickslotRegions.Of(_config, cell => CountdownReader.SideReach(cell.Width));

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        if ((_config.ExpectedFrameWidth is { } w && frame.Width != w) || (_config.ExpectedFrameHeight is { } h && frame.Height != h))
        {
            Forget();
            return;
        }
        if (_bar is not null && !_bar.IsShowing(frame))
        {
            Forget();
            return;
        }
        if (_config.BarCells.Count > 0 && _guard.Check(frame, _config.BarCells))
        {
            return;
        }
        if (_seenAt is { } last && (frame.Timestamp - last > UnseenFor || frame.Timestamp < last))
        {
            Forget();
        }
        _seenAt = frame.Timestamp;
        foreach (var cell in _cells)
        {
            if (cell.Box.FitsInside(frame.Width, frame.Height))
            {
                Read(frame, cell, events);
            }
        }
    }

    private static void Read(CapturedFrame frame, Cell cell, IEventPublisher events)
    {
        if (cell.Candidate is null && frame.Timestamp < cell.NextReadAt)
        {
            return;
        }
        cell.NextReadAt = frame.Timestamp + ReadInterval;
        var box = cell.Box;
        var number = cell.Countdown.Read(frame, box.X, box.Y, box.Width);
        // Whole minutes ("1" is 1:00 to 1:59) count as gone up only when the least they can be is above the most it was.
        if (number.AtLeast is not { } now || !(number.InCorner || CooldownSlotReader.Read(frame, box).HasNumber))
        {
            cell.Candidate = null;
            return;
        }
        var most = number.AtMost!.Value;
        if (cell.Believed is { } same && same.AtMost == most)
        {
            (cell.Believed, cell.Candidate) = ((most, frame.Timestamp), null);
            return;
        }
        if (cell.Candidate is not { } first || first.Remaining != now)
        {
            cell.Candidate = (now, frame.Timestamp); // looked at again on the next frame
            return;
        }
        if (cell.Believed is { } before && now > before.AtMost)
        {
            events.Publish(new CooldownRestarted(cell.SkillId, before.At, first.At));
        }
        (cell.Believed, cell.Candidate) = ((most, frame.Timestamp), null);
    }

    private void Forget()
    {
        foreach (var cell in _cells)
        {
            (cell.Believed, cell.Candidate, cell.NextReadAt) = (null, null, default);
        }
        _seenAt = null;
    }

    private sealed class Cell(string skillId, QuickslotBox box)
    {
        public string SkillId { get; } = skillId;

        public QuickslotBox Box { get; } = box;

        public IconNumberReader Countdown { get; } = new(onSkill: true);

        /// <summary>The number last believed (the most it can stand for) and when it was last seen.</summary>
        public (TimeSpan AtMost, TimeSpan At)? Believed { get; set; }

        /// <summary>Another number, seen once.</summary>
        public (TimeSpan Remaining, TimeSpan At)? Candidate { get; set; }

        public TimeSpan NextReadAt { get; set; }
    }
}
