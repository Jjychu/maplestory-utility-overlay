using MapleOverlay.Core.Settings;

namespace MapleOverlay.Core.Alerts;

/// <summary>The effects the player took out of the dropdowns, by enum name, as saved.</summary>
public sealed class HiddenEffectList
{
    public List<string> Patterns { get; set; } = [];

    public List<string> GlowStyles { get; set; } = [];

    /// <summary>The dropdowns list everything in one run, without headings.</summary>
    public bool PlainList { get; set; }
}

/// <summary>
/// Which screen effect patterns and quickslot glow styles the dropdowns leave out. Hiding one changes nothing that already
/// uses it. Shared by every character; nothing is hidden until <see cref="Use"/> gives it somewhere to be saved.
/// </summary>
public static class HiddenEffects
{
    public const string SectionKey = "hidden-effects";

    private static ISettingsSection? _section;

    public static void Use(ISettingsSection? section) => _section = section;

    public static bool IsHidden(ScreenGlowPattern pattern) => Read().Patterns.Contains(pattern.ToString());

    public static bool IsHidden(GlowStyle style) => Read().GlowStyles.Contains(style.ToString());

    public static void Set(ScreenGlowPattern pattern, bool hidden) => Change(l => l.Patterns, pattern.ToString(), hidden);

    public static void Set(GlowStyle style, bool hidden) => Change(l => l.GlowStyles, style.ToString(), hidden);

    /// <summary>Whether the dropdowns list effects under headings (they do until the player chooses one plain list).</summary>
    public static bool Grouped
    {
        get => !Read().PlainList;
        set
        {
            var list = Read();
            list.PlainList = !value;
            _section?.Set(list);
        }
    }

    public static void ShowAll() => _section?.Set(new HiddenEffectList { PlainList = !Grouped });

    public static void HideAll() => _section?.Set(new HiddenEffectList
    {
        PlainList = !Grouped,
        Patterns = [.. Enum.GetNames<ScreenGlowPattern>()],
        GlowStyles = [.. Enum.GetNames<GlowStyle>()],
    });

    private static void Change(Func<HiddenEffectList, List<string>> pick, string name, bool hidden)
    {
        var list = Read();
        var names = pick(list);
        names.Remove(name);
        if (hidden)
        {
            names.Add(name);
        }
        _section?.Set(list);
    }

    private static HiddenEffectList Read()
    {
        var list = _section?.Get<HiddenEffectList>() ?? new();
        // A hand-edited file can say null.
        list.Patterns ??= [];
        list.GlowStyles ??= [];
        return list;
    }
}
