namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// Where an icon shows its countdown number, in pixels of a 32 px icon: the rows the digits fill, whether they are
/// centred or start at the icon's left edge, and the parts of the icon matched while the number is left out.
/// </summary>
/// <param name="DigitsTop">Row of the top of the digits' fill.</param>
/// <param name="LeftAligned">The first digit starts near the icon's left edge (a bind's number) instead of the number being centred.</param>
/// <param name="Bands">Compared rectangles (left, top, right, bottom), none touching the number.</param>
public sealed record CountdownLayout(int DigitsTop, bool LeftAligned, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> Bands)
{
    /// <summary>How far right of the icon's edge a left-aligned number's fill starts (1x pixels), and how far off it may be.</summary>
    internal const float LeftInset = 1.5f;
    internal const float LeftTolerance = 3.5f;

    /// <summary>A buff icon: the number is centred in rows 12-20.</summary>
    public static CountdownLayout Centered { get; } = new(
        CountdownGlyphs.Top, false, [(2, 2, 30, 6), (2, 6, 30, 9), (2, 23, 30, 27), (2, 27, 30, 30)]);

    /// <summary>
    /// The debuffs under the boss HP bar: the number sits in the icon's lower left corner (measured on the maintainer's
    /// 720p and 1440p frames, 2026-12-18). The top rows are left out too: the map window's title bar can cover them.
    /// </summary>
    public static CountdownLayout BottomLeft { get; } = new(22, true, [(2, 6, 30, 20), (18, 20, 30, 30)]);
}
