using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// A small card that opens over the graph window beside what was clicked, one at a time. It closes with its button, with
/// Escape and with a click anywhere else, also one on the button that opened it.
/// </summary>
internal sealed class FloatingCard : Border
{
    private const double Rim = 8;

    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _content = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly Border _beside = new() { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
    private Point _at;
    private (string About, DependencyObject? On)? _pressedAway; // what the last press closed, and what was pressed

    public FloatingCard()
    {
        var close = new Button { Content = "✕", ToolTip = "Close" };
        close.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(close, "Close");
        close.Click += (_, _) => Close();
        var head = new DockPanel { Children = { close, _title, _beside } };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(_title, Dock.Left);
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
    /// <param name="button">The button that was clicked, if it was one: its second click closes the card. Not for a menu's item, which always opens it.</param>
    /// <param name="beside">Something on the title's line, after it.</param>
    public void Open(string about, string title, double width, UIElement content, Point at, FrameworkElement? button = null, UIElement? beside = null)
    {
        // The press closed it before this click; with a key there is no press, and one before it doesn't count.
        var closedByPress = button is not null && _pressedAway is var (closed, on) && closed == about && IsIn(on, button)
            && InputManager.Current.MostRecentInputDevice is not KeyboardDevice;
        _pressedAway = null;
        if (closedByPress)
        {
            return;
        }
        if (button is not null && About == about)
        {
            Close();
            return;
        }
        (About, _title.Text, Width, _content.Child, _beside.Child, _at) = (about, title, width, content, beside, at);
        Visibility = Visibility.Visible;
        Place();
    }

    public void Close()
    {
        (About, _content.Child, _beside.Child) = (null, null, null);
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
            _pressedAway = (About, e.OriginalSource as DependencyObject);
            Close();
        }
    }

    private static bool IsIn(DependencyObject? part, FrameworkElement button) =>
        part is Visual visual && (visual == button || button.IsAncestorOf(visual));
}
