using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>Result of calibrating one cell's ready-flash threshold.</summary>
/// <param name="Threshold">Mean grey level to store as <see cref="WatchedQuickslotCell.ReadyThreshold"/>.</param>
/// <param name="IsReliable">
/// False when the samples leave too little room between "not ready" and the flash; the wizard should ask
/// for new captures or let the player set an override.
/// </param>
/// <param name="MaxNotReady">Brightest sample that was not a ready flash (at rest, cooldown, last-5 s blink).</param>
/// <param name="MinReadyFlash">Dimmest ready-flash sample, or null if none was given.</param>
public sealed record ReadyFlashCalibration(double Threshold, bool IsReliable, double MaxNotReady, double? MinReadyFlash);

/// <summary>
/// Works out a cell's ready-flash threshold from the player's own captures: frames of the cell when it is
/// not flashing (at rest, on cooldown, during the last-5 s blink) and, ideally, frames at the ready flash.
/// </summary>
public static class ReadyFlashCalibrator
{
    /// <summary>Without flash samples, the threshold sits at least this far above the brightest non-ready sample.</summary>
    public const double MarginWithoutFlash = 40;

    /// <summary>The flash must be at least this much brighter than every non-ready sample to be reliable.</summary>
    public const double MinSeparation = 2 * QuickslotWatchConfig.DefaultRearmMargin;

    /// <summary>Thresholds above this are too close to pure white to be dependable.</summary>
    public const double MaxUsableThreshold = 245;

    public static ReadyFlashCalibration Calibrate(IEnumerable<double> notReadyMeans, IEnumerable<double>? readyFlashMeans = null)
    {
        ArgumentNullException.ThrowIfNull(notReadyMeans);
        var notReady = notReadyMeans.ToList();
        if (notReady.Count == 0)
        {
            throw new ArgumentException("At least one non-ready sample is needed.", nameof(notReadyMeans));
        }
        var flash = readyFlashMeans?.ToList() ?? [];
        if (notReady.Concat(flash).Any(v => double.IsNaN(v) || v < 0 || v > 255))
        {
            throw new ArgumentOutOfRangeException(nameof(notReadyMeans), "Samples must be grey levels 0–255.");
        }

        var maxNotReady = notReady.Max();
        if (flash.Count == 0)
        {
            var threshold = Math.Max(QuickslotWatchConfig.DefaultReadyThreshold, maxNotReady + MarginWithoutFlash);
            return new ReadyFlashCalibration(
                Math.Min(threshold, 255), threshold <= MaxUsableThreshold, maxNotReady, null);
        }

        // The midpoint keeps the threshold below the fading flash too: on the golden screenshots the
        // fade is still ~195 while the midpoint between rest (~115) and peak (~220) is ~170.
        var minFlash = flash.Min();
        var midpoint = (maxNotReady + minFlash) / 2;
        var reliable = minFlash - maxNotReady >= MinSeparation && midpoint <= MaxUsableThreshold;
        return new ReadyFlashCalibration(Math.Clamp(midpoint, 1, 255), reliable, maxNotReady, minFlash);
    }

    /// <summary>Calibrates from captured frames of the cell at <paramref name="box"/>.</summary>
    public static ReadyFlashCalibration Calibrate(
        QuickslotBox box, IEnumerable<CapturedFrame> notReadyFrames, IEnumerable<CapturedFrame>? readyFlashFrames = null)
    {
        ArgumentNullException.ThrowIfNull(notReadyFrames);
        return Calibrate(
            notReadyFrames.Select(f => QuickslotBrightness.MeanGrey(f, box)).ToList(),
            readyFlashFrames?.Select(f => QuickslotBrightness.MeanGrey(f, box)).ToList());
    }
}
