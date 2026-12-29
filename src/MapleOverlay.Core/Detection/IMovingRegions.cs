namespace MapleOverlay.Core.Detection;

/// <summary>
/// A detector whose <see cref="IDetector.RegionsOfInterest"/> changes while it runs (it looks for something, then reads
/// only where it found it).
/// </summary>
public interface IMovingRegions
{
    /// <summary>
    /// Raised on the capture thread, from inside <see cref="IDetector.Process"/>, when the rectangles to read changed.
    /// Frames already on their way were read for the old ones and are skipped, so change them rarely.
    /// </summary>
    event EventHandler? RegionsChanged;
}
