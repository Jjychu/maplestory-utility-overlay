using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.App.Theme;

/// <summary>
/// The app's question box: dark, with buttons that name the action. Topmost, so it is in front of the game.
/// Closing it any other way counts as the second button.
/// </summary>
internal sealed class AppDialog : Window
{
    private bool _confirmed;

    internal AppDialog(string title, string message, string confirm, string cancel, bool danger = false)
    {
        Title = title;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        ShowInTaskbar = true;
        DarkTheme.Apply(this);

        Confirm = Button(confirm, danger ? "DangerButton" : "Primary");
        Confirm.IsDefault = !danger; // Enter must not delete anything by accident
        Confirm.Click += (_, _) =>
        {
            _confirmed = true;
            Close();
        };
        Cancel = Button(cancel, null);
        Cancel.IsCancel = true;
        Cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                Buttons(Cancel, Confirm),
            },
        };
        ContentRendered += (_, _) => Activate();
    }

    internal Button Confirm { get; }

    internal Button Cancel { get; }

    /// <summary>Shows the question (blocking). True if the player chose <paramref name="confirm"/>.</summary>
    public static bool Ask(string title, string message, string confirm, string cancel, bool danger = false)
    {
        var dialog = new AppDialog(title, message, confirm, cancel, danger);
        dialog.ShowDialog();
        return dialog._confirmed;
    }

    /// <summary>A dialog button; <paramref name="style"/> is a theme key, or null for the plain one.</summary>
    internal static Button Button(string text, string? style)
    {
        var button = new Button { Content = text, MinWidth = 90, Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0) };
        if (style is not null)
        {
            button.SetResourceReference(StyleProperty, style);
        }
        return button;
    }

    /// <summary>The row of buttons at the bottom right.</summary>
    internal static StackPanel Buttons(params UIElement[] buttons)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0),
        };
        foreach (var button in buttons)
        {
            row.Children.Add(button);
        }
        return row;
    }
}
