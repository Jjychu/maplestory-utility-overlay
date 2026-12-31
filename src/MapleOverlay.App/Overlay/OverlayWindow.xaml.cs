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
    private Point _dragOrigin;

    private WidgetHost? _resizing;
    private Point _resizeStart;
    private double _resizeStartScale;
    private double _resizeStartWidth;
    private double _resizeAspect = 1;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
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

    double IOverlayView.OverlayPixelScale => PixelScale is > 0 and var s && double.IsFinite(s) ? s : 1;

    private void Host(WidgetHost host)
    {
        var moduleId = host.ModuleId;
        RemoveWidget(moduleId);
        host.SetEditMode(_editing);
        host.MouseLeftButtonDown += OnHostMouseDown;
        host.MouseMove += OnHostMouseMove;
        host.MouseLeftButtonUp += OnHostMouseUp;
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
            _dragging = null;
            GuideLines.Children.Clear();
            host.ReleaseMouseCapture();
        }
        if (ReferenceEquals(_resizing, host))
        {
            _resizing = null;
            host.ReleaseMouseCapture();
        }
        WidgetCanvas.Children.Remove(host);
        host.DetachWidget(); // so the same widget can be hosted again if the module is re-enabled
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
        if (ReferenceEquals(_dragging, host) || ReferenceEquals(_resizing, host))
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
            BeginResize(host, e);
            return;
        }
        BeginDrag(host, e.GetPosition(WidgetCanvas));
        host.CaptureMouse();
        e.Handled = true;
    }

    internal void BeginDrag(WidgetHost host, Point mouse)
    {
        _dragging = host;
        _dragStart = mouse;
        _dragOrigin = new Point(Canvas.GetLeft(host), Canvas.GetTop(host));
    }

    private void OnHostMouseMove(object sender, MouseEventArgs e)
    {
        if (_resizing is { } resizing && ReferenceEquals(sender, resizing))
        {
            ResizeTo(resizing, e.GetPosition(WidgetCanvas));
            return;
        }
        if (_dragging is { } host && ReferenceEquals(sender, host))
        {
            // The overlay never has the keyboard, so WPF doesn't know which keys are down; Windows does.
            DragTo(e.GetPosition(WidgetCanvas), snap: !NativeMethods.IsAltDown());
        }
    }

    /// <summary>Moves the dragged item with the mouse, onto the alignment lines it comes near unless <paramref name="snap"/> is off.</summary>
    internal void DragTo(Point mouse, bool snap)
    {
        if (_dragging is not { } host)
        {
            return;
        }
        var (x, y) = WidgetLayout.Clamp(
            _dragOrigin.X + mouse.X - _dragStart.X, _dragOrigin.Y + mouse.Y - _dragStart.Y,
            host.ActualWidth, host.ActualHeight, Root.ActualWidth, Root.ActualHeight);
        IReadOnlyList<LayoutSnap.Guide> guides = [];
        if (snap)
        {
            var others = _hosts.Values.Where(h => !ReferenceEquals(h, host) && h.ActualWidth > 0 && h.ActualHeight > 0)
                .Select(h => new Rect(Canvas.GetLeft(h), Canvas.GetTop(h), h.ActualWidth, h.ActualHeight)).ToList();
            (var spot, guides) = LayoutSnap.Snap(
                new Rect(x, y, host.ActualWidth, host.ActualHeight), others, new Size(Root.ActualWidth, Root.ActualHeight));
            (x, y) = (spot.X, spot.Y);
        }
        DrawGuides(guides);
        Canvas.SetLeft(host, x);
        Canvas.SetTop(host, y);
        host.SetLabelAbove(y >= host.LabelHeight + 2);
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
        _dragging = null;
        GuideLines.Children.Clear();
        host.ReleaseMouseCapture();
        if (!save)
        {
            Place(host);
            return;
        }
        CommitPosition(host);
    }

    private void CommitPosition(WidgetHost host)
    {
        var scale = PixelScale;
        var position = new PixelPoint(
            PixelConversion.ToPixels(Canvas.GetLeft(host), scale), PixelConversion.ToPixels(Canvas.GetTop(host), scale));
        if (position != host.Position)
        {
            host.Position = position;
            WidgetMoved?.Invoke(this, new WidgetMovedEventArgs(host.ModuleId, position));
        }
    }

    private void BeginResize(WidgetHost host, MouseButtonEventArgs e)
    {
        _resizing = host;
        _resizeStart = e.GetPosition(WidgetCanvas);
        _resizeStartScale = host.Scale;
        _resizeStartWidth = host.BaseWidth * host.DrawnScale;
        _resizeAspect = host.BaseWidth / host.BaseHeight;
        host.CaptureMouse();
        host.SetResizing(SizeReadout(host));
        e.Handled = true;
    }

    /// <summary>Scales the widget so its bottom-right corner follows the mouse, keeping the aspect ratio and the top-left corner.</summary>
    private void ResizeTo(WidgetHost host, Point now)
    {
        var dx = now.X - _resizeStart.X;
        var dy = now.Y - _resizeStart.Y;
        var width = _resizeStartWidth + (dx + dy * _resizeAspect) / 2;
        var scale = ScaleForWidth(host, width);
        host.Scale = scale;
        host.SetResizing(SizeReadout(host));
    }

    /// <summary>The player's scale for a drawn widget width, within the allowed range and without running off the right/bottom edge.</summary>
    private double ScaleForWidth(WidgetHost host, double width)
    {
        var scale = width / host.BaseWidth / host.SizeFactor;
        // Room to the right and below from the widget's (fixed) top-left corner, minus what isn't widget.
        var extraX = Math.Max(0, host.ActualWidth - host.BaseWidth * host.DrawnScale);
        var extraY = Math.Max(0, host.ActualHeight - host.BaseHeight * host.DrawnScale);
        var roomX = Root.ActualWidth - Canvas.GetLeft(host) - extraX;
        var roomY = Root.ActualHeight - Canvas.GetTop(host) - extraY;
        var fit = Math.Min(roomX / host.BaseWidth, roomY / host.BaseHeight) / host.SizeFactor;
        if (fit > 0)
        {
            scale = Math.Min(scale, fit);
        }
        return WidgetLayout.ClampScale(Math.Max(scale, WidgetLayout.MinScale));
    }

    private string SizeReadout(WidgetHost host)
    {
        var scale = PixelScale;
        var w = PixelConversion.ToPixels(host.BaseWidth * host.DrawnScale, scale);
        var h = PixelConversion.ToPixels(host.BaseHeight * host.DrawnScale, scale);
        return $"{w} x {h} px ({host.Scale * 100:0}%)";
    }

    private void EndResize()
    {
        var host = _resizing!;
        _resizing = null;
        host.ReleaseMouseCapture();
        host.SetResizing(null);
        host.UpdateLayout();
        Place(host);
        // Position first: a resize handler may re-host the item (e.g. the banner placeholder moving to its new spot).
        CommitPosition(host);
        WidgetResized?.Invoke(this, new WidgetResizedEventArgs(host.ModuleId, host.Scale));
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
