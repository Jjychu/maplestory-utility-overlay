using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.App.Settings;

/// <summary>
/// Lets the player reorder the features in the window's sidebar: drag one up or down (a line in the accent colour shows
/// where it will land), or press Alt+↑ / Alt+↓ on it. Only features move; the other pages stay where they are. A click
/// that doesn't move opens the page as usual.
/// </summary>
internal sealed class PageReorder
{
    private const double DragDistance = 5;

    private readonly ListBox _list;
    private readonly Action<SettingsPage, int> _move;
    private ListBoxItem? _pressed;
    private double _pressedAt;
    private bool _dragging;
    private int _gap = -1;

    /// <summary>Takes the mouse for the dragged row. Tests, which hold no button down, leave the mouse alone.</summary>
    internal Action<UIElement> Capture { get; set; } = row => Mouse.Capture(row);

    /// <param name="move">Moves a feature's page to a position among the features.</param>
    public PageReorder(ListBox list, Action<SettingsPage, int> move)
    {
        _list = list ?? throw new ArgumentNullException(nameof(list));
        _move = move ?? throw new ArgumentNullException(nameof(move));
        list.PreviewMouseLeftButtonDown += OnDown;
        list.PreviewMouseMove += OnMove;
        list.PreviewMouseLeftButtonUp += OnUp;
        list.PreviewKeyDown += OnKey;
        list.LostMouseCapture += (_, e) =>
        {
            if (_dragging && ReferenceEquals(e.OriginalSource, _pressed))
            {
                Reset();
            }
        };
    }

    private IReadOnlyList<SettingsPage> Features() =>
        _list.Items.OfType<SettingsPage>().Where(p => p.ModuleId is not null).ToList();

    private IReadOnlyList<ListBoxItem> Rows() =>
        Features().Select(p => _list.ItemContainerGenerator.ContainerFromItem(p)).OfType<ListBoxItem>().ToList();

    private void OnDown(object sender, MouseButtonEventArgs e) =>
        Press(e.OriginalSource as DependencyObject, e.GetPosition(_list).Y);

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not null && e.LeftButton != MouseButtonState.Pressed)
        {
            Reset();
            return;
        }
        e.Handled = MoveTo(e.GetPosition(_list).Y);
    }

    private void OnUp(object sender, MouseButtonEventArgs e) => e.Handled = Release();

    /// <summary>The button went down on <paramref name="source"/>, at this height in the list.</summary>
    internal void Press(DependencyObject? source, double y)
    {
        Reset();
        // A press on the feature's on/off switch is the switch's.
        for (var at = source; at is Visual and not ListBoxItem; at = VisualTreeHelper.GetParent(at))
        {
            if (at is ButtonBase)
            {
                return;
            }
        }
        var row = source as ListBoxItem
            ?? (source is null ? null : ItemsControl.ContainerFromElement(_list, source) as ListBoxItem);
        if (row is { DataContext: SettingsPage { ModuleId: not null } })
        {
            _pressed = row;
            _pressedAt = y;
        }
    }

    /// <summary>The pointer moved with the button down; true once it is a drag.</summary>
    internal bool MoveTo(double y)
    {
        if (_pressed is null || (!_dragging && Math.Abs(y - _pressedAt) < DragDistance))
        {
            return false;
        }
        if (!_dragging)
        {
            _dragging = true;
            // Taken from the list, which would otherwise select whatever row the pointer passes over.
            Capture(_pressed);
            if (_pressed is null)
            {
                return false; // the mouse was taken away again at once
            }
        }
        _gap = Rows().Count(r => y > r.TranslatePoint(new Point(0, r.ActualHeight / 2), _list).Y);
        ShowLine();
        return true;
    }

    /// <summary>The button came up; true if that dropped a dragged feature.</summary>
    internal bool Release()
    {
        if (!_dragging || _pressed?.DataContext is not SettingsPage page)
        {
            Reset();
            return false;
        }
        var from = Features().ToList().IndexOf(page);
        var to = ComboReorder.TargetIndex(from, _gap);
        Reset();
        if (from >= 0 && to != from)
        {
            _move(page, to);
        }
        return true;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Alt || e.SystemKey is not (Key.Up or Key.Down))
        {
            return;
        }
        e.Handled = true;
        if (_list.SelectedItem is SettingsPage page)
        {
            Step(page, e.SystemKey == Key.Up ? -1 : 1);
        }
    }

    /// <summary>Alt+↑ / Alt+↓: moves a feature one place, if there is one that way.</summary>
    internal void Step(SettingsPage page, int by)
    {
        var features = Features().ToList();
        var from = features.IndexOf(page);
        var to = from + by;
        if (from >= 0 && to >= 0 && to < features.Count)
        {
            _move(page, to);
        }
    }

    private void ShowLine()
    {
        var rows = Rows();
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i].Tag = i == _gap ? "DropAbove" : i == rows.Count - 1 && _gap == rows.Count ? "DropBelow" : null;
        }
    }

    private void Reset()
    {
        foreach (var row in Rows())
        {
            row.Tag = null;
        }
        var pressed = _pressed;
        _pressed = null;
        _dragging = false;
        _gap = -1;
        if (pressed?.IsMouseCaptured == true)
        {
            pressed.ReleaseMouseCapture();
        }
    }
}
