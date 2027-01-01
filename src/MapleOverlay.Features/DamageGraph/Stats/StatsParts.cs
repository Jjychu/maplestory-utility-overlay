using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>A skill or buff to choose. The id is null for "Not chosen".</summary>
internal sealed record StatsPick(string? Id, string Name, ImageSource? Picture)
{
    // What a screen reader says.
    public override string ToString() => Name;
}

/// <summary>The small pieces the stats panel is made of.</summary>
internal static class StatsParts
{
    public const string
        Sliders = "M2.5,4.5 H9 M12,4.5 H13.5 M9,4.5 A1.5,1.5 0 1 0 12,4.5 A1.5,1.5 0 1 0 9,4.5 M2.5,11.5 H4 M7,11.5 H13.5 M4,11.5 A1.5,1.5 0 1 0 7,11.5 A1.5,1.5 0 1 0 4,11.5",
        PopOut = "M9.5,2.5 H13.5 V6.5 M13.5,2.5 L7.5,8.5 M12,9.5 V13.5 H2.5 V4 H6.5", PutBack = "M2.5,3 H13.5 V13 H2.5 Z M9.5,3 V13", Cross = "M4,4 L12,12 M12,4 L4,12",
        Ignore = "M2.5,8 A5.5,5.5 0 1 0 13.5,8 A5.5,5.5 0 1 0 2.5,8 M4.2,4.2 L11.8,11.8";

    private const double PictureSize = 20;

    private static DataTemplate PickTemplate() => (DataTemplate)XamlReader.Parse("""
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <StackPanel Orientation="Horizontal">
                <Image x:Name="Picture" Source="{Binding Picture}" Width="18" Height="18" Margin="0,0,6,0" />
                <TextBlock Text="{Binding Name}" VerticalAlignment="Center" />
            </StackPanel>
            <DataTemplate.Triggers>
                <DataTrigger Binding="{Binding Picture}" Value="{x:Null}">
                    <Setter TargetName="Picture" Property="Visibility" Value="Collapsed" />
                </DataTrigger>
            </DataTemplate.Triggers>
        </DataTemplate>
        """);

    public static TextBlock Text(string text, string brush = "Theme.Text", double size = 12)
    {
        var block = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    /// <summary>A muted line that goes on in the next one.</summary>
    public static TextBlock Note(string text)
    {
        var note = Text(text, "Theme.Muted");
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(0, 6, 0, 0);
        return note;
    }

    /// <summary>A number in a table, at the right of its column.</summary>
    public static TextBlock Cell(string text, string? tip = null, string brush = "Theme.Text")
    {
        var cell = Text(text, brush);
        (cell.HorizontalAlignment, cell.ToolTip) = (HorizontalAlignment.Right, tip);
        return cell;
    }

    public static TextBlock[] Heads(params string[] heads) =>
        [.. heads.Select((h, i) => i == 0 ? Text(h, "Theme.Muted") : Cell(h, brush: "Theme.Muted"))];

    /// <summary>A number with what it is above it, and perhaps something about it below.</summary>
    public static StackPanel Fact(string caption, string value, string? below = null, double size = 16, string? tip = null) =>
        Fact(caption, Strong(value, size), below, tip);

    public static StackPanel Fact(string caption, FrameworkElement value, string? below = null, string? tip = null)
    {
        var fact = new StackPanel { Margin = new Thickness(0, 0, 28, 6), Background = Brushes.Transparent, ToolTip = tip, Children = { Text(caption, "Theme.Muted"), value } };
        if (below is not null)
        {
            var about = Text(below, "Theme.Muted");
            about.TextWrapping = TextWrapping.Wrap;
            fact.Children.Add(about);
        }
        return fact;
    }

    public static TextBlock Strong(string text, double size)
    {
        var strong = Text(text, size: size);
        (strong.FontWeight, strong.HorizontalAlignment) = (FontWeights.SemiBold, HorizontalAlignment.Left);
        return strong;
    }

    public static WrapPanel Facts(params UIElement[] facts)
    {
        var panel = new WrapPanel();
        foreach (var fact in facts)
        {
            panel.Children.Add(fact);
        }
        return panel;
    }

    /// <summary>A skill's or buff's picture and name.</summary>
    public static DockPanel Named(string name, ImageSource? picture)
    {
        var text = Text(name);
        (text.TextTrimming, text.ToolTip) = (TextTrimming.CharacterEllipsis, name);
        // The names line up also beside one without a picture.
        var image = new Border { Width = PictureSize, Height = PictureSize, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 8, 0) };
        if (picture is not null)
        {
            image.Background = new ImageBrush(picture);
        }
        DockPanel.SetDock(image, Dock.Left);
        return new DockPanel { Children = { image, text } };
    }

    /// <summary>A small square in a colour; a neutral one without.</summary>
    public static Border Swatch(Brush? brush)
    {
        var swatch = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        if (brush is null)
        {
            swatch.SetResourceReference(Border.BackgroundProperty, "Theme.Control");
        }
        else
        {
            swatch.Background = brush;
        }
        return swatch;
    }

    /// <summary>A small button with a picture of lines instead of words.</summary>
    /// <param name="icon">Drawn in a square of 16.</param>
    public static Button IconButton(string icon, string name, string? tip)
    {
        var button = new Button { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(6, 0, 0, 0), ToolTip = tip ?? (name.Length > 0 ? name : null) };
        AutomationProperties.SetName(button, name);
        SetIcon(button, icon);
        return button;
    }

    public static void SetIcon(Button button, string icon)
    {
        var path = new Path { Data = Geometry.Parse(icon), Width = 16, Height = 16, Stretch = Stretch.None, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        path.SetBinding(Shape.StrokeProperty, new Binding(nameof(Button.Foreground)) { Source = button });
        button.Content = path;
    }

    public static CheckBox Switch(string label)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        AutomationProperties.SetName(box, label);
        return box;
    }

    /// <summary>A switch with its words after it, which switch it too.</summary>
    public static DockPanel Switched(CheckBox box, TextBlock says)
    {
        box.Margin = new Thickness(-8, 0, 8, 0); // its picture leaves room for words before it
        var line = new DockPanel { Background = Brushes.Transparent, Children = { box, says } };
        says.MouseLeftButtonUp += (_, _) =>
        {
            if (box.IsEnabled)
            {
                box.IsChecked = box.IsChecked != true;
                box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }
        };
        return line;
    }

    /// <summary>Shows a button that switches something as on or off.</summary>
    public static void Press(Button button, bool on)
    {
        foreach (var (property, brush) in new[] { (Control.BackgroundProperty, "Theme.AccentSoft"), (Control.BorderBrushProperty, "Theme.AccentLine"), (Control.ForegroundProperty, "Theme.AccentBright") })
        {
            if (on)
            {
                button.SetResourceReference(property, brush);
            }
            else
            {
                button.ClearValue(property);
            }
        }
        AutomationProperties.SetItemStatus(button, on ? "On" : "");
    }

    public static ComboBox Choice(string label)
    {
        var box = new ComboBox { ItemTemplate = PickTemplate(), MinWidth = 150, MaxWidth = 240, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, label);
        return box;
    }
}
