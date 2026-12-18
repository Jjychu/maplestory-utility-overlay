using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.App.Settings;

/// <summary>
/// Lets the player reorder the items of an open dropdown (each <see cref="ComboBoxItem"/> carries its id in
/// <c>Tag</c>): drag a row up or down (a line in the accent colour shows where it will land), or press Alt+↑ / Alt+↓.
/// A click that doesn't move picks as usual; dropping never picks.
/// </summary>
internal sealed class ComboReorder
{
    private const double DragDistance = 5;

    private readonly ComboBox _box;
    private readonly Action<string, int> _move;
    private ComboBoxItem? _pressed;
    private Point _pressedAt;
    private bool _dragging;
    private int _gap = -1;
    private string? _keyId;

    public ComboReorder(ComboBox box, Action<string, int> move)
    {
        _box = box ?? throw new ArgumentNullException(nameof(box));
        _move = move ?? throw new ArgumentNullException(nameof(move));
        box.PreviewMouseLeftButtonDown += OnDown;
        box.PreviewMouseMove += OnMove;
        box.PreviewMouseLeftButtonUp += OnUp;
        box.PreviewKeyDown += OnKey;
        box.DropDownClosed += (_, _) => Reset();
    }

    /// <summary>Where a row dragged from <paramref name="from"/> to the gap before row <paramref name="gap"/> ends up.</summary>
    internal static int TargetIndex(int from, int gap) => gap > from ? gap - 1 : gap;

    private IEnumerable<ComboBoxItem> Items() =>
        _box.Items.Cast<object>().Select(i => _box.ItemContainerGenerator.ContainerFromItem(i)).OfType<ComboBoxItem>();

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        Reset();
        if (_box.IsDropDownOpen && e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(_box, source) is ComboBoxItem { Tag: string } item)
        {
            _pressed = item;
            _pressedAt = ScreenPoint(e);
        }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_pressed is null)
        {
            return;
        }
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            Reset();
            return;
        }
        var at = ScreenPoint(e);
        if (!_dragging && Math.Abs(at.Y - _pressedAt.Y) < DragDistance)
        {
            return;
        }
        _dragging = true;
        _gap = GapAt(at.Y);
        ShowLine();
        e.Handled = true;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging || _pressed is null)
        {
            Reset();
            return;
        }
        // Dropping must not pick the row (that would switch character).
        e.Handled = true;
        var items = Items().ToList();
        var from = items.IndexOf(_pressed);
        var id = (string)_pressed.Tag;
        var to = TargetIndex(from, _gap);
        Reset();
        if (from >= 0 && to != from)
        {
            _move(id, to);
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Alt || e.SystemKey is not (Key.Up or Key.Down))
        {
            // Any other key (an arrow moving the highlight, say) ends the keyboard move.
            if (Keyboard.Modifiers == ModifierKeys.None)
            {
                _keyId = null;
            }
            return;
        }
        e.Handled = true;
        var items = Items().ToList();
        // The row moved last by keyboard stays the one moving (the rebuilt list loses the highlight).
        var current = _box.IsDropDownOpen
            ? items.FirstOrDefault(i => (string?)i.Tag == _keyId) ?? items.FirstOrDefault(i => i.IsHighlighted)
            : items.FirstOrDefault(i => i.IsSelected);
        if (current?.Tag is not string id)
        {
            return;
        }
        var from = items.IndexOf(current);
        var to = from + (e.SystemKey == Key.Up ? -1 : 1);
        if (to < 0 || to >= items.Count)
        {
            return;
        }
        _move(id, to);
        if (_box.IsDropDownOpen)
        {
            _keyId = id;
            // The list is rebuilt: keep the keyboard on the row that moved.
            _box.Dispatcher.BeginInvoke(
                () => Items().FirstOrDefault(i => (string)i.Tag == id)?.Focus(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private Point ScreenPoint(MouseEventArgs e) => _box.PointToScreen(e.GetPosition(_box));

    /// <summary>The gap (0 = above the first row) nearest the pointer, by the rows' middles.</summary>
    private int GapAt(double screenY)
    {
        var gap = 0;
        foreach (var item in Items())
        {
            var middle = item.PointToScreen(new Point(0, item.ActualHeight / 2)).Y;
            if (screenY > middle)
            {
                gap++;
            }
        }
        return gap;
    }

    private void ShowLine()
    {
        var items = Items().ToList();
        for (var i = 0; i < items.Count; i++)
        {
            var top = i == _gap;
            var bottom = i == items.Count - 1 && _gap == items.Count;
            items[i].SetResourceReference(Control.BorderBrushProperty, "Theme.Accent");
            items[i].BorderThickness = new Thickness(0, top ? 2 : 0, 0, bottom ? 2 : 0);
        }
    }

    private void Reset()
    {
        foreach (var item in Items())
        {
            item.ClearValue(Control.BorderBrushProperty);
            item.ClearValue(Control.BorderThicknessProperty);
        }
        _keyId = null;
        _pressed = null;
        _dragging = false;
        _gap = -1;
    }
}
