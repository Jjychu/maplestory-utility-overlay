using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// Reads the counts of watched quickslot cells, holding while the bar isn't on screen. After that, or after a time
/// without frames (the game was minimized), each count is published again, changed or not.
/// </summary>
public sealed class ChargeSlotDetector : IDetector
{
    public const string DetectorId = "quickslot-charges";

    /// <summary>Frames further apart than this: detection was paused in between.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.5);

    private readonly (QuickslotBox Box, ChargeConfirmer Count)[] _cells;
    private readonly int _width;
    private readonly int _height;
    private readonly QuickslotBarDetector? _bar;
    private TimeSpan? _last;

    public ChargeSlotDetector(
        int clientWidth, int clientHeight, IEnumerable<(string Id, QuickslotBox Box)> cells, QuickslotBarDetector? bar = null)
    {
        _width = clientWidth;
        _height = clientHeight;
        _bar = bar;
        _cells = [.. cells.Select(c => (c.Box, new ChargeConfirmer(c.Id)))];
        RegionsOfInterest = [.. _cells.Select(c => new ClientRect(c.Box.X, c.Box.Y, c.Box.Width, c.Box.Height))];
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
            var read = ChargeCountReader.Read(frame, box.X, box.Y, box.Width, out var sure);
            if (read is null && ChargeCountReader.IsWashedOut(frame, box.X, box.Y, box.Width))
            {
                count.Hold(); // the flash after a use: not the same as no number
                continue;
            }
            count.Look(read, sure, frame.Timestamp, events);
        }
    }
}
