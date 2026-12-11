namespace MapleOverlay.Calibration;

/// <summary>A width and height in pixels.</summary>
public readonly record struct PixelSize(int Width, int Height)
{
    public bool IsPositive => Width > 0 && Height > 0;

    public override string ToString() => $"{Width}x{Height}";
}

/// <summary>
/// A rectangle in pixels. In a <see cref="CalibrationProfile"/> it is relative to the game's client area:
/// (0, 0) is the top-left pixel of the client area, not of the screen or the window frame.
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public PixelSize Size => new(Width, Height);

    public bool IsPositive => Width > 0 && Height > 0;

    /// <summary>True if the rectangle has a positive size and lies fully inside an area of <paramref name="size"/>.</summary>
    public bool FitsInside(PixelSize size) =>
        IsPositive && X >= 0 && Y >= 0 && (long)X + Width <= size.Width && (long)Y + Height <= size.Height;

    /// <summary>True if <paramref name="other"/> lies fully inside this rectangle.</summary>
    public bool Contains(PixelRect other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>This rectangle moved by (dx, dy), e.g. from client-area to screen coordinates.</summary>
    public PixelRect Offset(int dx, int dy) => this with { X = X + dx, Y = Y + dy };

    public override string ToString() => $"({X}, {Y}, {Width}x{Height})";
}
