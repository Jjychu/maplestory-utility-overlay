using System.Diagnostics;
using System.Runtime.InteropServices;
using MapleOverlay.Capture.Interop;

namespace MapleOverlay.Capture;

/// <summary>The real <see cref="IWindowSystem"/>, backed by user32 and dwmapi. Read-only queries only.</summary>
public sealed unsafe class Win32WindowSystem : IWindowSystem
{
    public IReadOnlyList<nint> GetTopLevelWindows()
    {
        var handles = new List<nint>();
        var gc = GCHandle.Alloc(handles);
        try
        {
            User32.EnumWindows(&CollectWindow, GCHandle.ToIntPtr(gc));
        }
        finally
        {
            gc.Free();
        }
        return handles;
    }

    public bool IsWindow(nint handle) => User32.IsWindow(handle);

    public bool IsVisible(nint handle) => User32.IsWindowVisible(handle);

    public bool IsMinimized(nint handle) => User32.IsIconic(handle);

    public string GetClassName(nint handle)
    {
        const int max = 256;
        var buffer = stackalloc char[max];
        var length = User32.GetClassName(handle, buffer, max);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    public int GetProcessId(nint handle)
    {
        User32.GetWindowThreadProcessId(handle, out var processId);
        return (int)processId;
    }

    public string? GetProcessName(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // exited, or not readable
        }
    }

    public PixelRect? GetClientBounds(nint handle)
    {
        using var _ = PhysicalPixelsScope.Enter();
        if (!User32.GetClientRect(handle, out var client))
        {
            return null;
        }
        var origin = new Win32Point();
        if (!User32.ClientToScreen(handle, ref origin))
        {
            return null;
        }
        return new PixelRect(origin.X, origin.Y, client.Right - client.Left, client.Bottom - client.Top);
    }

    public PixelRect? GetVisibleBounds(nint handle)
    {
        using var _ = PhysicalPixelsScope.Enter();
        if (DwmApi.DwmGetWindowAttribute(handle, DwmApi.DwmwaExtendedFrameBounds, out var rect, sizeof(Win32Rect)) == 0)
        {
            return rect.ToPixelRect();
        }
        return User32.GetWindowRect(handle, out rect) ? rect.ToPixelRect() : null;
    }

    [UnmanagedCallersOnly]
    private static int CollectWindow(nint handle, nint state)
    {
        var handles = (List<nint>)GCHandle.FromIntPtr(state).Target!;
        handles.Add(handle);
        return 1; // keep enumerating
    }
}
