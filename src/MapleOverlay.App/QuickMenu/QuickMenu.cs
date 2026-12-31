using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Tray;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;

namespace MapleOverlay.App.QuickMenu;

/// <summary>One button of the quick menu.</summary>
/// <param name="Shortcut">The number key that picks it (the first nine characters); null for none.</param>
/// <param name="ReturnsToGame">True when the game should get focus back; false when a window of ours opens.</param>
internal sealed record QuickMenuEntry(
    string Group, string Text, char? Shortcut, Action Run, bool IsChecked = false, bool ReturnsToGame = true)
{
    /// <summary>Drawn with an on/off switch rather than a tick.</summary>
    public bool IsSwitch { get; init; }

    /// <summary>Something needs the player: drawn in amber.</summary>
    public bool IsWarning { get; init; }

    /// <summary>Picking it leaves the menu open (and redraws it).</summary>
    public bool KeepsOpen { get; init; }

    /// <summary>A character's presets, one group per feature with two or more, shown to the left of its row.</summary>
    public IReadOnlyList<PresetGroup> Presets { get; init; } = [];

    /// <summary>Drawn as a bordered button, two to a line.</summary>
    public bool IsButton { get; init; }

    /// <summary>What the S key opens on this row (a feature's settings page); null for rows without one.</summary>
    public Action? OpenSettings { get; init; }
}

/// <summary>One feature's keybind presets for one character, shown beside the character in the quick menu.</summary>
/// <param name="Title">The heading above them, e.g. "Skill Presets".</param>
/// <param name="Names">The presets' names, in the settings page's order.</param>
/// <param name="Active">The index of the preset the character uses.</param>
/// <param name="Select">Switches to the character (if needed) and then to the preset at an index.</param>
internal sealed record PresetGroup(string Title, IReadOnlyList<string> Names, int Active, Action<int> Select)
{
    public const string SkillTitle = "Skill Presets";
    public const string SummonTitle = "Summon Presets";

    /// <summary>
    /// The skill notifier presets of <paramref name="characterId"/>, or null when it has fewer than two. A pick selects
    /// the character first, which reloads the live settings with its presets, and then calls
    /// <see cref="SkillNotifierSettings.SelectPreset"/>, the same call as the settings page's preset box: the module
    /// reacts as it does there (glows stop, the quickslot watches are rebuilt) and the character's settings are saved.
    /// </summary>
    public static PresetGroup? Skills(
        string characterId, string activeId, SkillNotifierSettings live,
        Func<SkillNotifierCharacterSettings> saved, Action<string> selectCharacter)
    {
        if (characterId == activeId)
        {
            return Make(SkillTitle, live.Presets.Select(p => p.Name).ToList(), live.ActivePreset, select);
        }
        // Cleaned and clamped the way the module will load them.
        var own = saved();
        var loaded = new SkillNotifierSettings { Presets = own.Presets, ActivePreset = own.ActivePreset };
        return Make(SkillTitle, loaded.Presets.Select(p => p.Name).ToList(), loaded.ActivePreset, select);

        void select(int i)
        {
            selectCharacter(characterId);
            live.SelectPreset(i);
        }
    }

    /// <summary>The summon notifier presets of <paramref name="characterId"/>, the same way as <see cref="Skills"/>.</summary>
    public static PresetGroup? Summons(
        string characterId, string activeId, SummonSettings live,
        Func<SummonCharacterSettings> saved, Action<string> selectCharacter)
    {
        if (characterId == activeId)
        {
            return Make(SummonTitle, live.Presets.Select(p => p.Name).ToList(), live.ActivePreset, select);
        }
        var own = saved();
        var loaded = new SummonSettings { Presets = own.Presets, ActivePreset = own.ActivePreset };
        return Make(SummonTitle, loaded.Presets.Select(p => p.Name).ToList(), loaded.ActivePreset, select);

        void select(int i)
        {
            selectCharacter(characterId);
            live.SelectPreset(i);
        }
    }

    // Fewer than two: nothing to switch to, so the feature is left out of the flyout.
    private static PresetGroup? Make(string title, List<string> names, int active, Action<int> select) =>
        names.Count < 2 ? null : new(title, names, active, select);
}

