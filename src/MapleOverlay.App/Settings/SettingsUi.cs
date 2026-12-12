using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The pieces the App's settings pages are built from, so sections, labels, notes and buttons look the same
/// everywhere. (The modules' pages can't reference the App; their XAML uses the same numbers.)
/// </summary>
internal static class SettingsUi
{
    /// <summary>A titled group of settings.</summary>
    public static GroupBox Section(string title, params UIElement[] content)
    {
        var panel = new StackPanel();
        foreach (var child in content)
        {
            panel.Children.Add(child);
        }
        return new GroupBox { Header = title, Content = panel, Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 10) };
    }

    /// <summary>The label above a control.</summary>
    public static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 2) };

    /// <summary>A short grey explanation.</summary>
    public static TextBlock Note(string text) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gray, Margin = new Thickness(0, 4, 0, 0) };

    /// <summary>A check box whose text wraps instead of being cut off.</summary>
    public static CheckBox CheckBox(string text, bool isChecked) =>
        new() { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = isChecked };

    public static Button Button(string text, Action onClick, string? toolTip = null)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(10, 3, 10, 3),
            Margin = new Thickness(0, 4, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = toolTip,
        };
        button.Click += (_, _) => onClick();
        return button;
    }

    /// <summary>Buttons side by side, wrapping onto more lines in a narrow window.</summary>
    public static WrapPanel Buttons(params Button[] buttons)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var button in buttons)
        {
            panel.Children.Add(button);
        }
        return panel;
    }
}
