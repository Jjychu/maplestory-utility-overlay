using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// The overlay window. It never takes focus (WS_EX_NOACTIVATE, WM_MOUSEACTIVATE → MA_NOACTIVATE), stays out
/// of the taskbar and Alt+Tab (WS_EX_TOOLWINDOW) and lets clicks through to the game (WS_EX_LAYERED +
/// WS_EX_TRANSPARENT) except in edit-layout mode. It is positioned with SetWindowPos in physical pixels so
/// it matches the game exactly on any monitor; widgets are placed in WPF units using the monitor's DPI.
/// </summary>
internal partial class OverlayWindow : Window, IOverlayView
{
    private static readonly Brush CenterLine = Freeze(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF));
    private static readonly Brush GuideLine = Freeze(Color.FromRgb(0x4D, 0xD8, 0xFF));
    private static readonly Brush GuideShade = Freeze(Color.FromArgb(0x90, 0, 0, 0));

    private readonly Dictionary<string, WidgetHost> _hosts = [];
    private IntPtr _hwnd;
    private PixelRect? _bounds;
    private bool _editing;
    private double _sizeFactor = 1;

    private WidgetHost? _dragging;
    private Point _dragStart;

    /// <summary>What moves with the drag (the dragged item, or the whole selection) and where each was, in WPF units.</summary>
    private List<(WidgetHost Host, Rect Origin)> _moving = [];
    private Rect _dragBox;
    private Vector _dragDelta;

    /// <summary>The ids of the selected items. By id, as an item can be hosted anew while it is selected.</summary>
    private readonly HashSet<string> _selected = [];
    private Point? _boxStart;

    private WidgetHost? _resizing;
    private Point _resizeStart;
    private double _resizeStartScale;
    private double _resizeStartWidth;
    private double _resizeAspect = 1;

    /// <summary>The rest of the selection, made the size of the one whose corner is dragged, and the scale each had.</summary>
    private List<(WidgetHost Host, double Scale)> _resizeWith = [];

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Root.PreviewMouseDown += OnAnyMouseDown;
        Root.SizeChanged += (_, _) =>
        {
            PlaceAll();
            DrawCenterLines();
        };
    }

    public event EventHandler<WidgetMovedEventArgs>? WidgetMoved;

    public event EventHandler<WidgetResizedEventArgs>? WidgetResized;

    public event EventHandler? EditDoneRequested;

    public event EventHandler? EditCancelRequested;

    public event EventHandler? EditResetRequested;

    public event EventHandler<CombineRequest>? CombineRequested;

    public event EventHandler<IReadOnlyList<string>>? SeparateRequested;

    /// <summary>True once the window manager agreed not to animate the overlay's show and hide (for tests).</summary>
    internal bool TransitionsDisabled { get; private set; }

    /// <summary>The window's current extended style (for tests).</summary>
    internal int ExtendedStyle => _hwnd == IntPtr.Zero ? 0 : NativeMethods.GetExtendedStyle(_hwnd);

    /// <summary>The window handle, creating it if needed (without showing the window).</summary>
    internal IntPtr EnsureHandle()
    {
        if (_hwnd == IntPtr.Zero)
        {
            new WindowInteropHelper(this).EnsureHandle();
        }
        return _hwnd;
    }

    internal double PixelScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    public void ShowGameWindow(GameWindowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.CanOverlay)
        {
            _bounds = null;
            Hide();
            return;
        }
        _bounds = state.ClientBounds;
        EnsureHandle();
        ApplyBounds();
        if (!IsVisible)
        {
            Show();
            ApplyBounds();
        }
    }

    public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1)
    {
        // A module without a widget has nothing to place, so it gets no box in edit layout either.
        if (widget is not UIElement element)
        {
            RemoveWidget(moduleId);
            return;
        }
        Host(new WidgetHost(moduleId, displayName, element) { Position = position, Scale = scale, SizeFactor = _sizeFactor });
    }

    /// <summary>An edit-layout item's preview (e.g. the banner): draggable like a widget, resizable only if the item is.</summary>
    public void AddEditItem(string id, string displayName, object preview, PixelPoint position, double scale = 1, bool resizable = false) =>
        Host(new WidgetHost(id, displayName, preview as UIElement, resizable) { Position = position, Scale = scale, FollowsGameSize = false });

    public void MoveWidget(string moduleId, PixelPoint position)
    {
        if (_hosts.TryGetValue(moduleId, out var host))
        {
            host.Position = position;
            Place(host);
        }
    }

    public void SetSizeFactor(double factor)
    {
        _sizeFactor = factor;
        foreach (var host in _hosts.Values.Where(h => h.FollowsGameSize))
        {
            host.SizeFactor = factor;
        }
    }

    public void SetCombining(string id, bool combinable, IReadOnlyList<EditItemName> members)
    {
        if (_hosts.TryGetValue(id, out var host))
        {
            (host.Combinable, host.Members) = (combinable, members);
            ShowCombineButtons();
        }
    }

    double IOverlayView.OverlayPixelScale => PixelScale is > 0 and var s && double.IsFinite(s) ? s : 1;

    private void Host(WidgetHost host)
    {
        var moduleId = host.ModuleId;
        RemoveWidget(moduleId);
        host.SetEditMode(_editing);
        host.SetSelected(_editing && _selected.Contains(moduleId));
        host.MouseLeftButtonDown += OnHostMouseDown;
        host.MouseMove += OnHostMouseMove;
        host.MouseLeftButtonUp += OnHostMouseUp;
        host.MouseRightButtonUp += OnHostRightClick;
        host.SizeChanged += (_, _) => Place(host);
        _hosts[moduleId] = host;
        WidgetCanvas.Children.Add(host);
        Place(host);
    }

    public void RemoveWidget(string moduleId)
    {
        if (!_hosts.Remove(moduleId, out var host))
        {
            return;
        }
        if (ReferenceEquals(_dragging, host))
        {
            // The drag can't go on without it: what else was moving goes back to where it is saved.
            _dragging = null;
            _moving = [];
            GuideLines.Children.Clear();
            host.ReleaseMouseCapture();
            PlaceAll();
        }
        _moving.RemoveAll(m => ReferenceEquals(m.Host, host));
        if (ReferenceEquals(_menuFor, host))
        {
            CloseMenu();
        }
        if (ReferenceEquals(_resizing, host))
        {
            // Nothing is saved, so the ones resized along go back.
            _resizing = null;
            foreach (var (other, scale) in _resizeWith)
            {
                other.SetResizing(null);
                other.Scale = scale;
            }
            _resizeWith = [];
            GuideLines.Children.Clear();
            host.ReleaseMouseCapture();
        }
        _resizeWith.RemoveAll(r => ReferenceEquals(r.Host, host));
        WidgetCanvas.Children.Remove(host);
        host.DetachWidget(); // so the same widget can be hosted again if the module is re-enabled
        ShowCombineButtons();
    }

    public void SetEditMode(bool editing)
    {
        _editing = editing;
        if (!editing && _dragging is not null)
        {
            EndDrag(save: true);
        }
        if (!editing && _resizing is not null)
        {
            EndResize();
        }
        if (!editing)
        {
            EndSelectionBox();
            CloseMenu();
            ShowNote(null);
            Select([]);
        }
        var visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        EditTint.Visibility = visibility;
        EditBanner.Visibility = visibility;
        CenterLines.Visibility = visibility;
        foreach (var host in _hosts.Values)
        {
            host.SetEditMode(editing);
        }
        ApplyExtendedStyle();
    }

    internal WidgetHost? HostFor(string moduleId) => _hosts.GetValueOrDefault(moduleId);

    /// <summary>Sets the extended styles. Clickable (no WS_EX_TRANSPARENT) only while editing the layout.</summary>
    internal static int OverlayStyle(int current, bool editing)
    {
        var style = (current | NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_NOACTIVATE |
                     NativeMethods.WS_EX_TOOLWINDOW) & ~NativeMethods.WS_EX_APPWINDOW;
        return editing ? style & ~NativeMethods.WS_EX_TRANSPARENT : style | NativeMethods.WS_EX_TRANSPARENT;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // WPF resizes the window to Windows' suggested rectangle on a DPI change; put it back over the game
        // and re-place widgets for the new scale once that has settled.
        Dispatcher.BeginInvoke(() =>
        {
            ApplyBounds();
            PlaceAll();
        });
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        ApplyExtendedStyle();
        // Hiding on focus loss must be instant, like the glows (which fade their own content): no window-manager
        // show/hide animation on the overlay.
        TransitionsDisabled = NativeMethods.DisableTransitions(_hwnd);
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            // Clicking the overlay (in edit-layout mode) must never take focus from the game.
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    private void ApplyExtendedStyle()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }
        var current = NativeMethods.GetExtendedStyle(_hwnd);
        var wanted = OverlayStyle(current, _editing);
        if (wanted != current)
        {
            NativeMethods.SetExtendedStyle(_hwnd, wanted);
        }
    }

    private void ApplyBounds()
    {
        if (_hwnd == IntPtr.Zero || _bounds is not { } b)
        {
            return;
        }
        // Also re-asserts topmost, in case the game raised itself; but not while one of our own windows (settings,
        // calibration) is in front, which would put the overlay's widgets on top of it.
        var ownWindowInFront = NativeMethods.GetForegroundProcessId() == Environment.ProcessId;
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | (ownWindowInFront ? NativeMethods.SWP_NOZORDER : 0));
        WindowOrder.RaiseAboveOverlay();
    }

    private void PlaceAll()
    {
        foreach (var host in _hosts.Values)
        {
            Place(host);
        }
    }

    /// <summary>Puts a widget at its saved pixel position, converted to WPF units and kept on screen.</summary>
    private void Place(WidgetHost host)
    {
        if (_moving.Any(m => ReferenceEquals(m.Host, host)) || ReferenceEquals(_resizing, host))
        {
            return;
        }
        var scale = PixelScale;
        var (x, y) = WidgetLayout.Clamp(
            PixelConversion.ToDips(host.Position.X, scale), PixelConversion.ToDips(host.Position.Y, scale),
            host.ActualWidth, host.ActualHeight, Root.ActualWidth, Root.ActualHeight);
        Canvas.SetLeft(host, x);
        Canvas.SetTop(host, y);
        host.SetLabelAbove(y >= host.LabelHeight + 2);
    }

    private void OnHostMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editing || sender is not WidgetHost host)
        {
            return;
        }
        if (ReferenceEquals(e.OriginalSource, host.Grip) && host.HasWidget && host.Resizable && host.BaseWidth > 0 && host.BaseHeight > 0)
        {
            BeginResize(host, e.GetPosition(WidgetCanvas));
            host.CaptureMouse();
            e.Handled = true;
            return;
        }
        BeginDrag(host, e.GetPosition(WidgetCanvas));
        host.CaptureMouse();
        e.Handled = true;
    }

    internal void BeginDrag(WidgetHost host, Point mouse)
    {
        ShowNote(null);
        _dragging = host;
        _dragStart = mouse;
        if (!host.IsSelected)
        {
            Select([host.ModuleId]);
        }
        _moving = [.. SelectedHosts.Select(h => (h, BoundsOf(h)))];
        _dragBox = _moving.Select(m => m.Origin).Aggregate(Rect.Union);
        _dragDelta = default;
    }

    /// <summary>The selected items that are on the overlay now.</summary>
    internal IReadOnlyList<WidgetHost> SelectedHosts => [.. _hosts.Values.Where(h => h.IsSelected)];

    private static Rect BoundsOf(WidgetHost host) => new(Canvas.GetLeft(host), Canvas.GetTop(host), host.ActualWidth, host.ActualHeight);

    private void Select(IEnumerable<string> ids)
    {
        _selected.Clear();
        _selected.UnionWith(ids);
        foreach (var host in _hosts.Values)
        {
            host.SetSelected(_selected.Contains(host.ModuleId));
        }
        ShowCombineButtons();
    }

    /// <summary>"Combine Banners" with two or more banners selected, "Separate Banners" with one that stands for several.</summary>
    private void ShowCombineButtons()
    {
        CombineButton.Visibility = SelectedHosts.Count(h => h.Combinable) > 1 ? Visibility.Visible : Visibility.Collapsed;
        SeparateButton.Visibility = SelectedHosts.Any(h => h.Combined) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCombineClick(object sender, RoutedEventArgs e) =>
        Combine(keep: null);

    private void Combine(string? keep) =>
        CombineRequested?.Invoke(this, new CombineRequest([.. SelectedHosts.Where(h => h.Combinable).Select(h => h.ModuleId)], keep));

    private void OnSeparateClick(object sender, RoutedEventArgs e) => Separate();

    private void Separate() =>
        SeparateRequested?.Invoke(this, [.. SelectedHosts.Where(h => h.Combined).Select(h => h.ModuleId)]);

    private void OnEmptyMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_editing)
        {
            BeginSelectionBox(e.GetPosition(WidgetCanvas));
            EditTint.CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnEmptyMouseMove(object sender, MouseEventArgs e) => DragSelectionBox(e.GetPosition(WidgetCanvas));

    private void OnEmptyMouseUp(object sender, MouseButtonEventArgs e) => EndSelectionBox();

    private void OnEmptyLostCapture(object sender, MouseEventArgs e) => EndSelectionBox();

    /// <summary>A press on an empty spot: drops the selection and starts a new box there.</summary>
    internal void BeginSelectionBox(Point mouse)
    {
        ShowNote(null);
        Select([]);
        _boxStart = mouse;
    }

    /// <summary>Stretches the box to the mouse and selects every item it touches.</summary>
    internal void DragSelectionBox(Point mouse)
    {
        if (_boxStart is not { } start)
        {
            return;
        }
        var box = new Rect(start, new Point(
            Math.Clamp(mouse.X, 0, Math.Max(0, Root.ActualWidth)), Math.Clamp(mouse.Y, 0, Math.Max(0, Root.ActualHeight))));
        Canvas.SetLeft(SelectionBox, box.X);
        Canvas.SetTop(SelectionBox, box.Y);
        SelectionBox.Width = box.Width;
        SelectionBox.Height = box.Height;
        SelectionBox.Visibility = Visibility.Visible;
        Select([.. _hosts.Values.Where(h => h.ActualWidth > 0 && h.ActualHeight > 0 && BoundsOf(h).IntersectsWith(box)).Select(h => h.ModuleId)]);
    }

    internal void EndSelectionBox()
    {
        if (_boxStart is null)
        {
            return;
        }
        _boxStart = null; // first: letting go of the mouse comes back here
        SelectionBox.Visibility = Visibility.Collapsed;
        EditTint.ReleaseMouseCapture();
    }

    private void OnHostMouseMove(object sender, MouseEventArgs e)
    {
        if (_resizing is { } resizing && ReferenceEquals(sender, resizing))
        {
            ResizeTo(resizing, e.GetPosition(WidgetCanvas), snap: !NativeMethods.IsAltDown());
            return;
        }
        if (_dragging is { } host && ReferenceEquals(sender, host))
        {
            // The overlay never has the keyboard, so WPF doesn't know which keys are down; Windows does.
            DragTo(e.GetPosition(WidgetCanvas), snap: !NativeMethods.IsAltDown());
        }
    }

    /// <summary>
    /// Moves the dragged item, and the rest of the selection along with it, with the mouse: all kept on screen, and the
    /// dragged one onto the alignment lines it comes near unless <paramref name="snap"/> is off.
    /// </summary>
    internal void DragTo(Point mouse, bool snap)
    {
        if (_dragging is not { } dragged || _moving.Count == 0)
        {
            return;
        }
        var (x, y) = WidgetLayout.Clamp(
            _dragBox.X + mouse.X - _dragStart.X, _dragBox.Y + mouse.Y - _dragStart.Y,
            _dragBox.Width, _dragBox.Height, Root.ActualWidth, Root.ActualHeight);
        IReadOnlyList<LayoutSnap.Guide> guides = [];
        if (snap)
        {
            var others = _hosts.Values.Where(h => _moving.All(m => !ReferenceEquals(m.Host, h)) && h.ActualWidth > 0 && h.ActualHeight > 0)
                .Select(BoundsOf).ToList();
            var area = new Size(Root.ActualWidth, Root.ActualHeight);
            var own = _moving.First(m => ReferenceEquals(m.Host, dragged)).Origin;
            var (left, top) = (own.X - _dragBox.X, own.Y - _dragBox.Y); // the dragged item's place in the box
            var room = new Rect(
                new Point(left, top), new Point(area.Width - (_dragBox.Right - own.Right), area.Height - (_dragBox.Bottom - own.Bottom)));
            (var spot, guides) = LayoutSnap.Snap(new Rect(x + left, y + top, own.Width, own.Height), others, area, room);
            (x, y) = (spot.X - left, spot.Y - top);
        }
        DrawGuides(guides);
        _dragDelta = new Point(x, y) - _dragBox.TopLeft;
        foreach (var (host, origin) in _moving)
        {
            Canvas.SetLeft(host, origin.X + _dragDelta.X);
            Canvas.SetTop(host, origin.Y + _dragDelta.Y);
            host.SetLabelAbove(origin.Y + _dragDelta.Y >= host.LabelHeight + 2);
        }
    }

    /// <summary>The faint lines through the middle of the screen.</summary>
    private void DrawCenterLines()
    {
        CenterLines.Children.Clear();
        double w = Root.ActualWidth, h = Root.ActualHeight;
        AddLine(CenterLines, w / 2, 0, w / 2, h, CenterLine, 1, dashed: true);
        AddLine(CenterLines, 0, h / 2, w, h / 2, CenterLine, 1, dashed: true);
    }

    private void DrawGuides(IReadOnlyList<LayoutSnap.Guide> guides)
    {
        GuideLines.Children.Clear();
        foreach (var g in guides)
        {
            // A little past both items, so it can be told from their outlines.
            var (from, to) = g.Screen ? (g.From, g.To) : (g.From - 12, g.To + 12);
            var (a, b) = g.Vertical ? (new Point(g.At, from), new Point(g.At, to)) : (new Point(from, g.At), new Point(to, g.At));
            AddLine(GuideLines, a.X, a.Y, b.X, b.Y, GuideShade, 4);
            AddLine(GuideLines, a.X, a.Y, b.X, b.Y, GuideLine, 2);
        }
    }

    private static void AddLine(Canvas layer, double x1, double y1, double x2, double y2, Brush brush, double thickness, bool dashed = false)
    {
        var line = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = thickness, SnapsToDevicePixels = true };
        if (dashed)
        {
            line.StrokeDashArray = [6, 5];
        }
        layer.Children.Add(line);
    }

    private void OnHostMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_resizing is not null && ReferenceEquals(sender, _resizing))
        {
            EndResize();
            e.Handled = true;
            return;
        }
        if (_dragging is null || !ReferenceEquals(sender, _dragging))
        {
            return;
        }
        EndDrag(save: true);
        e.Handled = true;
    }

    internal void EndDrag(bool save)
    {
        var host = _dragging!;
        var (moving, delta) = (_moving, _dragDelta);
        _dragging = null;
        _moving = [];
        GuideLines.Children.Clear();
        host.ReleaseMouseCapture();
        if (!save)
        {
            PlaceAll();
            return;
        }
        // All by the same whole number of pixels, so rounding can't shift them against each other.
        var scale = PixelScale;
        var (dx, dy) = (PixelConversion.ToPixels(delta.X, scale), PixelConversion.ToPixels(delta.Y, scale));
        foreach (var (moved, origin) in moving)
        {
            Commit(moved, new PixelPoint(PixelConversion.ToPixels(origin.X, scale) + dx, PixelConversion.ToPixels(origin.Y, scale) + dy));
        }
    }

    private void CommitPosition(WidgetHost host)
    {
        var scale = PixelScale;
        Commit(host, new PixelPoint(
            PixelConversion.ToPixels(Canvas.GetLeft(host), scale), PixelConversion.ToPixels(Canvas.GetTop(host), scale)));
    }

    private void Commit(WidgetHost host, PixelPoint position)
    {
        if (position != host.Position)
        {
            host.Position = position;
            WidgetMoved?.Invoke(this, new WidgetMovedEventArgs(host.ModuleId, position));
        }
    }

    internal void BeginResize(WidgetHost host, Point mouse)
    {
        ShowNote(null);
        if (!host.IsSelected)
        {
            Select([host.ModuleId]);
        }
        _resizing = host;
        _resizeWith = [.. SelectedHosts.Where(h => !ReferenceEquals(h, host) && CanResize(h)).Select(h => (h, h.Scale))];
        _resizeStart = mouse;
        _resizeStartScale = host.Scale;
        _resizeStartWidth = host.BaseWidth * host.DrawnScale;
        _resizeAspect = host.BaseWidth / host.BaseHeight;
        host.SetResizing(SizeReadout(host));
    }

    /// <summary>
    /// Scales the widget so its bottom-right corner follows the mouse, keeping the aspect ratio and the top-left corner,
    /// and locks onto the size of an item outside the selection that it comes near unless <paramref name="snap"/> is off.
    /// </summary>
    internal void ResizeTo(WidgetHost host, Point now, bool snap)
    {
        var dx = now.X - _resizeStart.X;
        var dy = now.Y - _resizeStart.Y;
        var width = _resizeStartWidth + (dx + dy * _resizeAspect) / 2;
        var (scale, same) = snap ? SnapSize(host, width) : (null, []);
        host.Scale = scale ?? ScaleForWidth(host, width);
        DrawSameSize(host, same);
        host.SetResizing(SizeReadout(host));
        foreach (var (other, _) in _resizeWith)
        {
            other.Scale = ScaleLike(host, other);
            other.SetResizing(SizeReadout(other));
        }
    }

    /// <summary>The player's scale for a drawn widget width, within the allowed range and without running off the right/bottom edge.</summary>
    private double ScaleForWidth(WidgetHost host, double width)
    {
        var scale = width / host.BaseWidth / host.SizeFactor;
        var fit = RoomScale(host);
        if (fit > 0)
        {
            scale = Math.Min(scale, fit);
        }
        return WidgetLayout.ClampScale(Math.Max(scale, WidgetLayout.MinScale));
    }

    /// <summary>The largest scale that stays on screen from where the widget is; 0 or less if there is no room at all.</summary>
    private double RoomScale(WidgetHost host)
    {
        // Room to the right and below from the widget's (fixed) top-left corner, minus what isn't widget.
        var extraX = Math.Max(0, host.ActualWidth - host.BaseWidth * host.DrawnScale);
        var extraY = Math.Max(0, host.ActualHeight - host.BaseHeight * host.DrawnScale);
        var roomX = Root.ActualWidth - Canvas.GetLeft(host) - extraX;
        var roomY = Root.ActualHeight - Canvas.GetTop(host) - extraY;
        return Math.Min(roomX / host.BaseWidth, roomY / host.BaseHeight) / host.SizeFactor;
    }

    private string SizeReadout(WidgetHost host)
    {
        var scale = PixelScale;
        var w = PixelConversion.ToPixels(host.BaseWidth * host.DrawnScale, scale);
        var h = PixelConversion.ToPixels(host.BaseHeight * host.DrawnScale, scale);
        return $"{w} x {h} px ({host.Scale * 100:0}%)";
    }

    internal void EndResize()
    {
        var host = _resizing!;
        var others = _resizeWith.Select(r => r.Host).ToList();
        _resizing = null;
        _resizeWith = [];
        GuideLines.Children.Clear();
        host.ReleaseMouseCapture();
        List<WidgetHost> all = [host, .. others];
        all.ForEach(h => h.SetResizing(null));
        SaveSizes(all);
        ShowNote(NoteFor(host, others));
    }

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void OnDoneClick(object sender, RoutedEventArgs e) => EditDoneRequested?.Invoke(this, EventArgs.Empty);

    private void OnCancelClick(object sender, RoutedEventArgs e) => EditCancelRequested?.Invoke(this, EventArgs.Empty);

    private void OnResetClick(object sender, RoutedEventArgs e) => EditResetRequested?.Invoke(this, EventArgs.Empty);
}
