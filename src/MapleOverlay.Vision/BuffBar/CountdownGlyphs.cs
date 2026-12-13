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
}
