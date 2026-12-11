using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// The overlay window. It never takes focus (WS_EX_NOACTIVATE, WM_MOUSEACTIVATE → MA_NOACTIVATE), stays out
/// of the taskbar and Alt+Tab (WS_EX_TOOLWINDOW) and lets clicks through to the game (WS_EX_LAYERED +
/// WS_EX_TRANSPARENT) except in edit-layout mode. It is positioned with SetWindowPos in physical pixels so
/// it matches the game exactly on any monitor; widgets are placed in WPF units using the monitor's DPI.
/// </summary>
internal partial class OverlayWindow : Window, IOverlayView
{
    private readonly Dictionary<string, WidgetHost> _hosts = [];
    private IntPtr _hwnd;
    private PixelRect? _bounds;
    private bool _editing;

    private WidgetHost? _dragging;
    private Point _dragStart;
    private Point _dragOrigin;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Root.SizeChanged += (_, _) => PlaceAll();
    }

    public event EventHandler<WidgetMovedEventArgs>? WidgetMoved;

    public event EventHandler? EditDoneRequested;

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

    public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position)
    {
        RemoveWidget(moduleId);
        var host = new WidgetHost(moduleId, displayName, widget as UIElement) { Position = position };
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
        var visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        EditTint.Visibility = visibility;
        EditBanner.Visibility = visibility;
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
        // Also re-asserts topmost, in case the game raised itself.
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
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
        if (ReferenceEquals(_dragging, host))
        {
            return;
        }
        var scale = PixelScale;
        var (x, y) = WidgetLayout.Clamp(
            PixelConversion.ToDips(host.Position.X, scale), PixelConversion.ToDips(host.Position.Y, scale),
            host.ActualWidth, host.ActualHeight, Root.ActualWidth, Root.ActualHeight);
        Canvas.SetLeft(host, x);
        Canvas.SetTop(host, y);
    }

    private void OnHostMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editing || sender is not WidgetHost host)
        {
            return;
        }
        _dragging = host;
        _dragStart = e.GetPosition(WidgetCanvas);
        _dragOrigin = new Point(Canvas.GetLeft(host), Canvas.GetTop(host));
        host.CaptureMouse();
        e.Handled = true;
    }

    private void OnHostMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging is not { } host || !ReferenceEquals(sender, host))
        {
            return;
        }
        var now = e.GetPosition(WidgetCanvas);
        var (x, y) = WidgetLayout.Clamp(
            _dragOrigin.X + now.X - _dragStart.X, _dragOrigin.Y + now.Y - _dragStart.Y,
            host.ActualWidth, host.ActualHeight, Root.ActualWidth, Root.ActualHeight);
        Canvas.SetLeft(host, x);
        Canvas.SetTop(host, y);
    }

    private void OnHostMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging is null || !ReferenceEquals(sender, _dragging))
        {
            return;
        }
        EndDrag(save: true);
        e.Handled = true;
    }

    private void EndDrag(bool save)
    {
        var host = _dragging!;
        _dragging = null;
        host.ReleaseMouseCapture();
        if (!save)
        {
            Place(host);
            return;
        }
        var scale = PixelScale;
        var position = new PixelPoint(
            PixelConversion.ToPixels(Canvas.GetLeft(host), scale), PixelConversion.ToPixels(Canvas.GetTop(host), scale));
        if (position != host.Position)
        {
            host.Position = position;
            WidgetMoved?.Invoke(this, new WidgetMovedEventArgs(host.ModuleId, position));
        }
    }

    private void OnDoneClick(object sender, RoutedEventArgs e) => EditDoneRequested?.Invoke(this, EventArgs.Empty);
}