/// <summary>The quick menu's top line: who is active, with which presets (only features with two or more), and whether the game is watched.</summary>
internal sealed record QuickMenuHeader(string Name, string Presets, string State);

/// <summary>The quick menu's contents, built fresh each time it opens. Kept free of WPF so it can be unit-tested.</summary>
internal static class QuickMenuContents
{
    public const string Characters = "Character";

    /// <summary>Detection's switch, in the header: it controls all the features.</summary>
    public const string Watching = "Detection";
    public const string Features = "Features";
    public const string Open = "Open";
    public const string DetectText = "Detect character";
    public const string RecordText = "Log damage";
    public const string StopRecordText = "Stop logging damage";
    public const string LastGraphText = "Open last graph";
    public const string DetectionText = "Detection";
    public const string CalibrateText = "Calibrate";
    public const string CalibrateNeededText = "Calibrate (needed)";

    /// <summary>The key that detects the character from the game (1-9 pick a character, S opens settings).</summary>
    public const char DetectShortcut = 'D';

    /// <summary>The key that opens the graph of the last saved fight.</summary>
    public const char LastGraphShortcut = 'G';

    /// <summary>The key that starts a recording by hand, or stops the one going on.</summary>
    public const char RecordShortcut = 'R';

    /// <param name="calibrate">Null unless calibration is needed (then the Calibrate button says so, in the warning colour).</param>
    /// <param name="saveScreenshot">Null unless the debug view is on.</param>
    /// <param name="presetsFor">A character's presets by id: one group per feature that has two or more.</param>
    /// <param name="order">The player's order of the features; null lists them as registered.</param>
    /// <param name="record">Whether anything is being recorded, and what starts or stops it; null while the Damage Graph is off.</param>
    /// <param name="openLastGraph">Null while the Damage Graph is off or has no saved fight.</param>
    public static IReadOnlyList<QuickMenuEntry> Build(
        CharacterMenu characters, OverlayController overlay, PipelineMenu pipeline,
        Action editLayout, Action openCalibration, Action openApp,
        Action? calibrate = null, Action? saveScreenshot = null, bool closeAfterCharacter = true,
        Action<string>? openSettings = null, Func<string, IReadOnlyList<PresetGroup>>? presetsFor = null,
        ModuleOrder? order = null, (bool IsOn, Action Toggle)? record = null, Action? openLastGraph = null)
    {
        var entries = new List<QuickMenuEntry>();
        entries.AddRange(characters.Characters.Select((c, i) => new QuickMenuEntry(
            Characters, c.Name, i < 9 ? (char)('1' + i) : null, () => characters.Select(c.Id), c.Id == characters.ActiveId)
        {
            KeepsOpen = !closeAfterCharacter,
            Presets = presetsFor?.Invoke(c.Id) ?? [],
        }));

        entries.Add(new QuickMenuEntry(Watching, DetectionText, null, pipeline.ToggleDetection, pipeline.DetectionOn)
        {
            IsSwitch = true,
            KeepsOpen = true,
            OpenSettings = openSettings is null ? null : () => openSettings(DetectionText),
        });
        foreach (var module in order?.Sort(overlay.Modules, m => m.Id) ?? overlay.Modules)
        {
            var enabled = overlay.IsEnabled(module.Id);
            entries.Add(new QuickMenuEntry(
                Features, module.DisplayName, null,
                () => overlay.SetModuleEnabled(module.Id, !enabled), enabled)
            {
                IsSwitch = true,
                KeepsOpen = true,
                OpenSettings = openSettings is null ? null : () => openSettings(module.DisplayName),
            });
        }

        entries.Add(new QuickMenuEntry(Open, "Edit layout", null, editLayout) { IsButton = true });
        entries.Add(new QuickMenuEntry(Open, "Open MapleOverlay", null, openApp, ReturnsToGame: false) { IsButton = true });
        if (record is var (isOn, toggle))
        {
            entries.Add(new QuickMenuEntry(Open, isOn ? StopRecordText : RecordText, RecordShortcut, toggle) { IsButton = true });
        }
        if (openLastGraph is not null)
        {
            entries.Add(new QuickMenuEntry(Open, LastGraphText, LastGraphShortcut, openLastGraph, ReturnsToGame: false) { IsButton = true });
        }
        if (characters.Detect is { } detect)
        {
            entries.Add(new QuickMenuEntry(Open, DetectText, DetectShortcut, detect) { IsButton = true, KeepsOpen = !closeAfterCharacter });
        }
        entries.Add(new QuickMenuEntry(
            Open, calibrate is null ? CalibrateText : CalibrateNeededText, null, calibrate ?? openCalibration, ReturnsToGame: false)
        {
            IsButton = true,
            IsWarning = calibrate is not null,
        });
        if (saveScreenshot is not null)
        {
            entries.Add(new QuickMenuEntry(Open, "Save debug screenshot", null, saveScreenshot) { IsButton = true });
        }
        return entries;
    }

