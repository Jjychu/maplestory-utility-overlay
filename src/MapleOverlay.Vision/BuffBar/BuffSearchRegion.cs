namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// A rectangle in pixels relative to the game's client area ((0, 0) is its top-left pixel), the same
/// convention as calibration profiles. Vision has its own type because it may only reference Core.
/// </summary>
public readonly record struct BuffSearchRegion(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    /// <summary>True if the rectangle has a positive size and lies fully inside a <paramref name="width"/> x <paramref name="height"/> area.</summary>
    public bool FitsInside(int width, int height) =>
        Width > 0 && Height > 0 && X >= 0 && Y >= 0 && (long)X + Width <= width && (long)Y + Height <= height;

    public override string ToString() => $"({X}, {Y}, {Width}x{Height})";
}
