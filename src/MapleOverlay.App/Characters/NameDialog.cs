using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Characters;

/// <summary>Asks for a name. Topmost, so it is in front of the game.</summary>
internal sealed class NameDialog : Window
{
    private readonly TextBox _name;

    private NameDialog(string title, string initial, int maxLength)
    {
        Title = title;
        Width = 340;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        DarkTheme.Apply(this);

        _name = new TextBox { Text = initial, MaxLength = maxLength };
        var save = AppDialog.Button("Save", "Primary");
        save.IsDefault = true;
        save.Click += (_, _) => DialogResult = true;
        var cancel = AppDialog.Button("Cancel", null);
        cancel.IsCancel = true;
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock { Text = "Name (stays on this PC)", Margin = new Thickness(0, 0, 0, 4) },
                _name,
                AppDialog.Buttons(cancel, save),
            },
        };
        ContentRendered += (_, _) =>
        {
            Activate();
            _name.Focus();
            _name.SelectAll();
        };
    }

    /// <summary>The typed name, or null if cancelled or left empty.</summary>
    public static string? Ask(string title, string initial, int maxLength = CharacterStore.MaxNameLength)
    {
        var dialog = new NameDialog(title, initial, maxLength);
        return dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog._name.Text) ? dialog._name.Text : null;
    }
}
