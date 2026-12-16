using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MapleOverlay.GlowBench;

/// <summary>
/// Usage: GlowBench.exe --mode a|b|c [--fps 30] [--seconds 180] [--layers 18] [--log glowbench.log]
///   a = as the app does today: AllowsTransparency (WPF layered window, UpdateLayeredWindow each frame).
///   b = DWM recipe: no AllowsTransparency, transparent composition background, DwmExtendFrameIntoClientArea(-1),
///       WS_EX_LAYERED | WS_EX_TRANSPARENT kept with SetLayeredWindowAttributes(alpha 255).
///   c = like b but without WS_EX_LAYERED (click-through then relies on WS_EX_TRANSPARENT alone / HTTRANSPARENT).
/// Every mode is click-through, never activated, out of Alt+Tab. The window logs anything that suggests it was
/// hit or activated (mouse messages, WM_ACTIVATE, becoming the foreground window).
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string Arg(string name, string fallback)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }
        var mode = Arg("--mode", "a");
        var options = new Options(mode, int.Parse(Arg("--fps", "30")), int.Parse(Arg("--seconds", "180")),
            int.Parse(Arg("--layers", "18")), Arg("--log", $"glowbench-{mode}.log"));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new BenchWindow(options);
        window.Show();
        return app.Run();
    }
}

internal sealed record Options(string Mode, int Fps, int Seconds, int Layers, string LogPath);

