using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>A skill or buff to choose. The id is null for "Not chosen".</summary>
internal sealed record StatsPick(string? Id, string Name, ImageSource? Picture)
{
    // What a screen reader says.
    public override string ToString() => Name;
}

/// <summary>The small pieces the statistics window is made of.</summary>
internal static class StatsParts
{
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

    /// <summary>A number with another one's difference to it, green above and red below.</summary>
    public static TextBlock WithChange(string value, (string Text, int Sign)? change)
    {
        var cell = Cell("");
        cell.Inlines.Add(new Run(value));
        if (change is { } c)
        {
            var run = new Run("  " + c.Text);
            run.SetResourceReference(TextElement.ForegroundProperty, c.Sign switch { > 0 => "Theme.Ok", < 0 => "Theme.DangerText", _ => "Theme.Muted" });
            cell.Inlines.Add(run);
        }
        return cell;
    }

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

    public static Border Swatch(Brush? brush)
    {
        var swatch = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        Fill(swatch, brush);
        return swatch;
    }

    /// <summary>One slim bar divided into parts; a part without a colour of its own has a neutral one.</summary>
    public static Grid Divided(double height, params (double Part, Brush? Brush)[] parts)
    {
        var bar = new Grid { Height = height };
        foreach (var (part, brush) in parts.Where(p => p.Part > 0))
        {
            var piece = new Border { CornerRadius = new CornerRadius(3), Margin = new Thickness(bar.Children.Count == 0 ? 0 : 2, 0, 0, 0) };
            Fill(piece, brush);
            Grid.SetColumn(piece, bar.Children.Count);
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
            bar.Children.Add(piece);
        }
        return bar;
    }

    public static ComboBox Choice(string label)
    {
        var box = new ComboBox { ItemTemplate = PickTemplate(), MinWidth = 150, MaxWidth = 240, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, label);
        return box;
    }

    private static void Fill(Border border, Brush? brush)
    {
        if (brush is null)
        {
            border.SetResourceReference(Border.BackgroundProperty, "Theme.Control");
        }
        else
        {
            border.Background = brush;
        }
    }
}
