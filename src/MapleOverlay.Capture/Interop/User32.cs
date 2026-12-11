using System.Runtime.InteropServices;

namespace MapleOverlay.Capture.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct Win32Rect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public readonly PixelRect ToPixelRect() => new(Left, Top, Right - Left, Bottom - Top);
}

[StructLayout(LayoutKind.Sequential)]
internal struct Win32Point
{
    public int X;
    public int Y;
}

internal static unsafe partial class User32
{
    /// <summary>DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2.</summary>
    public static readonly nint PerMonitorAwareV2 = -4;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindow(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    public static partial int GetClassName(nint hWnd, char* className, int maxCount);

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(nint hWnd, out Win32Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ClientToScreen(nint hWnd, ref Win32Point point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint hWnd, out Win32Rect rect);

    /// <summary>Windows 10 1607+. Returns the previous context, or 0 on failure.</summary>
    [LibraryImport("user32.dll")]
    public static partial nint SetThreadDpiAwarenessContext(nint dpiContext);
}

internal static partial class DwmApi
{
    public const int DwmwaExtendedFrameBounds = 9;

    [LibraryImport("dwmapi.dll")]
    public static partial int DwmGetWindowAttribute(nint hWnd, int attribute, out Win32Rect value, int size);
}

/// <summary>
/// Makes Win32 coordinate calls on this thread return physical pixels (per-monitor DPI aware) until disposed,
/// whatever DPI awareness the process has. Windows Graphics Capture frames are always physical pixels.
/// </summary>
internal readonly struct PhysicalPixelsScope : IDisposable
{
    private readonly nint _previous;

    private PhysicalPixelsScope(nint previous) => _previous = previous;

    public static PhysicalPixelsScope Enter() => new(User32.SetThreadDpiAwarenessContext(User32.PerMonitorAwareV2));

    public void Dispose()
    {
        if (_previous != 0)
        {
            User32.SetThreadDpiAwarenessContext(_previous);
        }
    }
}
