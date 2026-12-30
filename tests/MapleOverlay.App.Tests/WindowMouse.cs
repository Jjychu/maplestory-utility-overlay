using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MapleOverlay.App.Tests;

/// <summary>
/// Clicks in a test's own window by giving WPF the report it makes of a message from Windows, so that everything it does
/// with a press happens (an open popup closing on it, the button under it being clicked). The real pointer isn't moved.
/// WPF has no public way in, so this reaches for its internal types.
/// </summary>
internal static class WindowMouse
{
    // WPF's RawMouseActions.
    private const int Activate = 0x2, Move = 0x10, Down = 0x40, Up = 0x80;
    private const int LeftButton = 1;

    /// <summary>
    /// Clicks in the middle of it. Its window is moved so that this is where the real pointer is: as a popup closes, WPF
    /// asks Windows where the pointer is, and only gives the press on to what is there.
    /// </summary>
    public static void Click(FrameworkElement on)
    {
        var at = new Point(on.ActualWidth / 2, on.ActualHeight / 2);
        var window = Window.GetWindow(on)!;
        window.Topmost = true; // nothing over it at the pointer
        GetCursorPos(out var pointer);
        var (now, scale) = (on.PointToScreen(at), System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX);
        if (Math.Abs(pointer.X - now.X) > 2 || Math.Abs(pointer.Y - now.Y) > 2)
        {
            (window.Left, window.Top) = (window.Left + ((pointer.X - now.X) / scale), window.Top + ((pointer.Y - now.Y) / scale));
        }
        // Windows takes a moment to put it there. While a popup is open, that has the mouse, and nothing under it is told.
        for (var tries = 0; tries == 0 || (tries < 20 && !on.IsMouseOver && Mouse.Captured is null); tries++)
        {
            Thread.Sleep(100);
            on.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Send(on, at, Move, down: false);
        }
        Send(on, at, Down, down: true);
        Send(on, at, Up, down: false);
        GetCursorPos(out var after);
        Assert.True(Math.Abs(after.X - pointer.X) <= 2 && Math.Abs(after.Y - pointer.Y) <= 2, $"The pointer was moved by {after.X - pointer.X}, {after.Y - pointer.Y} during the click: leave it alone and run it again.");
    }

    private static void Send(FrameworkElement on, Point at, int message, bool down)
    {
        var source = (HwndSource)PresentationSource.FromVisual(on);
        var point = source.CompositionTarget.TransformToDevice.Transform(on.TranslatePoint(at, (UIElement)source.RootVisual));
        // WPF asks the thread's key state whether the button is down.
        var keys = new byte[256];
        GetKeyboardState(keys);
        keys[LeftButton] = (byte)(down ? 0x80 : 0);
        SetKeyboardState(keys);
        // While something has the mouse, Windows sends all of it there, in that window's coordinates.
        var target = GetCapture() is var captured && captured != 0 ? captured : source.Handle;
        var from = HwndSource.FromHwnd(target) ?? source;
        var native = new NativePoint { X = (int)point.X, Y = (int)point.Y };
        MapWindowPoints(source.Handle, from.Handle, ref native, 1);
        Report(from, Activate | Move | message, native);
        on.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void Report(PresentationSource from, int actions, NativePoint at)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var wpf = typeof(InputManager).Assembly;
        var report = wpf.GetType("System.Windows.Input.RawMouseInputReport", true)!.GetConstructors(Any)[0].Invoke(
            [InputMode.Foreground, Environment.TickCount, from, Enum.ToObject(wpf.GetType("System.Windows.Input.RawMouseActions", true)!, actions), at.X, at.Y, 0, (nint)0]);
        var input = (InputEventArgs)wpf.GetType("System.Windows.Input.InputReportEventArgs", true)!.GetConstructors(Any)[0].Invoke([Mouse.PrimaryDevice, report]);
        input.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", Any)!.GetValue(null)!;
        InputManager.Current.ProcessInput(input);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool GetKeyboardState(byte[] keys);

    [DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] keys);

    [DllImport("user32.dll")]
    private static extern nint GetCapture();

    [DllImport("user32.dll")]
    private static extern int MapWindowPoints(nint from, nint to, ref NativePoint point, int count);
}
