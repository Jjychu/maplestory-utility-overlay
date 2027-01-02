using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Alerts;

/// <summary>A click-through, never-activated window over the game showing one glow, whichever way it is drawn.</summary>
internal interface IGlowWindow
{
    /// <summary>The glow's own fade-out when it is stopped, in ms (null: the current setting).</summary>
    int? StopFadeMilliseconds { get; init; }

    bool IsVisible { get; }

    /// <summary>The window closed, whoever closed it.</summary>
    event EventHandler? Closed;

    /// <summary>Moves and sizes the window in physical pixels, topmost, without activating it.</summary>
    void PlaceInPixels(PixelRect rect);

    /// <summary>Runs <paramref name="strength"/> (0-1) on the whole glow; it replaces the one running and starts where that one is.</summary>
    void Fade(DoubleAnimationBase strength);

    void Close();
}

/// <summary>A glow with moving parts: WPF redraws the window whenever something in it changes, or its strength does.</summary>
internal sealed class LiveGlowWindow : AlertWindow, IGlowWindow
{
    public int? StopFadeMilliseconds { get; init; }

    void IGlowWindow.PlaceInPixels(PixelRect rect) => PlaceInPixels(rect);

    public void Fade(DoubleAnimationBase strength) => (Content as UIElement)?.BeginAnimation(OpacityProperty, strength);
}

/// <summary>
/// A glow whose picture never changes, only its strength: drawn once and handed to Windows, which then fades the whole
/// window by itself. WPF redraws and copies every pixel of a see-through window at each step of a fade (about 11 % of a
/// core for a pulsing 2560x1440 screen glow at 20 steps a second); setting the window's strength copies nothing. It is
/// also up sooner than a WPF window. It is redrawn only when its size changes. Use it on the UI thread.
/// </summary>
internal sealed class StillGlowWindow : NativeWindow, IGlowWindow
{
    private readonly HwndSource _keepsAnimationsRunning;

    private readonly Func<double, FrameworkElement> _build;
    private readonly GlowStrength _strength;
    private PixelRect _bounds;
    private byte _alpha;

    /// <summary>Opens the window at <paramref name="bounds"/>, still fully see-through: <see cref="Fade"/> brings it up.</summary>
    /// <param name="build">Makes the picture, filling the size it is given, for a screen of this many pixels per unit.</param>
    public StillGlowWindow(PixelRect bounds, Func<double, FrameworkElement> build)
    {
        _build = build;
        _strength = new GlowStrength(SetStrength);
        _keepsAnimationsRunning = GlowStrength.KeepAnimationsRunning();
        try
        {
            CreateHandle(new CreateParams
            {
                X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height,
                Style = WS_POPUP, ExStyle = AlertWindow.AlertStyle(NativeMethods.WS_EX_TOPMOST),
            });
            Draw(bounds);
            NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
        }
        catch
        {
            DestroyHandle();
            _keepsAnimationsRunning.Dispose();
            throw;
        }
    }

    public int? StopFadeMilliseconds { get; init; }

    /// <summary>How strong the glow is now, 0-255 (for tests and the cost benchmark).</summary>
    internal byte Alpha => _alpha;

    /// <summary>How many times any glow's strength was changed (for the cost benchmark).</summary>
    internal static long StrengthChanges { get; private set; }

    public bool IsVisible => Handle != IntPtr.Zero;

    public event EventHandler? Closed;

