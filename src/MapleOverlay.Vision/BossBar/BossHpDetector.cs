using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.BossBar;

/// <summary>Reads the HP % under the boss's portrait. Runs right after the boss bar detector. Not built yet: publishes nothing.</summary>
public sealed class BossHpDetector : IDetector
{
    public const string DetectorId = "boss-hp";

    /// <param name="boss">Its last sighting says whether a boss bar is on the frame.</param>
    /// <param name="scale">The game's UI scale; only whole numbers are read (see <see cref="IsSupported"/>).</param>
    public BossHpDetector(BossHpBarDetector boss, int clientWidth, int clientHeight, double scale)
    {
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientHeight);
        if (!IsSupported(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Only whole UI scales can be read.");
        }
    }

    /// <summary>The text is matched pixel by pixel, which a scale like 1.5 blurs.</summary>
    public static bool IsSupported(double scale) => scale is >= 1 and <= 8 && scale == Math.Floor(scale);

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public IReadOnlyList<ClientRect>? RegionsOfInterest => [];

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
    }
}
