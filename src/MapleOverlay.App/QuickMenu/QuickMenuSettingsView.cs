using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.QuickMenu;

/// <summary>The quick menu's hotkey on the "General" settings page: click the box and press the new key.</summary>
internal sealed class QuickMenuSettingsView : StackPanel
{
    private readonly ISettingsSection _section;

    /// <param name="elevation">Null leaves out the administrator options.</param>
    /// <param name="quit">Closes this copy once an elevated one has started.</param>
    public QuickMenuSettingsView(ISettingsSection section, IElevation? elevation = null, Action? quit = null)
    {
        _section = section ?? throw new ArgumentNullException(nameof(section));
        Children.Add(new TextBlock { Text = "Hotkey (click the box, then press the new key)", TextWrapping = TextWrapping.Wrap });
        KeyBox = new TextBox
        {
            IsReadOnly = true,
            Width = 180,
            Margin = new Thickness(0, 2, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Text = section.Get<QuickMenuSettings>().Describe(),
        };
        KeyBox.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key switch
            {
                Key.System => e.SystemKey,
                Key.ImeProcessed => e.ImeProcessedKey, // a non-English input method is active
                _ => e.Key,
            };
            if (key == Key.Tab)
            {
                return; // leave keyboard navigation alone
            }
            e.Handled = true;
            Choose(key, Keyboard.Modifiers);
        };
        Children.Add(KeyBox);
        Children.Add(SettingsUi.Buttons(
            SettingsUi.Button("Turn off", () => Save(0, ModifierKeys.None)),
            SettingsUi.Button("Back to Ctrl + /", () => Save(QuickMenuSettings.DefaultVirtualKey, ModifierKeys.Control))));
        Children.Add(SettingsUi.Note(
            "Opens a menu over the game to switch characters and more. Pick a key that nothing is bound to in game."));
        if (elevation is not null)
        {
            AddAdministratorOptions(elevation, quit);
        }
    }

    internal RadioButton? NeverAdmin { get; private set; }

    internal RadioButton? AskAdmin { get; private set; }

    internal RadioButton? AlwaysAdmin { get; private set; }

    private void AddAdministratorOptions(IElevation elevation, Action? quit)
    {
        var saved = _section.Get<QuickMenuSettings>();
        Children.Add(new TextBlock { Text = "When MapleOverlay starts", Margin = new Thickness(0, 10, 0, 2) });
        NeverAdmin = Choice("Start normally", !saved.AlwaysRunAsAdmin && !saved.AskToRunAsAdmin, ask: false, always: false);
        AskAdmin = Choice("Ask me whether to run as administrator", saved.AskToRunAsAdmin && !saved.AlwaysRunAsAdmin, ask: true, always: false);
        AlwaysAdmin = Choice("Always start as administrator", saved.AlwaysRunAsAdmin, ask: false, always: true);
        Children.Add(SettingsUi.Note(
            "MapleStory blocks most keys from apps without administrator rights, so the hotkey you choose may do nothing "
            + "in game. Run as administrator to use other keys, such as F6. Without it, Ctrl + / still works, and so "
            + "does everything else in the app. Windows asks for permission each time the app starts that way."));
        if (elevation.IsElevated)
        {
            Children.Add(SettingsUi.Note("Running as administrator now."));
            return;
        }
        Children.Add(SettingsUi.Buttons(SettingsUi.Button("Restart as administrator now", () =>
        {
            if (elevation.TryStartElevated())
            {
                quit?.Invoke();
            }
        })));
    }

    private RadioButton Choice(string text, bool selected, bool ask, bool always)
    {
        var button = new RadioButton
        {
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            GroupName = "quick-menu-admin",
            IsChecked = selected,
            Margin = new Thickness(0, 2, 0, 0),
        };
        button.Checked += (_, _) => Change(s =>
        {
            s.AskToRunAsAdmin = ask;
            s.AlwaysRunAsAdmin = always;
        });
        Children.Add(button);
        return button;
    }

    internal TextBox KeyBox { get; }

    /// <summary>Takes a pressed key as the new hotkey; modifiers on their own, Esc and F12 are ignored.</summary>
    internal void Choose(Key key, ModifierKeys modifiers)
    {
        if (key is Key.Escape or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift
            or Key.RightShift or Key.LWin or Key.RWin or Key.F12 or Key.None) // Windows keeps F12 for debuggers
        {
            return;
        }
        Save(KeyInterop.VirtualKeyFromKey(key), modifiers);
    }

    private void Change(Action<QuickMenuSettings> change)
    {
        var value = _section.Get<QuickMenuSettings>();
        change(value);
        _section.Set(value);
        KeyBox.Text = value.Describe();
    }

    private void Save(int virtualKey, ModifierKeys modifiers) => Change(s =>
    {
        s.VirtualKey = virtualKey;
        s.Modifiers = modifiers;
    });
}
