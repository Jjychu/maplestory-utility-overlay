namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// The shapes of the game's buff countdown font at 1x (a 32 px icon), measured on the golden screenshots,
/// where every digit comes out identical at 1x and exactly doubled at 2x. Each cell is how much yellow
/// fill it has, 0 ('.') to 9. All glyphs are 9 rows tall and sit 12 rows below the top of the icon, with
/// a dark outline around them.
/// </summary>
public static class CountdownGlyphs
{
    /// <summary>Icon size the shapes are drawn for.</summary>
    public const int BaseIconSize = 32;

    public const int Height = 9;

    /// <summary>Top row of the text inside a 1x icon.</summary>
    public const int Top = 12;

    public static IReadOnlyList<(char Character, string[] Rows)> All { get; } =
    [
        ('0', ["499994", "86..68", "95..59", "95..59", "95..59", "95..59", "95..59", "774477", "279972"]),
        ('1', ["479", "989", "459", ".59", ".59", ".59", ".59", ".59", ".49"]),
        ('2', ["79997", "21.29", "....9", "...49", "..296", ".177.", ".781.", "69544", "89999"]),
        ('3', ["99996", "2..69", "...59", "24477", "59995", "...69", "...59", "54478", "89973"]),
        ('4', ["...89.", "..599.", "..979.", ".5859.", "19459.", "695694", "799999", "...59.", "...49."]),
        ('5', ["99998", "95...", "95...", "9642.", "99995", "...69", "...59", "54478", "89973"]),
        ('6', ["289998", "773...", "95..12", "95341.", "999995", "952.69", "95..59", "884477", "389983"]),
        ('7', ["799999", "....77", "...394", "...77.", "..294.", "..58..", ".195..", ".59...", ".95..."]),
        ('8', ["599885", "96..58", "95..58", "695595", "399981", "882277", "95..59", "884478", "379983"]),
        ('9', ["499995", "85..69", "95..59", "95.159", "599999", ".14359", "....59", "444587", "799861"]),
        (':', ["..", "..", "49", "48", "..", "..", "48", "49", ".."]),
    ];

    /// <summary>
    /// The font of the debuff numbers under the boss HP bar: 8 rows tall, digits 5 columns wide (a 1 is 2) and 4 columns
    /// apart. Taken from the maintainer's 720p frames (2026-12-18), where it is exact; every digit read the same each
    /// time it showed. The lower rows are a darker orange (7-8).
    /// </summary>
    public static IReadOnlyList<(char Character, string[] Rows)> Debuff { get; } =
    [
        ('0', [".999.", "9...9", "9...9", "9...9", "8...8", "8...8", "8...8", ".777."]),
        ('1', [".9", "99", ".9", ".9", ".8", ".8", ".8", ".7"]),
        ('2', [".999.", "9...9", "9...9", "....9", "...8.", "..8..", ".8...", "77777"]),
        ('3', [".999.", "9...9", "....9", "..99.", "....8", "....8", "8...8", ".777."]),
        ('4', ["...9.", "..99.", ".9.9.", "9..9.", "8..8.", "88888", "...8.", "...7."]),
        ('5', ["99999", "9....", "9....", "9999.", "8...8", "....8", "8...8", ".777."]),
        ('6', [".999.", "9...9", "9....", "9999.", "8...8", "8...8", "8...8", ".777."]),
        ('7', ["99999", "....9", "....9", "...9.", "...8.", "..8..", "..8..", "..7.."]),
        ('8', [".999.", "9...9", "9...9", ".999.", "8...8", "8...8", "8...8", ".777."]),
        ('9', [".999.", "9...9", "9...9", "9...9", ".8888", "....8", "8...8", ".777."]),
    ];

    /// <summary>
    /// The small centred countdown (the game's "Middle, Normal"): the <see cref="Debuff"/> digits with a colon. The digits
    /// and the colon were read off the maintainer's 1440p Ideal frames (2026-12-30), where each 1x pixel is exactly doubled.
    /// </summary>
    public static IReadOnlyList<(char Character, string[] Rows)> Small { get; } =
        [.. Debuff, (':', [".", ".", "9", ".", ".", ".", "8", "."])];

    /// <summary>
    /// The corner countdown (the game's "Side, Normal") and the white minutes: 9 rows tall, digits 6 columns wide (a 1 is
    /// 3). From the same frames; only the shape is here, the colour differs (see <see cref="CountdownInk"/>).
    /// </summary>
    public static IReadOnlyList<(char Character, string[] Rows)> Corner { get; } =
    [
        ('0', [".9999.", "9....9", "9....9", "9....9", "9....9", "9....9", "9....9", "9....9", ".9999."]),
        ('1', ["..9", "999", "..9", "..9", "..9", "..9", "..9", "..9", "..9"]),
        ('2', [".9999.", "9....9", ".....9", ".....9", "....9.", "..99..", ".9....", "9.....", "999999"]),
        ('3', [".9999.", "9....9", ".....9", ".....9", "..999.", ".....9", ".....9", "9....9", ".9999."]),
        ('4', ["....9.", "...99.", "..9.9.", ".9..9.", "9...9.", "999999", "....9.", "....9.", "....9."]),
        ('5', ["999999", "9.....", "9.....", "99999.", ".....9", ".....9", ".....9", "9....9", ".9999."]),
        ('6', ["..999.", ".9....", "9.....", "99999.", "9....9", "9....9", "9....9", "9....9", ".9999."]),
        ('7', ["999999", ".....9", "....9.", "....9.", "...9..", "...9..", "..9...", "..9...", ".9...."]),
        ('8', [".9999.", "9....9", "9....9", "9....9", ".9999.", "9....9", "9....9", "9....9", ".9999."]),
        ('9', [".9999.", "9....9", "9....9", "9....9", "9....9", ".99999", ".....9", ".....9", ".9999."]),
        (':', [".", "9", "9", ".", ".", ".", "9", "9", "."]),
    ];
}
