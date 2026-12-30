using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The bar for the two graphs of a window: moves and zooms both, and keeps them at the same time on request. Each may show
/// another time while they aren't kept together; then it moves both by as much, until one of them is at an end. Its zoom always
/// gives both the same scale.
/// </summary>
internal sealed class BothBar : DockPanel
{
    private readonly ToggleButton _sync = new() { Content = "Sync", FontSize = 10, Padding = new Thickness(7, 0, 7, 0), ToolTip = "Both graphs show the same time at the same scale, and zoom and move together", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private readonly RepeatButton _earlier = Step("◀", "Move both earlier"), _later = Step("▶", "Move both later");
    private readonly ScrollBar _scroll = new() { Orientation = Orientation.Horizontal, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
    private readonly Button _out = new() { Content = "−", MinWidth = 24 }, _in = new() { Content = "+", MinWidth = 24, Margin = new Thickness(4, 0, 0, 0) }, _whole = new() { Content = "All", Margin = new Thickness(4, 0, 0, 0) };
    private readonly TextBlock _hint = new() { Text = "Zoom in to move both", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _before = new();
    private readonly StackPanel _zoom = new() { Orientation = Orientation.Horizontal };
    private double _at;
    private bool _setting;

    public BothBar()
    {
        Margin = new Thickness(12, 3, 12, 3);
        _sync.SetResourceReference(StyleProperty, "SmallToggle");
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _before.Children.Add(_sync);
        foreach (var button in new[] { _out, _in, _whole })
        {
            button.SetResourceReference(StyleProperty, "TimelineButton");
            _zoom.Children.Add(button);
        }
        foreach (var (button, name) in new[] { (_out, "Zoom out in both, to the same scale"), (_in, "Zoom in in both, to the same scale"), (_whole, "Show all of both fights, at the same scale") })
        {
            button.ToolTip = name;
            AutomationProperties.SetName(button, name);
        }
        AutomationProperties.SetName(_sync, "Sync");
        AutomationProperties.SetName(_scroll, "Move both graphs");
        _scroll.ToolTip = "Drag to move both graphs";
        SetDock(_before, Dock.Left);
        SetDock(_earlier, Dock.Left);
        SetDock(_zoom, Dock.Right);
        SetDock(_later, Dock.Right);
        foreach (var part in new UIElement[] { _before, _earlier, _zoom, _later, new Grid { Children = { _scroll, _hint } } })
        {
            Children.Add(part);
        }

        _sync.Click += (_, _) => Synced?.Invoke(_sync.IsChecked == true);
        _scroll.ValueChanged += (_, _) => MoveTo(_scroll.Value);
        _earlier.Click += (_, _) => MoveTo(_at - (_scroll.ViewportSize / 10));
        _later.Click += (_, _) => MoveTo(_at + (_scroll.ViewportSize / 10));
        _out.Click += (_, _) => Zoomed?.Invoke(-2);
        _in.Click += (_, _) => Zoomed?.Invoke(2);
        _whole.Click += (_, _) => Whole?.Invoke();
    }

    public event Action<bool>? Synced;

    /// <summary>Both are to move by so many seconds.</summary>
    public event Action<double>? Moved;

    /// <summary>Both are to zoom in (above 0) or out by steps of the wheel.</summary>
    public event Action<double>? Zoomed;

    public event Action? Whole;

    public void Show(IReadOnlyList<FightGraphView> views, bool synced)
    {
        // One that shows its whole fight has nowhere to go and doesn't hold the other.
        var moving = views.Where(v => v.MaxFrom > 0).ToList();
        _setting = true;
        _at = moving.Select(v => v.From).DefaultIfEmpty(0).Min();
        _scroll.Maximum = _at + moving.Select(v => v.MaxFrom - v.From).DefaultIfEmpty(0).Min();
        _scroll.ViewportSize = _scroll.LargeChange = (moving.Count > 0 ? moving : views).Min(v => v.Shown);
        _scroll.SmallChange = _scroll.ViewportSize / 20;
        _scroll.Value = _at;
        _setting = false;
        (_scroll.Visibility, _hint.Visibility) = moving.Count > 0 ? (Visibility.Visible, Visibility.Hidden) : (Visibility.Hidden, Visibility.Visible);
        _earlier.IsEnabled = _at > 0;
        _later.IsEnabled = _at < _scroll.Maximum;
        _out.IsEnabled = _whole.IsEnabled = moving.Count > 0 || views.Any(v => Math.Abs(v.Shown - views[0].Shown) > 0.001);
        _in.IsEnabled = views.Any(v => v.Shown > FightGraphView.MinShown);
        _sync.IsChecked = synced;
        // As wide as the chart, like the bar of a single graph.
        _before.Width = views[0].Left - 28;
        _zoom.Width = Math.Max(126, views[0].Right - 24);
    }

    private void MoveTo(double at)
    {
        at = Math.Clamp(at, 0, _scroll.Maximum);
        if (!_setting && at != _at)
        {
            Moved?.Invoke(at - _at);
        }
    }

    private static RepeatButton Step(string sign, string name)
    {
        var button = new RepeatButton { Content = sign, FontSize = 9, Width = 24, ToolTip = name };
        button.SetResourceReference(StyleProperty, "TimelineStep");
        AutomationProperties.SetName(button, name);
        return button;
    }
}
