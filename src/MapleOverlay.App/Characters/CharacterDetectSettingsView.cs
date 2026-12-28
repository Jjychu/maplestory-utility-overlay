using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;
using MapleOverlay.Vision.CharacterName;

namespace MapleOverlay.App.Characters;

/// <summary>The "Character Detection" card on the General page: the keybind (off until set) and what is shown afterwards.</summary>
internal sealed class CharacterDetectSettingsView : StackPanel
{
    private readonly ISettingsSection _section;

    private readonly Func<IReadOnlyList<(string Id, string Name)>> _characters;
    private readonly WrapPanel _names = new();

    /// <param name="characters">The app's characters now (the list changes while the page is open).</param>
    /// <param name="automaticChanged">Called when "Detect automatically" is switched; required, as the switch does nothing without it.</param>
    public CharacterDetectSettingsView(ISettingsSection section, Func<IReadOnlyList<(string Id, string Name)>>? characters,
        Action automaticChanged)
    {
        _section = section ?? throw new ArgumentNullException(nameof(section));
        ArgumentNullException.ThrowIfNull(automaticChanged);
        _characters = characters ?? (() => []);
        Children.Add(SettingsUi.Note(
            "Reads the character's name from the game and switches to that character. It also runs from the quick menu (D) and the ◎ button above the pages."));
        Children.Add(new TextBlock { Text = "Keybind (click the box, then press a key)", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        KeyBox = new TextBox
        {
            IsReadOnly = true,
            Width = 180,
            Margin = new Thickness(0, 2, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Text = Settings().ToKeys().Describe(),
        };
        KeyBox.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key switch
            {
                Key.System => e.SystemKey,
                Key.ImeProcessed => e.ImeProcessedKey,
                _ => e.Key,
            };
            if (key == Key.Tab)
            {
                return;
            }
            e.Handled = true;
            Choose(key, Keyboard.Modifiers);
        };
        Children.Add(KeyBox);
        Children.Add(SettingsUi.Buttons(SettingsUi.Button("Clear", () => Save(0, ModifierKeys.None), "Turns the keybind off")));
        Children.Add(SettingsUi.Note("Works while the game is in front. Most keys without Ctrl need admin rights in game (see Quick menu)."));

        Children.Add(new TextBlock { Text = "After a Detection", Margin = new Thickness(0, 10, 0, 2) });
        Feedback = new ComboBox
        {
            ItemsSource = new[] { "Show a short banner", "Show nothing" },
            SelectedIndex = Settings().Feedback == DetectFeedback.Banner ? 0 : 1,
            MaxWidth = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        Feedback.SelectionChanged += (_, _) => Change(s => s.Feedback = Feedback.SelectedIndex == 0 ? DetectFeedback.Banner : DetectFeedback.Nothing);
        Children.Add(Feedback);
        Children.Add(SettingsUi.Note("The banner has its own spot: move it with Edit layout."));

        AutomaticMessage = SettingsUi.Switch(
            "Show a banner after an automatic switch", Settings().AutomaticMessage,
            on => Change(s => s.AutomaticMessage = on));
        AutomaticMessage.IsEnabled = Settings().Automatic;
        Automatic = SettingsUi.Switch("Detect automatically", Settings().Automatic, on =>
        {
            Change(s => s.Automatic = on);
            AutomaticMessage.IsEnabled = on;
            automaticChanged();
        });
        Automatic.Margin = new Thickness(0, 10, 0, 0);
        Children.Add(Automatic);
        Children.Add(SettingsUi.Note(
            "Switches by itself when the character's name in game changes, while detection is on. "
            + "A character you pick by hand stays until then, and a name it doesn't know does nothing."));
        AutomaticMessage.Margin = new Thickness(0, 6, 0, 0);
        Children.Add(AutomaticMessage);

        var inside = new StackPanel();
        inside.Children.Add(SettingsUi.Note(
            "A name the game shows that isn't a character's own name. Add one by hand, or see what the chooser remembered. "
            + "Click a tag's name to change its character; Ignore means detection does nothing for it."));
        inside.Children.Add(_names);
        inside.Children.Add(AddRow());
        NamesCard = new Expander { Content = inside, Margin = new Thickness(0, 10, 0, 0) };
        NamesCard.SetResourceReference(Control.ForegroundProperty, "Theme.Text");
        Children.Add(NamesCard);
        IsVisibleChanged += (_, _) => RefreshNames();
        RefreshNames();
    }

    internal Expander NamesCard { get; }

    /// <summary>The wrapping tags, one per remembered name.</summary>
    internal WrapPanel Tags => _names;

    /// <summary>Redraws the remembered names (the characters may have changed).</summary>
    internal void RefreshNames()
    {
        _names.Children.Clear();
        var characters = _characters();
        var stored = Settings();
        if (stored.ForgetDeleted(characters.Select(c => c.Id)))
        {
            _section.Set(stored);
        }
        var answers = Settings().Answers.OrderBy(a => a.Key, StringComparer.Ordinal).ToList();
        NamesCard.Header = $"Detected Names ({answers.Count})";
        foreach (var (name, answer) in answers)
        {
            var key = name;
            var shown = answer == CharacterDetectSettings.Ignored
                ? "Ignore"
                : characters.FirstOrDefault(c => c.Id == answer).Name ?? "Ignore";
            var text = new Button
            {
                Content = $"{name} \u2192 {shown}",
                ToolTip = "Change which character this name points to",
                Padding = new Thickness(10, 2, 4, 3),
                VerticalAlignment = VerticalAlignment.Center,
            };
            text.SetResourceReference(StyleProperty, "Plain");
            text.Click += (_, _) => ChooseCharacter(text, key, answer, characters);
            var label = new Border { Child = text, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4) };
            label.SetResourceReference(Border.BackgroundProperty, "Theme.Hover");
            label.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
            var remove = new Button { Content = "\u00d7", ToolTip = "Forget this name: the chooser asks again the next time it is read" };
            remove.SetResourceReference(StyleProperty, "Plain");
            remove.Click += (_, _) =>
            {
                Change(s => s.Answers.Remove(key));
                RefreshNames();
            };
            _names.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 4), Children = { label, remove },
            });
        }
        if (answers.Count == 0)
        {
            _names.Children.Add(SettingsUi.Note("No names yet."));
        }
    }

    // A small menu under the tag: Ignore, then the characters.
    private void ChooseCharacter(Button anchor, string name, string current, IReadOnlyList<(string Id, string Name)> characters)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void AddItem(string header, string id)
        {
            var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = id == current };
            item.Click += (_, _) =>
            {
                Remember(name, id);
                RefreshNames();
            };
            menu.Items.Add(item);
        }
        AddItem("Ignore", CharacterDetectSettings.Ignored);
        foreach (var (id, characterName) in characters)
        {
            AddItem(characterName, id);
        }
        menu.IsOpen = true;
    }

    private UIElement AddRow()
    {
        var name = new TextBox { Width = 110, MaxLength = CharacterStore.MaxNameLength, ToolTip = "The name as the game shows it" };
        var choice = CharacterChoice(_characters(), null);
        var add = SettingsUi.Button("Add", () =>
        {
            if (CharacterNameMatcher.Canonical(name.Text).Length > 0 && choice.SelectedItem is ComboBoxItem { Tag: string id })
            {
                Remember(name.Text, id);
                name.Text = "";
                RefreshNames();
            }
        }, "Treat this name as that character");
        // The characters can change while the page is open.
        IsVisibleChanged += (_, _) =>
        {
            var wanted = (choice.SelectedItem as ComboBoxItem)?.Tag as string;
            Fill(choice, _characters(), wanted);
        };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { name, choice, add },
        };
    }

    private static ComboBox CharacterChoice(IReadOnlyList<(string Id, string Name)> characters, string? selected)
    {
        var box = new ComboBox { Width = 130, Margin = new Thickness(6, 0, 6, 0) };
        Fill(box, characters, selected);
        return box;
    }

    // "Ignore" first, then the characters.
    private static void Fill(ComboBox box, IReadOnlyList<(string Id, string Name)> characters, string? selected)
    {
        box.Items.Clear();
        box.Items.Add(new ComboBoxItem { Content = "Ignore", Tag = CharacterDetectSettings.Ignored, IsSelected = selected == CharacterDetectSettings.Ignored });
        foreach (var (id, name) in characters)
        {
            box.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = id == selected });
        }
        if (box.SelectedItem is null)
        {
            box.SelectedIndex = selected is null && characters.Count > 0 ? 1 : 0;
        }
    }

    private void Remember(string name, string answer) =>
        Change(s => s.Remember(name, answer));

    internal TextBox KeyBox { get; }

    internal ComboBox Feedback { get; }

    internal CheckBox Automatic { get; }

    internal CheckBox AutomaticMessage { get; }

    internal void Choose(Key key, ModifierKeys modifiers)
    {
        if (key is Key.Escape or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift
            or Key.RightShift or Key.LWin or Key.RWin or Key.F12 or Key.None)
        {
            return;
        }
        Save(KeyInterop.VirtualKeyFromKey(key), modifiers);
    }

    private CharacterDetectSettings Settings() => _section.Get<CharacterDetectSettings>();

    private void Save(int virtualKey, ModifierKeys modifiers) => Change(s =>
    {
        s.VirtualKey = virtualKey;
        s.Modifiers = modifiers;
    });

    private void Change(Action<CharacterDetectSettings> change)
    {
        var value = Settings();
        change(value);
        _section.Set(value);
        KeyBox.Text = value.ToKeys().Describe();
    }
}

internal static class CharacterDetectSettingsKeys
{
    /// <summary>The keybind as the quick menu's hotkey type, which knows how to name and hold it.</summary>
    public static QuickMenuSettings ToKeys(this CharacterDetectSettings settings) =>
        new() { VirtualKey = settings.VirtualKey, Modifiers = settings.Modifiers };
}
