using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using Xunit.Abstractions;

namespace MapleOverlay.Capture.Tests;

/// <summary>A fact that only runs when an environment variable is set to 1 (needs a real desktop).</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute(string variable)
    {
        if (Environment.GetEnvironmentVariable(variable) != "1")
        {
            Skip = $"Live capture test; set {variable}=1 to run it on a real desktop.";
        }
    }
}

/// <summary>A theory that only runs when an environment variable is set to 1 (needs a real desktop).</summary>
public sealed class LiveTheoryAttribute : TheoryAttribute
{
    public LiveTheoryAttribute(string variable)
    {
        if (Environment.GetEnvironmentVariable(variable) != "1")
        {
            Skip = $"Live capture test; set {variable}=1 to run it on a real desktop.";
        }
    }
}

/// <summary>
/// Tests against real windows with Windows Graphics Capture. Skipped by default (and in CI): they need an
/// interactive desktop and a GPU or WARP.
/// </summary>
public class LiveCaptureTests(ITestOutputHelper output)
{
    [LiveFact("MAPLEOVERLAY_LIVE_CAPTURE")]
    public void Captures_the_client_area_of_a_real_window()
    {
        Assert.True(WindowsGraphicsCaptureSource.IsSupported());
        var fill = Color.FromRgb(200, 40, 120);
        using var window = TestWindow.Show(fill, width: 640, height: 360);
        var windows = new Win32WindowSystem();
        var tracker = new FixedTracker(window.Handle, windows);
        using var source = new WindowsGraphicsCaptureSource(tracker, windows, new SystemClock());

        var frame = WaitForFrame(source);

        var client = windows.GetClientBounds(window.Handle)!.Value;
        output.WriteLine($"client {client}, visible {windows.GetVisibleBounds(window.Handle)}, frame {frame.Width}x{frame.Height}");
        Assert.Equal(client.Width, frame.Width);
        Assert.Equal(client.Height, frame.Height);
        // Near the corners (Windows 11 rounds the window corners): proves the title bar and borders were cropped away.
        foreach (var (x, y) in new[] { (0, 10), (10, 0), (frame.Width - 1, frame.Height - 12), (frame.Width - 12, frame.Height - 1), (frame.Width / 2, frame.Height / 2) })
        {
            Assert.Equal(fill, FolderFrameSourceTests.PixelAt(frame, x, y));
        }
    }

    [LiveFact("MAPLEOVERLAY_LIVE_CAPTURE")]
    public void Follows_a_resize_and_stops_when_the_window_closes()
    {
        var fill = Color.FromRgb(30, 160, 90);
        var window = TestWindow.Show(fill, width: 400, height: 300);
        var windows = new Win32WindowSystem();
        var tracker = new FixedTracker(window.Handle, windows);
        using var source = new WindowsGraphicsCaptureSource(tracker, windows, new SystemClock());
        WaitForFrame(source);

        // The first frame at the new size only resizes the frame pool; Windows sends the next one when the window
        // draws again (the game draws all the time), so repaint with a new color.
        window.Resize(700, 500);
        source.TryGetFrame();
        var repaint = Color.FromRgb(20, 60, 200);
        window.Fill(repaint);
        var client = windows.GetClientBounds(window.Handle)!.Value;
        var resized = WaitForFrame(source, f => f.Width == client.Width && f.Height == client.Height);
        Assert.Equal(repaint, FolderFrameSourceTests.PixelAt(resized, resized.Width - 12, resized.Height - 12));

        window.Dispose();
        tracker.Gone = true;
        Assert.Null(source.TryGetFrame());
        Assert.Equal(0, source.CapturedWindow);
    }

    [LiveFact("MAPLEOVERLAY_LIVE_CAPTURE")]
    public void GameCapture_finds_and_streams_a_window_on_the_capture_thread()
    {
        var fill = Color.FromRgb(240, 200, 20);
        using var window = TestWindow.Show(fill, width: 500, height: 300);
        // Treat this test process as "the game", so the finder picks the test window.
        var options = new CaptureOptions
        {
            WindowClassNames = [],
            ProcessNames = [Process.GetCurrentProcess().ProcessName],
            FramesPerSecond = 30,
        };
        using var capture = new GameCapture(options, new SystemClock());
        Color? seen = null;
        using var got = new ManualResetEventSlim();
        capture.Service.FrameCaptured += (_, f) =>
        {
            seen = FolderFrameSourceTests.PixelAt(f, f.Width / 2, f.Height / 2);
            got.Set();
        };
        capture.Service.CaptureFailed += (_, ex) => output.WriteLine($"capture error: {ex}");

        capture.Start();
        var ok = got.Wait(TimeSpan.FromSeconds(5));
        capture.Stop();

        Assert.True(ok);
        Assert.Equal(window.Handle, capture.Tracker.Current?.Handle);
        Assert.Equal(fill, seen);
    }