internal sealed class BenchWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
    private const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x21, WM_ACTIVATE = 0x6, WM_NCHITTEST = 0x84, WM_MOUSEFIRST = 0x200, WM_MOUSELAST = 0x20E;
    private const int WM_LBUTTONDOWN = 0x201, WM_KEYDOWN = 0x100;
    private const uint SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    private readonly Options _options;
    private readonly StreamWriter _log;
    private IntPtr _hwnd;
    private int _mouseMessages, _activations, _hitTests, _keyMessages, _foregroundSamples;
    private readonly List<double> _cpuSamples = [];

    public BenchWindow(Options options)
    {
        _options = options;
        _log = new StreamWriter(options.LogPath, append: false) { AutoFlush = true };
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Background = Brushes.Transparent;
        AllowsTransparency = options.Mode == "a"; // the whole experiment: a is the layered path, b and c the DWM path
        Left = 0;
        Top = 0;
        Content = BuildContent();
        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) => StartMeasuring();
    }

    private void Log(string text) => _log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(_hwnd)!;
        source.AddHook(WndProc);

        var style = GetLong(_hwnd, GWL_EXSTYLE);
        style = (style | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        style = _options.Mode == "c" ? style & ~WS_EX_LAYERED : style | WS_EX_LAYERED;
        SetLong(_hwnd, GWL_EXSTYLE, style);

        if (_options.Mode != "a")
        {
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            Log($"DwmExtendFrameIntoClientArea hr=0x{DwmExtendFrameIntoClientArea(_hwnd, ref margins):X}");
            if (_options.Mode == "b")
            {
                Log($"SetLayeredWindowAttributes ok={SetLayeredWindowAttributes(_hwnd, 0, 255, 2)}");
            }
        }
        // No show/hide animation, no Windows 11 rounded corners (a no-op, error 0x80070057, before Windows 11).
        var on = 1;
        Log($"DWMWA_TRANSITIONS_FORCEDISABLED hr=0x{DwmSetWindowAttribute(_hwnd, 3, ref on, 4):X}");
        var doNotRound = 1;
        Log($"DWMWA_WINDOW_CORNER_PREFERENCE(DONOTROUND) hr=0x{DwmSetWindowAttribute(_hwnd, 33, ref doNotRound, 4):X}");
        var noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE: no border line on Windows 11
        Log($"DWMWA_BORDER_COLOR(NONE) hr=0x{DwmSetWindowAttribute(_hwnd, 34, ref noBorder, 4):X}");

        var screen = (Width: GetSystemMetrics(0), Height: GetSystemMetrics(1)); // primary monitor, physical pixels
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, screen.Width, screen.Height, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        Log($"mode={_options.Mode} fps={_options.Fps} layers={_options.Layers} size={screen.Width}x{screen.Height} " +
            $"exstyle=0x{GetLong(_hwnd, GWL_EXSTYLE):X} RenderTier={RenderCapability.Tier >> 16} " +
            $"(0 = software rendering: the result won't generalise)");
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(3); // MA_NOACTIVATE
        }
        if (msg == WM_ACTIVATE && (wParam.ToInt64() & 0xFFFF) != 0)
        {
            _activations++;
            Log("WM_ACTIVATE (activated) - FOCUS TAKEN");
        }
        else if (msg == WM_NCHITTEST)
        {
            _hitTests++; // normally never arrives for a click-through window
        }
        else if (msg >= WM_MOUSEFIRST && msg <= WM_MOUSELAST)
        {
            _mouseMessages++;
            if (msg == WM_LBUTTONDOWN)
            {
                Log("WM_LBUTTONDOWN reached the glow window - CLICK NOT PASSED THROUGH");
            }
        }
        else if (msg == WM_KEYDOWN)
        {
            _keyMessages++;
            Log("WM_KEYDOWN reached the glow window - KEYBOARD NOT PASSED THROUGH");
        }
        return IntPtr.Zero;
    }

    private void StartMeasuring()
    {
        var process = Process.GetCurrentProcess();
        var lastCpu = process.TotalProcessorTime;
        var lastWall = Stopwatch.StartNew();
        var started = Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) =>
        {
            process.Refresh();
            var cpu = process.TotalProcessorTime;
            var percent = (cpu - lastCpu).TotalSeconds / lastWall.Elapsed.TotalSeconds * 100; // % of one core
            lastCpu = cpu;
            lastWall.Restart();
            if (started.Elapsed.TotalSeconds > 8) // skip warm-up
            {
                _cpuSamples.Add(percent);
            }
            if (GetForegroundWindow() == _hwnd)
            {
                _foregroundSamples++;
                Log("FOREGROUND WINDOW IS THE GLOW WINDOW - FOCUS TAKEN");
            }
            Log($"cpu={percent:F1}% of one core (t={started.Elapsed.TotalSeconds:F0}s) mouseMsgs={_mouseMessages} " +
                $"activations={_activations} hitTests={_hitTests} keyMsgs={_keyMessages}");
            if (started.Elapsed.TotalSeconds >= _options.Seconds)
            {
                var avg = _cpuSamples.Count == 0 ? 0 : _cpuSamples.Average();
                var sorted = _cpuSamples.Order().ToList();
                var median = sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
                Log($"RESULT mode={_options.Mode} fps={_options.Fps} samples={_cpuSamples.Count} avg={avg:F1}% median={median:F1}% " +
                    $"mouseMsgs={_mouseMessages} activations={_activations} foreground={_foregroundSamples} keyMsgs={_keyMessages}");
                _log.Dispose();
                Application.Current.Shutdown();
            }
        };
        timer.Start();
    }

    /// <summary>Orbit-style content (as ScreenBorder.Orbit): a faint ring plus one orb, a tail of dashed outlines with a
    /// drop shadow, over the whole screen; and a soft-edged disc to judge per-pixel alpha (no black or white fringe).</summary>
    private UIElement BuildContent()
    {
        var root = new Grid { IsHitTestVisible = false };
        var holder = new Grid();
        root.Children.Add(holder);
        var c = Color.FromRgb(255, 170, 40);
        root.Loaded += (_, _) =>
        {
            var width = (double)GetSystemMetrics(0) / VisualTreeHelper.GetDpi(this).DpiScaleX;
            var height = (double)GetSystemMetrics(1) / VisualTreeHelper.GetDpi(this).DpiScaleY;
            var thickness = Math.Max(5, Math.Min(width, height) * 0.011);
            var inset = thickness * 2.5;
            var radius = thickness * 4;
            Rectangle Outline(double opacity) => new()
            {
                Margin = new Thickness(inset), RadiusX = radius, RadiusY = radius, Stroke = new SolidColorBrush(c),
                StrokeThickness = thickness, Opacity = opacity, StrokeDashCap = PenLineCap.Round,
            };
            holder.Children.Add(Outline(0.3));
            var w = width - 2 * inset - thickness;
            var h = height - 2 * inset - thickness;
            var perimeter = 2 * (w + h) - (8 - 2 * Math.PI) * radius;
            var lap = perimeter / thickness;
            var glow = new Grid { Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = thickness * 3, Opacity = 1 } };
            holder.Children.Add(glow);
            for (var layer = 0; layer < _options.Layers; layer++)
            {
                var length = lap * 0.16 * (layer + 1) / _options.Layers;
                var outline = Outline(0.13);
                outline.StrokeDashArray = [length, lap];
                glow.Children.Add(outline);
                var from = length;
                var run = new DoubleAnimation { From = from, To = from - lap, Duration = TimeSpan.FromSeconds(3), RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(run, _options.Fps);
                outline.BeginAnimation(Shape.StrokeDashOffsetProperty, run);
            }
            // Fringe check: a soft-edged disc (alpha ramps 255 -> 0) that sits still in the middle of the screen.
            var disc = new Ellipse
            {
                Width = 300, Height = 300, IsHitTestVisible = false,
                Fill = new RadialGradientBrush(
                [
                    new GradientStop(Color.FromArgb(200, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(120, 255, 170, 40), 0.6),
                    new GradientStop(Color.FromArgb(0, 255, 170, 40), 1),
                ]),
            };
            holder.Children.Add(disc);
        };
        return root;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetLongPtr(IntPtr hwnd, int index, IntPtr value);
    private static int GetLong(IntPtr hwnd, int index) => (int)GetLongPtr(hwnd, index).ToInt64();
    private static void SetLong(IntPtr hwnd, int index, int value) => SetLongPtr(hwnd, index, new IntPtr(value));
}
