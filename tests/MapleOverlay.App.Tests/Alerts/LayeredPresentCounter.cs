using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>
/// Counts how often WPF hands Windows a new picture of a see-through window, and how many pixels of it changed. WPF
/// doesn't tell, and its cost is that number of pixels. It works on this test process alone: WPF's graphics library keeps
/// the address of <c>UpdateLayeredWindowIndirect</c> in its own data, which is pointed at a function here that counts
/// and passes the call on.
/// </summary>
internal static unsafe class LayeredPresentCounter
{
    private static delegate* unmanaged<IntPtr, byte*, int> _original;
    private static long _count, _pixels;

    public static long Count => Interlocked.Read(ref _count);

    public static long Pixels => Interlocked.Read(ref _pixels);

    /// <summary>Starts counting; false when WPF's data doesn't hold the address (another version, or no window shown yet).</summary>
    public static bool TryStart()
    {
        if (_original != null)
        {
            return true;
        }
        var library = GetModuleHandle("wpfgfx_cor3.dll");
        var target = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "UpdateLayeredWindowIndirect");
        if (library == IntPtr.Zero)
        {
            return false;
        }
        var module = (byte*)library;
        var header = module + *(int*)(module + 0x3c);
        var sections = *(ushort*)(header + 6);
        var section = header + 24 + *(ushort*)(header + 20);
        for (var i = 0; i < sections; i++, section += 40)
        {
            if (!new ReadOnlySpan<byte>(section, 5).SequenceEqual(".data"u8))
            {
                continue;
            }
            var data = (IntPtr*)(module + *(uint*)(section + 12));
            for (var k = 0; k < *(uint*)(section + 8) / sizeof(IntPtr); k++)
            {
                if (data[k] == target)
                {
                    _original = (delegate* unmanaged<IntPtr, byte*, int>)target;
                    data[k] = (IntPtr)(delegate* unmanaged<IntPtr, byte*, int>)&Counted;
                    return true;
                }
            }
        }
        return false;
    }

    [UnmanagedCallersOnly]
    private static int Counted(IntPtr window, byte* info)
    {
        // UPDATELAYEREDWINDOWINFO on 64-bit: the size is at 24 and the changed box (null: all of it) at 72.
        var size = *(int**)(info + 24);
        var changed = *(int**)(info + 72);
        Interlocked.Increment(ref _count);
        Interlocked.Add(ref _pixels, changed != null ? (long)(changed[2] - changed[0]) * (changed[3] - changed[1]) : size != null ? (long)size[0] * size[1] : 0);
        return _original(window, info);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);
}