    /// <summary>For the maintainer: with the game running, saves one captured frame to a PNG and prints its path.</summary>
    [LiveFact("MAPLEOVERLAY_LIVE_GAME")]
    public void Captures_the_running_game()
    {
        using var capture = new GameCapture(new CaptureOptions(), new SystemClock());
        CapturedFrame? kept = null;
        using var got = new ManualResetEventSlim();
        capture.Service.FrameCaptured += (_, f) =>
        {
            kept ??= f.Copy();
            got.Set();
        };
        capture.Service.CaptureFailed += (_, ex) => output.WriteLine($"capture error: {ex.Message}");

        capture.Start();
        var ok = got.Wait(TimeSpan.FromSeconds(10));
        // Class and process names only; the window title can contain player-specific text.
        output.WriteLine(capture.Tracker.Current is { } game
            ? $"game window: {game.Describe()}"
            : "game window: not found");
        capture.Stop();

        Assert.True(ok, "No frame within 10 s. Is the game running and not minimized?");
        var path = Path.Combine(Path.GetTempPath(), $"maple-capture-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        SavePng(kept!, path);
        output.WriteLine($"saved {kept!.Width}x{kept.Height} frame to {path}");
    }

    private static CapturedFrame WaitForFrame(IFrameSource source, Func<CapturedFrame, bool>? accept = null)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (source.TryGetFrame() is { } frame && (accept?.Invoke(frame) ?? true))
            {
                return frame.Copy();
            }
            Thread.Sleep(30);
        }
        throw new TimeoutException("No frame captured within 5 s.");
    }

    private static void SavePng(CapturedFrame frame, string path)
    {
        var bitmap = BitmapSource.Create(
            frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels.ToArray(), frame.Stride);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private sealed class FixedTracker(nint handle, IWindowSystem windows) : IGameWindowTracker
    {
        public bool Gone { get; set; }

        public GameWindowInfo? Current =>
            Gone ? null : new GameWindowInfo(handle, 0, windows.GetClientBounds(handle) ?? default, windows.IsMinimized(handle));

        public event EventHandler<GameWindowChangedEventArgs>? Changed
        {
            add { }
            remove { }
        }
    }

    /// <summary>A plain WPF window filled with one color, running on its own STA thread.</summary>
    private sealed class TestWindow : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private readonly Window _window;

        private TestWindow(Dispatcher dispatcher, Window window, nint handle)
        {
            _dispatcher = dispatcher;
            _window = window;
            Handle = handle;
        }

        public nint Handle { get; }

        public static TestWindow Show(Color fill, int width, int height)
        {
            TestWindow? result = null;
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                var window = new Window
                {
                    Title = "MapleOverlay capture test",
                    Width = width,
                    Height = height,
                    Left = 100,
                    Top = 100,
                    Background = new SolidColorBrush(fill),
                    ShowActivated = false,
                    Topmost = true,
                };
                window.Show();
                result = new TestWindow(Dispatcher.CurrentDispatcher, window, new WindowInteropHelper(window).Handle);
                ready.Set();
                Dispatcher.Run();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            ready.Wait();
            Thread.Sleep(300); // let it paint
            return result!;
        }

        public void Resize(int width, int height)
        {
            _dispatcher.Invoke(() =>
            {
                _window.Width = width;
                _window.Height = height;
            });
            Thread.Sleep(300);
        }

        public void Fill(Color color)
        {
            _dispatcher.Invoke(() => _window.Background = new SolidColorBrush(color));
            Thread.Sleep(300);
        }

        public void Dispose()
        {
            if (!_dispatcher.HasShutdownStarted)
            {
                _dispatcher.Invoke(_window.Close);
                _dispatcher.InvokeShutdown();
            }
        }
    }
}
