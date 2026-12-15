using MapleOverlay.Core.Detection;

namespace MapleOverlay.Capture;

/// <summary>
/// Something that produces frames of the game's client area: the live game (<see cref="WindowsGraphicsCaptureSource"/>)
/// or a folder of screenshots (<see cref="FolderFrameSource"/>). <see cref="CaptureService"/> pulls from it at the
/// configured rate; a source is only used from one thread at a time.
/// </summary>
public interface IFrameSource : IDisposable
{
    /// <summary>
    /// Returns the newest frame, or null if there is no new frame: the game isn't running, is minimized,
    /// or hasn't drawn anything since the last call.
    /// </summary>
    /// <remarks>
    /// The returned frame's pixels may be reused by the next call, so consumers must not keep the frame;
    /// use <see cref="CapturedFrameExtensions.Copy"/> to keep one.
    /// </remarks>
    CapturedFrame? TryGetFrame();
}

/// <summary>A source that holds something open between frames and can let go of it until the next one is asked for.</summary>
public interface ISuspendableFrameSource : IFrameSource
{
    /// <summary>Called on the capture thread when capture stops.</summary>
    void Suspend();
}
