using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.App.Characters;

/// <summary>Asks for a character's name. Topmost, so it is in front of the game.</summary>
internal sealed class NameDialog : Window
{
    private readonly TextBox _name;

    private NameDialog(string title, string initial)
    {
        Title = title;
        Width = 340;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        _name = new TextBox { Text = initial, MaxLength = CharacterStore.MaxNameLength };
        var ok = new Button { Content = "OK", MinWidth = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Cancel", MinWidth = 80, IsCancel = true };
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                new TextBlock { Text = "Name (stays on this PC)", Margin = new Thickness(0, 0, 0, 4) },
                _name,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 12, 0, 0),
                    Children = { ok, cancel },
                },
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
    public static string? Ask(string title, string initial)
    {
        var dialog = new NameDialog(title, initial);
        return dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog._name.Text) ? dialog._name.Text : null;
    }
}