    public void PlaceInPixels(PixelRect rect)
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }
        if ((rect.Width, rect.Height) != (_bounds.Width, _bounds.Height))
        {
            Draw(rect);
        }
        _bounds = rect;
        NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, rect.X, rect.Y, rect.Width, rect.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
    }

    public void Fade(DoubleAnimationBase strength) => _strength.BeginAnimation(GlowStrength.ValueProperty, strength);

    public void Close()
    {
        if (Handle == IntPtr.Zero)
        {
            return;
        }
        _strength.BeginAnimation(GlowStrength.ValueProperty, null); // its clock would otherwise keep running
        DestroyHandle();
        _keepsAnimationsRunning.Dispose();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            m.Result = NativeMethods.MA_NOACTIVATE;
            return;
        }
        base.WndProc(ref m);
    }

    private void SetStrength(double value)
    {
        var alpha = (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
        if (alpha == _alpha || Handle == IntPtr.Zero)
        {
            return;
        }
        _alpha = alpha;
        StrengthChanges++;
        var blend = Blend;
        UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, ULW_ALPHA);
    }

    private BlendFunction Blend => new() { SourceConstantAlpha = _alpha, AlphaFormat = AC_SRC_ALPHA };

    /// <summary>The picture for a window of this size, in the pixels WPF would show in a window of its own.</summary>
    internal static RenderTargetBitmap Picture(Func<double, FrameworkElement> build, int width, int height, double scale)
    {
        var root = build(scale);
        var size = new Size(width / scale, height / scale);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var picture = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(root);
        return picture;
    }

    private void Draw(PixelRect bounds)
    {
        var picture = Picture(_build, bounds.Width, bounds.Height, GetDpiForWindow(Handle) is > 0 and var dpi ? dpi / 96.0 : 1);
        var info = new BitmapInfo { Size = 40, Width = bounds.Width, Height = -bounds.Height, Planes = 1, BitCount = 32 }; // negative: top row first
        var device = CreateCompatibleDC(IntPtr.Zero);
        var bitmap = CreateDIBSection(device, ref info, 0, out var pixels, IntPtr.Zero, 0);
        try
        {
            if (bitmap == IntPtr.Zero)
            {
                throw new Win32Exception("No memory for the glow's picture");
            }
            var stride = bounds.Width * 4;
            picture.CopyPixels(Int32Rect.Empty, pixels, stride * bounds.Height, stride);
            var before = SelectObject(device, bitmap);
            var place = new NativePoint { X = bounds.X, Y = bounds.Y };
            var size = new NativePoint { X = bounds.Width, Y = bounds.Height };
            var from = default(NativePoint);
            var blend = Blend;
            var handed = UpdateLayeredWindow(Handle, IntPtr.Zero, ref place, ref size, device, ref from, 0, ref blend, ULW_ALPHA);
            var error = Marshal.GetLastWin32Error();
            SelectObject(device, before);
            if (!handed)
            {
                throw new Win32Exception(error);
            }
            _bounds = bounds;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(device);
        }
    }

    private const int WS_POPUP = unchecked((int)0x80000000);
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint ULW_ALPHA = 2;
    private const byte AC_SRC_ALPHA = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant, Colors;
    }

    // With no picture: only the strength changes.
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(
        IntPtr window, IntPtr screen, IntPtr place, IntPtr size, IntPtr source, IntPtr from, uint key, ref BlendFunction blend, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(
        IntPtr window, IntPtr screen, ref NativePoint place, ref NativePoint size, IntPtr source, ref NativePoint from, uint key, ref BlendFunction blend, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr device);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr device, ref BitmapInfo info, uint usage, out IntPtr pixels, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr device, IntPtr item);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr device);
}

/// <summary>Lets a WPF animation, with its timing and its hand-over to the next one, drive a plain window.</summary>
internal sealed class GlowStrength(Action<double> changed) : UIElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(GlowStrength), new PropertyMetadata(0.0, (o, e) => ((GlowStrength)o)._changed((double)e.NewValue)));

    private readonly Action<double> _changed = changed;

    public double Value => (double)GetValue(ValueProperty);

    /// <summary>
    /// WPF runs its animations only while the thread has a WPF window, shown or not, and a plain one isn't. The overlay's
    /// usually is there, but a glow that never faded would never go: so one that is never shown, for as long as the glow.
    /// </summary>
    public static HwndSource KeepAnimationsRunning() => new(new HwndSourceParameters("MapleOverlay glow timing", 1, 1)
    {
        WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE, // a popup
    });
}
