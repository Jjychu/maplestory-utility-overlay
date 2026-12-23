using System.Text.Json;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.Core.Alerts;

/// <summary>A named screen effect: every layer with every setting it has.</summary>
public sealed class ScreenEffectPreset
{
    public const int MaxNameLength = 30;

    public string Name { get; set; } = "";

    /// <summary>The first layer. Its <see cref="ScreenGlowOptions.Enabled"/> and <see cref="ScreenGlowOptions.Third"/> are not used.</summary>
    public ScreenGlowOptions First { get; set; } = new();

    /// <summary>The second layer, on or off, with the third kept in it.</summary>
    public ScreenGlowOptions Second { get; set; } = new();

    /// <summary>A copy of the screen effect <paramref name="choice"/> has now.</summary>
    public static ScreenEffectPreset Capture(string name, IScreenGlowChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var first = new ScreenGlowOptions();
        ScreenGlowLimits.CopyLayer(choice, first);
        return new ScreenEffectPreset { Name = name, First = first, Second = choice.Second?.Clone() ?? new() };
    }

    /// <summary>Gives <paramref name="choice"/> this screen effect; layers the preset doesn't have are switched off.</summary>
    public void ApplyTo(IScreenGlowChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ScreenGlowLimits.CopyLayer(First, choice);
        choice.Second?.CopyFrom(Second);
    }

    /// <summary>Whether <paramref name="choice"/> looks exactly like this preset.</summary>
    public bool Matches(IScreenGlowChoice choice) => Signature() == Capture(Name, choice).Signature();

    private string Signature() => $"{First.Signature()}|{(Second.Enabled ? Second.Signature() : Second.Third is { Enabled: true } third ? third.Signature() : "")}";
}

/// <summary>A list of presets as it is saved: the settings section, and the ready-made ones shipped with the app.</summary>
public sealed class ScreenEffectPresetList
{
    public List<ScreenEffectPreset> Presets { get; set; } = [];
}

/// <summary>
/// The screen effect presets: the ready-made ones shipped with the app (read only) and the player's own, shared by every
/// character and every page that has a screen effect. The player's are read from the settings each time, so every open
/// panel sees the latest.
/// </summary>
public sealed class ScreenEffectPresets
{
    public const string SectionKey = "screen-effect-presets";

    /// <summary>The most of their own a player can keep.</summary>
    public const int MaxOwn = 30;

    private readonly ISettingsSection _section;

    public ScreenEffectPresets(ISettingsSection section, IReadOnlyList<ScreenEffectPreset>? readyMade = null)
    {
        _section = section ?? throw new ArgumentNullException(nameof(section));
        ReadyMade = readyMade ?? LoadReadyMade();
    }

    public IReadOnlyList<ScreenEffectPreset> ReadyMade { get; }

    /// <summary>The player's own, in the order they were first saved.</summary>
    public IReadOnlyList<ScreenEffectPreset> Own => Read().Presets;

    /// <summary>
    /// The ready-made presets, from <c>ready-made-screen-effects.json</c>: the same shape as the settings section, so a
    /// preset saved in the app is shipped by copying its entry there.
    /// </summary>
    public static IReadOnlyList<ScreenEffectPreset> LoadReadyMade()
    {
        using var stream = typeof(ScreenEffectPresets).Assembly.GetManifestResourceStream("MapleOverlay.Core.Alerts.ready-made-screen-effects.json")
            ?? throw new InvalidOperationException("The ready-made screen effects are missing from the build.");
        return JsonSerializer.Deserialize<ScreenEffectPresetList>(stream, SettingsJson.Options)?.Presets ?? [];
    }

    /// <summary>
    /// Saves the screen effect of <paramref name="choice"/> under <paramref name="name"/>, over the player's own preset of
    /// that name if there is one. False for an empty name, a ready-made preset's name, or a full list.
    /// </summary>
    public bool Save(string name, IScreenGlowChoice choice)
    {
        var clean = Clean(name);
        var list = Read();
        var at = IndexOf(list.Presets, clean);
        if (clean.Length == 0 || IndexOf(ReadyMade, clean) >= 0 || (at < 0 && list.Presets.Count >= MaxOwn))
        {
            return false;
        }
        var preset = ScreenEffectPreset.Capture(clean, choice);
        if (at < 0)
        {
            list.Presets.Add(preset);
        }
        else
        {
            list.Presets[at] = preset;
        }
        _section.Set(list);
        return true;
    }

    /// <summary>False if there is no such preset of the player's, or the new name is empty or taken.</summary>
    public bool Rename(string name, string newName)
    {
        var clean = Clean(newName);
        var list = Read();
        var at = IndexOf(list.Presets, name);
        var taken = IndexOf(list.Presets, clean);
        if (at < 0 || clean.Length == 0 || (taken >= 0 && taken != at) || IndexOf(ReadyMade, clean) >= 0)
        {
            return false;
        }
        list.Presets[at].Name = clean;
        _section.Set(list);
        return true;
    }

    public bool Delete(string name)
    {
        var list = Read();
        var at = IndexOf(list.Presets, name);
        if (at < 0)
        {
            return false;
        }
        list.Presets.RemoveAt(at);
        _section.Set(list);
        return true;
    }

    private ScreenEffectPresetList Read()
    {
        var list = _section.Get<ScreenEffectPresetList>();
        list.Presets ??= [];
        list.Presets.RemoveAll(p => p is null || string.IsNullOrWhiteSpace(p.Name));
        foreach (var preset in list.Presets)
        {
            // A hand-edited file can say null.
            preset.First ??= new();
            preset.Second ??= new();
        }
        return list;
    }

    private static string Clean(string? name)
    {
        var clean = (name ?? "").Trim();
        return clean.Length > ScreenEffectPreset.MaxNameLength ? clean[..ScreenEffectPreset.MaxNameLength].TrimEnd() : clean;
    }

    private static int IndexOf(IReadOnlyList<ScreenEffectPreset> presets, string name)
    {
        for (var i = 0; i < presets.Count; i++)
        {
            if (string.Equals(presets[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }
}