    public static QuickMenuHeader Header(
        CharacterMenu characters, PipelineMenu pipeline, Func<string, IReadOnlyList<PresetGroup>>? presetsFor = null)
    {
        var name = characters.Characters.FirstOrDefault(c => c.Id == characters.ActiveId).Name;
        var presets = new List<string>();
        foreach (var group in presetsFor?.Invoke(characters.ActiveId) ?? [])
        {
            if (group.Active >= 0 && group.Active < group.Names.Count)
            {
                var kind = group.Title == PresetGroup.SkillTitle ? "Skills" : group.Title == PresetGroup.SummonTitle ? "Summons" : group.Title;
                presets.Add($"{kind}: {group.Names[group.Active]}");
            }
        }
        return new(
            string.IsNullOrEmpty(name) ? "No character" : name, string.Join("  ·  ", presets),
            pipeline.DetectionOn ? "Watching" : "Not watching");
    }

    /// <summary>The line under the features: what the first feature that is on and has something to say is doing. Null for no line.</summary>
    public static FeatureStatus? FeatureStatus(OverlayController overlay, PipelineMenu pipeline) =>
        overlay.Modules.Where(m => overlay.IsEnabled(m.Id)).OfType<IFeatureStatusSource>().FirstOrDefault()?.GetStatus(pipeline.DetectionOn);
}

/// <summary>
/// Where the arrow keys go on the menu's right side: the Detection switch, the features and the buttons, the last two in
/// lines of two. Kept free of WPF so it can be unit-tested.
/// </summary>
internal static class QuickMenuLines
{
    public const int PerLine = 2;

    /// <summary>The lines, as indexes into <paramref name="groups"/> (each entry's group, in order). A group starts on a new line.</summary>
    public static IReadOnlyList<int[]> Of(IReadOnlyList<string> groups) =>
        Enumerable.Range(0, groups.Count).GroupBy(i => groups[i]).SelectMany(g => g.Chunk(PerLine)).ToList();

    /// <summary>Up or down a line, wrapping round the ends. A line without the column gives its last one.</summary>
    public static int Vertical(IReadOnlyList<int[]> lines, int from, int step, int column)
    {
        var at = LineOf(lines, from);
        var line = lines[QuickMenuWindow.Move(at, step, lines.Count)];
        return line[Math.Min(column, line.Length - 1)];
    }

    /// <summary>Along the line; null past its end (on the left, that is where the characters are).</summary>
    public static int? Horizontal(IReadOnlyList<int[]> lines, int from, int step)
    {
        var line = lines[LineOf(lines, from)];
        var to = Array.IndexOf(line, from) + step;
        return to >= 0 && to < line.Length ? line[to] : null;
    }

    /// <summary>The column of an entry; null on a line of one, which says nothing about where the player was.</summary>
    public static int? ColumnOf(IReadOnlyList<int[]> lines, int index) =>
        lines[LineOf(lines, index)] is { Length: > 1 } line ? Array.IndexOf(line, index) : null;

    private static int LineOf(IReadOnlyList<int[]> lines, int index)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Contains(index))
            {
                return i;
            }
        }
        return 0;
    }
}
