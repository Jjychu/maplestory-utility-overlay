namespace MapleOverlay.App.Settings;

/// <summary>The small picture for each page in the Compact rail (Segoe MDL2 Assets glyphs); a page without one shows its first letter.</summary>
internal static class PageIcons
{
    public const string Font = "Segoe MDL2 Assets";

    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Home"] = "\uE80F",
        ["Detection"] = "\uE7B3",
        ["Skill Notifier"] = "\uE945",
        ["Summon Notifier"] = "\uE716",
        ["Fatal Tracker"] = "\uE916",
        ["Boss Bind"] = "\uE71B",
        ["Charge Tracker"] = "\uE8EF",
        ["General"] = "\uE713",
        ["Banners"] = "\uE7C1",
        ["Boss fights"] = "\uE7BA",
    };

    public static string For(string title) =>
        Glyphs.TryGetValue(title, out var glyph) ? glyph : title.Length > 0 ? title[..1].ToUpperInvariant() : "?";

    /// <summary>True for the letter fallback, which is not in the symbol font.</summary>
    public static bool IsGlyph(string title) => Glyphs.ContainsKey(title);
}
