using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Characters;

/// <summary>What the player typed and chose for a new character.</summary>
/// <param name="CopyFromId">The character whose watched skills to copy, or null to start empty.</param>
internal sealed record NewCharacter(string Name, string? CopyFromId);

/// <summary>Asks for a new character's name and what it starts with. Topmost, so it is in front of the game.</summary>
internal sealed class NewCharacterDialog : Window
{
    private readonly TextBox _name;
    private readonly RadioButton _copy;
    private readonly ComboBox _source;

    internal NewCharacterDialog(IReadOnlyList<(string Id, string Name)> characters, string activeId)
    {
        Title = "New character";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        DarkTheme.Apply(this);

        _name = new TextBox { MaxLength = CharacterStore.MaxNameLength };
        var empty = new RadioButton { Content = "Start empty", IsChecked = true, Margin = new Thickness(0, 12, 0, 6), GroupName = "start" };
        _copy = new RadioButton { Content = "Copy skills from", GroupName = "start", VerticalAlignment = VerticalAlignment.Center };
        _source = new ComboBox { Width = 190, Margin = new Thickness(10, 0, 0, 0) };
        foreach (var (id, name) in characters)
        {
            _source.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = id == activeId });
        }
        _source.SelectionChanged += (_, _) => _copy.IsChecked = true;

        var create = AppDialog.Button("Create", "Primary");
        create.IsDefault = true;
        create.Click += (_, _) => DialogResult = true;
        var cancel = AppDialog.Button("Cancel", null);
        cancel.IsCancel = true;

        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock { Text = "Name (stays on this PC)", Margin = new Thickness(0, 0, 0, 4) },
                _name,
                empty,
                new StackPanel { Orientation = Orientation.Horizontal, Children = { _copy, _source } },
                AppDialog.Buttons(cancel, create),
            },
        };
        ContentRendered += (_, _) =>
        {
            Activate();
            _name.Focus();
        };
    }

    /// <summary>The choice so far; null while the name is empty.</summary>
    internal NewCharacter? Choice => string.IsNullOrWhiteSpace(_name.Text)
        ? null
        : new NewCharacter(_name.Text, _copy.IsChecked == true ? (_source.SelectedItem as ComboBoxItem)?.Tag as string : null);

    /// <summary>Asks (blocking); null if cancelled or left without a name.</summary>
    public static NewCharacter? Ask(IReadOnlyList<(string Id, string Name)> characters, string activeId)
    {
        var dialog = new NewCharacterDialog(characters, activeId);
        return dialog.ShowDialog() == true ? dialog.Choice : null;
    }
}
