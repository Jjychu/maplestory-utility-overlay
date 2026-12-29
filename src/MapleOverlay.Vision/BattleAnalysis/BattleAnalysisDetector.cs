using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.BattleAnalysis;

/// <summary>Finds the game's Battle Analysis panel and reads its total damage and duration. Not built yet: publishes nothing.</summary>
public sealed class BattleAnalysisDetector : IDetector, IMovingRegions
{
    public const string DetectorId = "battle-analysis";

    /// <param name="scale">The game's UI scale; only whole numbers are read (see <see cref="IsSupported"/>).</param>
    public BattleAnalysisDetector(int clientWidth, int clientHeight, double scale)
    {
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

    public event EventHandler? RegionsChanged
    {
        add { }
        remove { }
    }

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
    }
}
