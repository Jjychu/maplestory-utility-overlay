namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// Where an icon shows its countdown number, in pixels of a 32 px icon: the rows the digits fill, whether they are
/// centred or start at the icon's left edge, and the parts of the icon matched while the number is left out.
/// </summary>
/// <param name="DigitsTop">Row of the top of the digits' fill.</param>
/// <param name="LeftAligned">The first digit starts near the icon's left edge (a bind's number) instead of the number being centred.</param>
/// <param name="Bands">Compared rectangles (left, top, right, bottom), none touching the number.</param>
/// <param name="Glyphs">The font's digit shapes.</param>
/// <param name="DigitHeight">Rows the digits fill.</param>
/// <param name="MaxGap">The most (1x pixels) between one digit's fill and the next.</param>
public sealed record CountdownLayout(
    int DigitsTop, bool LeftAligned, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> Bands,
    IReadOnlyList<(char Character, string[] Rows)>? Glyphs = null, int DigitHeight = CountdownGlyphs.Height, float MaxGap = 3.5f)
{
    /// <summary>The digit shapes read (the buff icons' font unless set).</summary>
    public IReadOnlyList<(char Character, string[] Rows)> Font => Glyphs ?? CountdownGlyphs.All;

    /// <summary>How far right of the icon's edge a left-aligned number's fill starts (1x pixels), and how far off it may be.</summary>
    internal const float LeftInset = 2f;
    internal const float LeftTolerance = 3f;

    /// <summary>A buff icon: the number is centred in rows 12-20.</summary>
    public static CountdownLayout Centered { get; } = new(
        CountdownGlyphs.Top, false, [(2, 2, 30, 6), (2, 6, 30, 9), (2, 23, 30, 27), (2, 27, 30, 30)]);

    /// <summary>
    /// The debuffs under the boss HP bar: the number sits in the icon's lower left corner (measured on the maintainer's
    /// 720p frames, 2026-12-18: the fill starts 2 px right of the icon's left edge, its top 22 rows below the icon's top). The top rows are left out too: the map window's title bar can cover them.
    /// </summary>
    public static CountdownLayout BottomLeft { get; } = new(
        22, true, [(2, 6, 30, 20), (18, 20, 30, 30)], CountdownGlyphs.Debuff, 8, 4.5f);
}
