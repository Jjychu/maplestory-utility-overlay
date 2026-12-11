namespace MapleOverlay.Core;

/// <summary>
/// A rectangle in the game's client-area pixels: (0, 0) is the top-left pixel of the client area, not of the
/// screen. Used for calibrated boxes such as a quickslot cell, e.g. as the target of a glow alert.
/// </summary>
public readonly record struct ClientRect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public int Right => X + Width;

    public int Bottom => Y + Height;

    public override string ToString() => $"({X}, {Y}, {Width}x{Height})";
}
