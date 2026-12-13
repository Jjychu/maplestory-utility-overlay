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
        CloseAfterCharacter = SettingsUi.Switch(
            "Close after choosing a character", section.Get<QuickMenuSettings>().CloseAfterCharacter,
            close => Change(s => s.CloseAfterCharacter = close));
        CloseAfterCharacter.Margin = new Thickness(0, 0, 0, 10);
        Children.Add(CloseAfterCharacter);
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
            SettingsUi.Button("Reset", () => Save(QuickMenuSettings.DefaultVirtualKey, ModifierKeys.Control), "Back to Ctrl + /"),
            SettingsUi.Button("Turn off", () => Save(0, ModifierKeys.None))));
        Children.Add(SettingsUi.Note(
            "Opens a menu over the game to switch characters and more. Pick a key that nothing is bound to in game."));
        if (elevation is not null)
        {
            AddAdministratorOptions(elevation, quit);
        }
    }

    internal CheckBox CloseAfterCharacter { get; }

    /// <summary>Start normally, ask, or always as administrator, in this order.</summary>
    internal ComboBox? AtStartup { get; private set; }

    private void AddAdministratorOptions(IElevation elevation, Action? quit)
    {
        var saved = _section.Get<QuickMenuSettings>();
        Children.Add(new TextBlock { Text = "At startup", Margin = new Thickness(0, 10, 0, 2) });
        AtStartup = new ComboBox
        {
            ItemsSource = new[] { "Start normally", "Ask whether to run as administrator", "Always as administrator" },
            SelectedIndex = saved.AlwaysRunAsAdmin ? 2 : saved.AskToRunAsAdmin ? 1 : 0,
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AtStartup.SelectionChanged += (_, _) => Change(s =>
        {
            s.AskToRunAsAdmin = AtStartup.SelectedIndex == 1;
            s.AlwaysRunAsAdmin = AtStartup.SelectedIndex == 2;
        });
        Children.Add(AtStartup);
        Children.Add(SettingsUi.Note(
            "MapleStory blocks most keys from apps without administrator rights, so a hotkey such as F6 may do nothing "
            + "in game without them. Ctrl + / works either way."));
        if (elevation.IsElevated)
        {
            Children.Add(SettingsUi.Note("Running as administrator now."));
            return;
        }
        Children.Add(SettingsUi.Buttons(SettingsUi.Button("Restart as admin now", () =>
        {
            if (elevation.TryStartElevated())
            {
                quit?.Invoke();
            }
        })));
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
