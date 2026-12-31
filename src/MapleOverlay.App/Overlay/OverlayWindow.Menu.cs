using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.App.Overlay;

/// <summary>The right-click menu of an item in edit-layout mode: its settings, and what can be done with the selection.</summary>
internal partial class OverlayWindow
{
    private WidgetHost? _menuFor;

    /// <summary>The player asked for an item's settings; see <see cref="IOverlayView.SettingsRequested"/>.</summary>
    public event EventHandler<string>? SettingsRequested;

    private void OnHostRightClick(object sender, MouseButtonEventArgs e)
    {
        // Not in the middle of a drag with the left button.
        if (_editing && _dragging is null && _resizing is null && _boxStart is null && sender is WidgetHost host)
        {
            OpenMenu(host, e.GetPosition(WidgetCanvas));
            e.Handled = true;
        }
    }

    /// <summary>A press anywhere but on the menu closes it, and still does what it would have.</summary>
    private void OnAnyMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_menuFor is not null && !(e.OriginalSource is DependencyObject at && ItemMenu.IsAncestorOf(at)))
        {
            CloseMenu();
        }
    }

    /// <summary>Opens the menu for an item, which is selected first unless it already is one of the selection.</summary>
    internal void OpenMenu(WidgetHost host, Point mouse)
    {
        if (!host.IsSelected)
        {
            Select([host.ModuleId]);
        }
        _menuFor = host;
        ItemMenuRows.Children.Clear();
        foreach (var row in MenuRows(host))
        {
            ItemMenuRows.Children.Add(row);
        }
        ItemMenu.Visibility = Visibility.Visible;
        ItemMenu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (x, y) = WidgetLayout.Clamp(mouse.X, mouse.Y, ItemMenu.DesiredSize.Width, ItemMenu.DesiredSize.Height, Root.ActualWidth, Root.ActualHeight);
        Canvas.SetLeft(ItemMenu, x);
        Canvas.SetTop(ItemMenu, y);
    }

    private void CloseMenu()
    {
        _menuFor = null;
        ItemMenu.Visibility = Visibility.Collapsed;
        ItemMenuRows.Children.Clear();
    }

    private IEnumerable<UIElement> MenuRows(WidgetHost host)
    {
        // A combined banner leads to each of its sources, and to how they share the spot.
        IReadOnlyList<EditItemName> items = host.Combined
            ? [.. host.Members, new EditItemName(OverlayController.CombinedId, "Combined Banner")]
            : [new EditItemName(host.ModuleId, host.DisplayName)];
        foreach (var (id, name) in items)
        {
            yield return MenuRow($"{name} Settings", () => SettingsRequested?.Invoke(this, id), toolTip: "Keeps your changes and closes Edit Layout.");
        }
        var selected = SelectedHosts;
        if (host.Combinable)
        {
            yield return MenuLine();
            var several = selected.Count(h => h.Combinable) > 1;
            yield return MenuRow(several ? "Combine Selected Banners Here" : "Combine (Select 2 or More Banners First)", () => Combine(keep: host.ModuleId), several,
                "The selected banners get this one's place and size.");
            if (selected.Any(h => h.Combined))
            {
                yield return MenuRow("Separate Banners", Separate, toolTip: "Each banner goes back to its own place and size.");
            }
        }
        yield return MenuLine();
        yield return MenuRow("Center Horizontally", () => Center(host, across: true));
        yield return MenuRow("Center Vertically", () => Center(host, across: false));
        yield return MenuRow("Reset Size", ResetSizes, selected.Any(h => h.Resizable && h.HasWidget && h.Scale != 1), "Back to 100%.");
    }

    private Button MenuRow(string text, Action action, bool enabled = true, string? toolTip = null)
    {
        var row = new Button
        {
            Content = text, IsEnabled = enabled, ToolTip = toolTip, Focusable = false,
            HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 5, 14, 5),
        };
        row.SetResourceReference(StyleProperty, "Plain");
        row.Click += (_, _) =>
        {
            CloseMenu(); // first: the action can end edit mode or host items anew
            action();
        };
        return row;
    }

    private static Border MenuLine() => new() { Height = 1, Margin = new Thickness(6, 4, 6, 4), Background = new SolidColorBrush(Color.FromRgb(0x34, 0x38, 0x42)) };

    /// <summary>Puts the item in the middle of the screen one way; the rest of the selection comes along, as in a drag.</summary>
    private void Center(WidgetHost host, bool across)
    {
        var now = BoundsOf(host);
        BeginDrag(host, new Point(0, 0));
        DragTo(across
            ? new Point((Root.ActualWidth - now.Width) / 2 - now.X, 0)
            : new Point(0, (Root.ActualHeight - now.Height) / 2 - now.Y), snap: false);
        EndDrag(save: true);
    }

    private void ResetSizes()
    {
        // By id: saving a banner's size hosts the banners anew.
        foreach (var id in SelectedHosts.Where(h => h.Resizable && h.HasWidget && h.Scale != 1).Select(h => h.ModuleId).ToList())
        {
            if (_hosts.TryGetValue(id, out var host))
            {
                host.Scale = 1;
                host.UpdateLayout();
                Place(host);
                WidgetResized?.Invoke(this, new WidgetResizedEventArgs(id, 1));
            }
        }
    }
}
