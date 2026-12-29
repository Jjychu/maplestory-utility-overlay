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
    /// <summary>A card with a heading.</summary>
    public static Border Card(string title, params UIElement[] content)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        foreach (var child in content)
        {
            panel.Children.Add(child);
        }
        return Box(panel);
    }

    /// <summary>A folding section with a heading and a thin rule (in place of a card).</summary>
    public static Expander Section(string title, UIElement content, bool open = false)
    {
        var section = new Expander { Header = title, Content = content, IsExpanded = open };
        section.SetResourceReference(FrameworkElement.StyleProperty, "CompactSection");
        return section;
    }

    /// <summary>A row with a thin rule under it and no card.</summary>
    public static Border PlainRow(UIElement content)
    {
        var border = new Border { Child = content };
        border.SetResourceReference(FrameworkElement.StyleProperty, "PlainRow");
        return border;
    }

    /// <summary>A card around <paramref name="content"/>.</summary>
    public static Border Box(UIElement content)
    {
        var border = new Border { Child = content };
        border.SetResourceReference(FrameworkElement.StyleProperty, "Card");
        return border;
    }

    /// <summary>A page's heading.</summary>
    /// <summary>What a page title carries in its Tag, so a page switch can find it.</summary>
    public const string TitleTag = "PageTitle";

    public static TextBlock Title(string text)
    {
        var title = new TextBlock { Text = text, Tag = TitleTag };
        title.SetResourceReference(FrameworkElement.StyleProperty, "PageTitle");
        return title;
    }

    /// <summary>Text on the left (wrapping), a control on the right.</summary>
    public static DockPanel Row(UIElement left, UIElement right)
    {
        DockPanel.SetDock(right, Dock.Right);
        if (right is FrameworkElement element)
        {
            element.VerticalAlignment = VerticalAlignment.Center;
            element.Margin = new Thickness(10, 0, 0, 0);
        }
        return new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { right, left } };
    }

    public static CheckBox Switch(string text, bool isChecked, Action<bool> changed)
    {
        var box = new CheckBox
        {
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = isChecked,
            Margin = new Thickness(0, 3, 0, 3),
        };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        return box;
    }

    /// <summary>The label above a control.</summary>
    public static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 2) };

    /// <summary>A short grey explanation.</summary>
    public static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gray, Margin = new Thickness(0, 4, 0, 0) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return note;
    }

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
