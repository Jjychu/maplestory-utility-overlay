using MapleOverlay.Core;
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

/// <summary>A source that may sleep until a fresh frame arrives instead of returning one that has been waiting.</summary>
internal interface IPacedFrameSource : IFrameSource
{
    /// <summary>As <see cref="IFrameSource.TryGetFrame"/>.</summary>
    /// <param name="behind">The reads can't keep up with the asked rate: don't wait if there is a frame to return.</param>
    /// <param name="waited">How much of the call was spent asleep, which is not work.</param>
    CapturedFrame? TryGetFrame(bool behind, out TimeSpan waited);
}

/// <summary>A source that can read back only parts of the client area, when the consumers need nothing else.</summary>
public interface IRegionFrameSource : IFrameSource
{
    /// <summary>
    /// Reads only these client-area rectangles from now on (null: the whole client area, the default). The frames keep
    /// the whole client's size and coordinates, with the rest of the image not valid, and carry this very list in
    /// <see cref="CapturedFrame.ReadRegions"/>, so a consumer can tell which list a frame was read for. Safe to call from
    /// any thread; the next frame read uses it. The list must not be changed afterwards.
    /// </summary>
    void SetRegions(IReadOnlyList<ClientRect>? regions);
}
