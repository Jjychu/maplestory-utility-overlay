namespace MapleOverlay.Capture;

/// <summary>Pure geometry for turning a whole-window capture into a client-area frame.</summary>
public static class CaptureGeometry
{
    /// <summary>
    /// Where the client area sits inside a captured window image. Windows Graphics Capture captures the window's
    /// visible bounds (title bar and borders included), so the client area is offset by the difference of the two
    /// rectangles. The result is clipped to the captured image; empty if they don't overlap.
    /// </summary>
    /// <param name="visibleBounds">The window's visible bounds on screen (what was captured).</param>
    /// <param name="clientBounds">The client area on screen.</param>
    /// <param name="capturedWidth">Width of the captured image.</param>
    /// <param name="capturedHeight">Height of the captured image.</param>
    public static PixelRect ClientAreaInCapture(
        PixelRect visibleBounds, PixelRect clientBounds, int capturedWidth, int capturedHeight)
    {
        var client = new PixelRect(
            clientBounds.X - visibleBounds.X, clientBounds.Y - visibleBounds.Y, clientBounds.Width, clientBounds.Height);
        return client.Intersect(new PixelRect(0, 0, capturedWidth, capturedHeight));
    }
}
