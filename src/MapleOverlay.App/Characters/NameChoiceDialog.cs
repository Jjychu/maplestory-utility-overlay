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
    private readonly TextBox _name;
    private readonly RadioButton _create;
    private NameChoice? _choice;

    internal NameChoiceDialog(string readName, IReadOnlyList<(string Id, string Name)> characters, string activeId)
    {
        Title = "New Character Name Detected";
        Width = 400;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        DarkTheme.Apply(this);

        _existing = new RadioButton { Content = "This Is", IsChecked = true, GroupName = "which", VerticalAlignment = VerticalAlignment.Center };
        _characters = new ComboBox { Width = 200, Margin = new Thickness(10, 0, 0, 0) };
        foreach (var (id, name) in characters)
        {
            _characters.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = id == activeId });
        }
        _characters.SelectionChanged += (_, _) => _existing.IsChecked = true;
        _create = new RadioButton { Content = "Create New Character with This Name", GroupName = "which", Margin = new Thickness(0, 10, 0, 0) };
        _name = new TextBox { MaxLength = CharacterStore.MaxNameLength, Text = readName, Margin = new Thickness(0, 4, 0, 12) };

        var ok = AppDialog.Button("OK", "Primary");
        ok.IsDefault = true;
        ok.Click += (_, _) =>
        {
            _choice = Picked();
            if (_choice is not null)
            {
                DialogResult = true;
            }
        };
        var cancel = AppDialog.Button("Cancel", null);
        cancel.IsCancel = true;
        var never = AppDialog.Button("Don't Ask Again", null);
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
                new TextBlock { Text = "Name read from the game. Fix it if it's wrong.", Margin = new Thickness(0, 10, 0, 0), Opacity = 0.7 },
                _name,
                new StackPanel { Orientation = Orientation.Horizontal, Children = { _existing, _characters } },
                _create,
                new TextBlock { Text = "The name stays on this PC.", Margin = new Thickness(0, 8, 0, 0), Opacity = 0.7 },
                AppDialog.Buttons(never, cancel, ok),
            },
        };
        ContentRendered += (_, _) => Activate();
    }

    internal TextBox NameBox => _name;

    internal RadioButton CreateNew => _create;

    /// <summary>What OK would answer now; null while something is missing.</summary>
    internal NameChoice? Picked()
    {
        if (_create.IsChecked == true)
        {
            return string.IsNullOrWhiteSpace(_name.Text) ? null : new NameChoice.New(_name.Text.Trim());
        }
        return (_characters.SelectedItem as ComboBoxItem)?.Tag is string id ? new NameChoice.Existing(id, _name.Text.Trim()) : null;
    }

    /// <summary>Asks (blocking); null if cancelled.</summary>
    public static NameChoice? Ask(string readName, IReadOnlyList<(string Id, string Name)> characters, string activeId)
    {
        var dialog = new NameChoiceDialog(readName, characters, activeId);
        return dialog.ShowDialog() == true ? dialog._choice : null;
    }
}
