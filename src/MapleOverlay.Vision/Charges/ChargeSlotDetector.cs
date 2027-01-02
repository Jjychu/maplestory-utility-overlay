using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// Reads the counts of watched quickslot cells, holding while the bar isn't on screen. After that, or after a time
/// without frames (the game was minimized), each count is published again, changed or not. Of some cells the uses are told
/// instead (<see cref="ChargeUseCounter"/>).
/// </summary>
public sealed class ChargeSlotDetector : IDetector
{
    public const string DetectorId = "quickslot-charges";

    /// <summary>Frames further apart than this: detection was paused in between.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.5);

    private readonly (QuickslotBox Box, ChargeConfirmer Count)[] _cells;
    private readonly (QuickslotBox Box, ChargeUseCounter Uses, IconLook Look, IconNumberReader Number, CastCounter Casts)[] _used;
    private readonly int _width;
    private readonly int _height;
    private readonly QuickslotBarDetector? _bar;
    private TimeSpan? _last;

    /// <param name="cells">Each with the most charges it can have if its uses are to be told, null for its count.</param>
    public ChargeSlotDetector(
        int clientWidth, int clientHeight, IReadOnlyList<(string Id, QuickslotBox Box, int? CountUses)> cells, QuickslotBarDetector? bar = null)
    {
        _width = clientWidth;
        _height = clientHeight;
        _bar = bar;
        _cells = [.. cells.Where(c => c.CountUses is null).Select(c => (c.Box, new ChargeConfirmer(c.Id, onBar: true)))];
        _used = [.. cells.Where(c => c.CountUses is not null).Select(c => (c.Box, new ChargeUseCounter(c.Id, c.CountUses!.Value), new IconLook(), new IconNumberReader(onSkill: true), new CastCounter()))];
        RegionsOfInterest = [.. cells.Select(c =>
        {
            var side = c.CountUses is null ? 0 : CountdownReader.SideReach(c.Box.Width);
            return new ClientRect(c.Box.X - side, c.Box.Y, c.Box.Width + 2 * side, c.Box.Height);
        })];
    }

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public IReadOnlyList<ClientRect>? RegionsOfInterest { get; }

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        if (frame.Width != _width || frame.Height != _height || _bar?.IsShowing(frame) == false)
        {
            foreach (var (_, count) in _cells)
            {
                count.Hold();
                count.Forget();
            }
            foreach (var (_, uses, _, _, casts) in _used)
            {
                uses.Unseen(frame.Timestamp);
                casts.Unseen();
            }
            return;
        }
        var paused = _last is { } last && frame.Timestamp - last > Pause;
        _last = frame.Timestamp;
        foreach (var (box, count) in _cells)
        {
            if (paused)
            {
                count.Forget();
            }
            if (CastFrame.Read(frame, box).IsThere)
            {
                count.Hold(); // the frame covers part of the number: the last one stays until it can be read again
                continue;
            }
            var (read, sure, _) = count.Read(frame, box.X, box.Y, box.Width);
            if (read is null && ChargeCountReader.IsWashedOut(frame, box.X, box.Y, box.Width))
            {
                count.Hold(); // the flash after a use: not the same as no number
                continue;
            }
            count.Look(read, sure, frame.Timestamp, events);
        }
        foreach (var (box, uses, look, number, casts) in _used)
        {
            var castFrame = CastFrame.Read(frame, box);
            if (castFrame.IsThere)
            {
                Tell(uses.Id, casts.Look(castFrame, frame.Timestamp), uses, events);
                continue; // the frame covers the number
            }
            var (read, sure, atLeft) = ChargeCountReader.Look(frame, box.X, box.Y, box.Width, look.NumberAtLeft);
            if (read is not null || IsInSight(frame, box, look))
            {
                Tell(uses.Id, casts.LookWithout(frame.Timestamp), uses, events);
                uses.Look(read, CooldownSlotReader.Read(frame, box).HasNumber || number.Read(frame, box.X, box.Y, box.Width).InCorner, frame.Timestamp, events);
            }
            if (read is not null && sure && read == uses.Count)
            {
                look.Learn(frame, box, atLeft);
            }
        }
    }

    private static void Tell(string id, CastSeen seen, ChargeUseCounter uses, IEventPublisher events)
    {
        if (seen.Cast is not { } at)
        {
            return;
        }
        if (seen.IsFirst)
        {
            uses.ToldAlready();
        }
        System.Diagnostics.Trace.TraceInformation($"A use of {id} was counted from the orange frame{(seen.IsFirst ? " (first cast of a charge)" : "")}.");
        events.Publish(new ChargeUsed(id, at));
    }

    // Neither covered nor behind the white flash after a use.
    private static bool IsInSight(CapturedFrame frame, QuickslotBox box, IconLook look) =>
        !ChargeCountReader.IsWashedOut(frame, box.X, box.Y, box.Width) && look.IsInSight(frame, box);
}
