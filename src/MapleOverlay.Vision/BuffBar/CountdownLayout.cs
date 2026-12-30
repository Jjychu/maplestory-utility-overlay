namespace MapleOverlay.Vision.BuffBar;

/// <summary>The colour of a countdown's digits: what the reader takes for ink.</summary>
public enum CountdownInk
{
    /// <summary>Yellow, as in the middle of an icon.</summary>
    Yellow,

    /// <summary>Yellow at the top of the digit through orange to red at the bottom, as in an icon's corner.</summary>
    YellowToRed,

    /// <summary>White to light blue: whole minutes.</summary>
    White,
}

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

    /// <summary>The number ends near the icon's right edge instead of being centred.</summary>
    public bool RightAligned { get; init; }

    public CountdownInk Ink { get; init; }

    /// <summary>The number is so near the icon's top or bottom edge that nothing past that edge is looked at.</summary>
    internal bool InsideIcon { get; init; }

    /// <summary>
    /// The number is whole minutes: up to two digits, and white, which icon art often is, so a digit has to match better.
    /// </summary>
    internal bool IsMinutes => Ink == CountdownInk.White;

    /// <summary>How far left of the icon's right edge a right-aligned number's fill ends (1x pixels).</summary>
    internal const float RightInset = 2f;

    /// <summary>How far right of the icon's edge a left-aligned number's fill starts (1x pixels), and how far off it may be.</summary>
    internal const float LeftInset = 2f;
    internal const float LeftTolerance = 3f;

    /// <summary>A buff icon: the number is centred in rows 12-20.</summary>
    public static CountdownLayout Centered { get; } = new(
        CountdownGlyphs.Top, false, [(2, 2, 30, 6), (2, 6, 30, 9), (2, 23, 30, 27), (2, 27, 30, 30)]);

    /// <summary>
    /// The part of a buff icon that no number covers, in the middle or in the corner: its top. The saved picture can have its
    /// number in one place and the screen in the other.
    /// </summary>
    internal static IReadOnlyList<(int Left, int Top, int Right, int Bottom)> ClearOfEveryNumber { get; } = [(2, 2, 30, 6), (2, 6, 30, 9)];

    /// <summary>
    /// The debuffs under the boss HP bar: the number sits in the icon's lower left corner (measured on the maintainer's
    /// 720p frames, 2026-12-18: the fill starts 2 px right of the icon's left edge, its top 22 rows below the icon's top). The top rows are left out too: the map window's title bar can cover them.
    /// </summary>
    public static CountdownLayout BottomLeft { get; } = new(
        22, true, [(2, 6, 30, 20), (18, 20, 30, 30)], CountdownGlyphs.Debuff, 8, 4.5f);

    // The game's other ways to show the number ("Show Hotkeys & Buff Duration" and "Quick Slot and Buff Display Method"),
    // measured on the maintainer's 1440p frames of 2026-12-30.

    /// <summary>"Middle, Normal", on buffs and skills: the small font, centred in rows 12-19.</summary>
    public static CountdownLayout CenteredSmall { get; } = new(12, false, Centered.Bands, CountdownGlyphs.Small, 8);

    /// <summary>"Side, Normal" on a skill: rows 2-10 at the top right.</summary>
    public static CountdownLayout SkillCorner { get; } = new(2, false, Centered.Bands, CountdownGlyphs.Corner)
    {
        RightAligned = true, Ink = CountdownInk.YellowToRed, InsideIcon = true,
    };

    /// <summary>"Side, Normal" on a buff: rows 21-29 at the bottom left.</summary>
    public static CountdownLayout BuffCorner { get; } = new(21, true, Centered.Bands, CountdownGlyphs.Corner)
    {
        Ink = CountdownInk.YellowToRed, InsideIcon = true,
    };

    /// <summary>The whole minutes on a skill from one minute up, with the game's "Default" display method.</summary>
    public static CountdownLayout SkillMinutes { get; } = SkillCorner with { Ink = CountdownInk.White };

    /// <summary>The whole minutes on a buff: with "Default", and on long consumable buffs with every method.</summary>
    public static CountdownLayout BuffMinutes { get; } = BuffCorner with { Ink = CountdownInk.White };
}
