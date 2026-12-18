using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Characters;

/// <summary>
/// Asked the first time a name the app doesn't know is read from the game: which existing character it is, or a new one.
/// Topmost, so it is in front of the game.
/// </summary>
internal sealed class NameChoiceDialog : Window
{
    private readonly RadioButton _existing;
    private readonly ComboBox _characters;
    private readonly TextBox _newName;
    private NameChoice? _choice;

    internal NameChoiceDialog(string readName, IReadOnlyList<(string Id, string Name)> characters, string activeId)
    {
        Title = "New character name detected";
        Width = 400;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        DarkTheme.Apply(this);

        _existing = new RadioButton { Content = "This is", IsChecked = true, GroupName = "which", VerticalAlignment = VerticalAlignment.Center };
        _characters = new ComboBox { Width = 200, Margin = new Thickness(10, 0, 0, 0) };
        foreach (var (id, name) in characters)
        {
            _characters.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = id == activeId });
        }
        _characters.SelectionChanged += (_, _) => _existing.IsChecked = true;
        var create = new RadioButton { Content = "Create new character", GroupName = "which", Margin = new Thickness(0, 10, 0, 4) };
        _newName = new TextBox { MaxLength = CharacterStore.MaxNameLength, Text = readName, Margin = new Thickness(20, 0, 0, 0) };
        _newName.GotKeyboardFocus += (_, _) => create.IsChecked = true;

        var ok = AppDialog.Button("OK", "Primary");
        ok.IsDefault = true;
        ok.Click += (_, _) =>
        {
            _choice = create.IsChecked == true
                ? string.IsNullOrWhiteSpace(_newName.Text) ? null : new NameChoice.New(_newName.Text)
                : (_characters.SelectedItem as ComboBoxItem)?.Tag is string id ? new NameChoice.Existing(id) : null;
            if (_choice is not null)
            {
                DialogResult = true;
            }
        };
        var cancel = AppDialog.Button("Cancel", null);
        cancel.IsCancel = true;
        var never = AppDialog.Button("Don't ask again", null);
        never.ToolTip = "Remember this name and change nothing for it";
        never.Click += (_, _) =>
        {
            _choice = new NameChoice.DontAsk();
            DialogResult = true;
        };

        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock { Text = "New character name detected. Which character is this?", TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = readName, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 12) },
                new StackPanel { Orientation = Orientation.Horizontal, Children = { _existing, _characters } },
                create,
                _newName,
                new TextBlock { Text = "The name stays on this PC.", Margin = new Thickness(0, 8, 0, 0), Opacity = 0.7 },
                AppDialog.Buttons(never, cancel, ok),
            },
        };
        ContentRendered += (_, _) => Activate();
    }

    /// <summary>Asks (blocking); null if cancelled.</summary>
    public static NameChoice? Ask(string readName, IReadOnlyList<(string Id, string Name)> characters, string activeId)
    {
        var dialog = new NameChoiceDialog(readName, characters, activeId);
        return dialog.ShowDialog() == true ? dialog._choice : null;
    }
}
