using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// A small card that opens over the graph window beside what was clicked, one at a time. It closes with its button, with
/// Escape and with a click anywhere else.
/// </summary>
internal sealed class FloatingCard : Border
{
    private const double Rim = 8;

    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _content = new() { Margin = new Thickness(0, 6, 0, 0) };
    private Point _at;
    private string? _pressedAway;

    public FloatingCard()
    {
        var close = new Button { Content = "✕", ToolTip = "Close" };
        close.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(close, "Close");
        close.Click += (_, _) => Close();
        var head = new DockPanel { Children = { close, _title } };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(head, Dock.Top);
        Child = new DockPanel { Children = { head, _content } };
        Visibility = Visibility.Collapsed;
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        Padding = new Thickness(14, 8, 10, 12);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "Theme.Panel");
        SetResourceReference(BorderBrushProperty, "Theme.Control");
    }

    /// <summary>What it is about; null while it is closed.</summary>
    public string? About { get; private set; }

    /// <summary>Opens it with its corner at a point of what it lies on, or as near as it fits.</summary>
    /// <param name="about">A second click on what opened it closes it: then nothing opens.</param>
    public void Open(string about, string title, double width, UIElement content, Point at)
    {
        if (_pressedAway == about)
        {
            _pressedAway = null;
            return;
        }
        (About, _title.Text, Width, _content.Child, _at) = (about, title, width, content, at);
        Visibility = Visibility.Visible;
        Place();
    }

    public void Close()
    {
        (About, _content.Child) = (null, null);
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Puts it back inside when the window or its content changed size.</summary>
    public void Place()
    {
        if (About is null || Parent is not FrameworkElement { ActualWidth: > 0 } on)
        {
            return;
        }
        MaxHeight = Math.Max(120, on.ActualHeight - (2 * Rim));
        Margin = default;
        Measure(new Size(Width, MaxHeight));
        Margin = new Thickness(
            Math.Max(Rim, Math.Min(_at.X, on.ActualWidth - DesiredSize.Width - Rim)),
            Math.Max(Rim, Math.Min(_at.Y, on.ActualHeight - DesiredSize.Height - Rim)), 0, 0);
    }

    /// <summary>The mouse was pressed somewhere in the window.</summary>
    public void Pressed(MouseButtonEventArgs e)
    {
        _pressedAway = null;
        // The colour picker and the bar of a number box are windows of their own over this one.
        var elsewhere = e.OriginalSource is Visual pressed && PresentationSource.FromVisual(pressed) != PresentationSource.FromVisual(this);
        if (About is not null && !elsewhere && !new Rect(RenderSize).Contains(e.GetPosition(this)))
        {
            _pressedAway = About;
            Close();
        }
    }
}
