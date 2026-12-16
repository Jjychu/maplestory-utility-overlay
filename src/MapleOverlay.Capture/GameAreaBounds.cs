using MapleOverlay.Core;

namespace MapleOverlay.Capture;

/// <summary>Applies the saved <see cref="GameArea"/> to the window's client bounds (expanded UI).</summary>
public static class GameAreaBounds
{
    /// <summary>
    /// The scene's rectangle in screen pixels: inside <paramref name="client"/> when the area fits it, else the whole client area.
    /// </summary>
    public static PixelRect Within(PixelRect client, GameArea? area)
    {
        var rect = GameArea.Effective(area, client.Width, client.Height);
        return new PixelRect(client.X + rect.X, client.Y + rect.Y, rect.Width, rect.Height);
    }
}
