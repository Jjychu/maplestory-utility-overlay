namespace MapleOverlay.Core;

/// <summary>
/// The game scene inside a window that was dragged bigger than the scene ("expanded UI"): a rectangle in client
/// pixels. Its top edge is always 0 (the scene touches the top of the window), its left edge can be anywhere, and its
/// size is one of the game's <see cref="Resolutions"/>. Everything that reads the window size reads this instead, so a
/// window with no extra space (no game area saved) behaves as before. See docs/briefs/expanded-ui.md.
/// </summary>
public readonly record struct GameArea(int Left, int Width, int Height)
{
    /// <summary>The sizes the game can be set to, plus the one character select and the cash shop use (1366x768).</summary>
    public static IReadOnlyList<(int Width, int Height)> Resolutions { get; } =
        [(1024, 768), (1280, 720), (1366, 768), (1920, 1080), (1920, 1200), (2560, 1440)];

    /// <summary>True when the window is exactly one of the game's sizes: the whole window is the game, whatever was saved.</summary>
    public static bool IsGameSize(int width, int height) => Resolutions.Any(r => r.Width == width && r.Height == height);

    /// <summary>The area as a rectangle in client pixels (top edge 0).</summary>
    public ClientRect Bounds => new(Left, 0, Width, Height);

    /// <summary>True when the area lies inside a window of this size.</summary>
    public bool FitsIn(int windowWidth, int windowHeight) =>
        Left >= 0 && Width > 0 && Height > 0 && Left + Width <= windowWidth && Height <= windowHeight;

    /// <summary>
    /// The game area as the rest of the app sees it: <paramref name="saved"/> when it lies inside the window, else the whole
    /// client area (no game area saved, or the window shrank back below the scene).
    /// </summary>
    public static ClientRect Effective(GameArea? saved, int windowWidth, int windowHeight) =>
        saved is { } area && area.FitsIn(windowWidth, windowHeight) && !IsGameSize(windowWidth, windowHeight)
            ? area.Bounds
            : new ClientRect(0, 0, windowWidth, windowHeight);

    /// <summary>
    /// Snaps a drawn box to the closest resolution that fits the window (by how far its width and height are from
    /// the box's); the left edge is kept, moved left only as far as needed to stay inside the window. Null when no resolution fits.
    /// </summary>
    public static GameArea? Snap(int boxLeft, int boxWidth, int boxHeight, int windowWidth, int windowHeight)
    {
        (int Width, int Height)? best = null;
        var bestDistance = long.MaxValue;
        foreach (var size in Resolutions)
        {
            if (size.Width > windowWidth || size.Height > windowHeight)
            {
                continue;
            }
            long distance = Math.Abs(size.Width - boxWidth) + Math.Abs(size.Height - boxHeight);
            if (distance < bestDistance)
            {
                best = size;
                bestDistance = distance;
            }
        }
        return best is { } chosen
            ? new GameArea(Math.Clamp(boxLeft, 0, windowWidth - chosen.Width), chosen.Width, chosen.Height)
            : null;
    }

    /// <summary>Moves the left edge by <paramref name="dx"/> pixels, staying inside the window.</summary>
    public GameArea MovedBy(int dx, int windowWidth) =>
        this with { Left = Math.Clamp(Left + dx, 0, Math.Max(0, windowWidth - Width)) };

    /// <summary>
    /// Steps to the next (<paramref name="direction"/> &gt; 0) or previous resolution in size order that fits the window;
    /// stays as it is when there is none. The left edge is kept, moved left only as far as needed.
    /// </summary>
    public GameArea SteppedBy(int direction, int windowWidth, int windowHeight)
    {
        var bySize = Resolutions.OrderBy(r => (long)r.Width * r.Height).ThenBy(r => r.Width).ToList();
        var (width, height) = (Width, Height);
        var current = bySize.FindIndex(r => r.Width == width && r.Height == height);
        var step = Math.Sign(direction);
        for (var i = current + step; i >= 0 && i < bySize.Count && step != 0; i += step)
        {
            var next = bySize[i];
            if (next.Width <= windowWidth && next.Height <= windowHeight)
            {
                return new GameArea(Math.Clamp(Left, 0, windowWidth - next.Width), next.Width, next.Height);
            }
        }
        return this;
    }
}
