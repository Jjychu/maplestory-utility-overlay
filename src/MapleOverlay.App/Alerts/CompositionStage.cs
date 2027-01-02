using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Windows.Graphics.DirectX;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// What the glows drawn by Windows (<see cref="CompositionGlowWindow"/>) share on the UI thread: the compositor, and a
/// graphics device that takes their pictures. Made with the first such glow and kept, since making it takes long. If
/// the graphics device is lost (a driver update or crash), <see cref="Drop"/> it and ask for <see cref="Current"/> again.
/// </summary>
internal sealed class CompositionStage : IDisposable
{
    [ThreadStatic]
    private static CompositionStage? _current;

    // A thread has at most one, for as long as it lives; the compositor needs it.
    [ThreadStatic]
    private static object? _queue;

    private readonly CompositionGraphicsDevice _graphics;
    private readonly IntPtr _context;
    private readonly UpdateSubresource _update;

    private CompositionStage()
    {
        if (DispatcherQueue.GetForCurrentThread() is null)
        {
            var options = new QueueOptions { Size = Marshal.SizeOf<QueueOptions>(), ThreadType = CurrentThread, Apartment = 0 };
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out var controller));
            _queue = MarshalInspectable<DispatcherQueueController>.FromAbi(controller);
            Marshal.Release(controller);
        }
        Compositor = new Compositor();
        var hr = D3D11CreateDevice(IntPtr.Zero, Hardware, IntPtr.Zero, BgraSupport, IntPtr.Zero, 0, SdkVersion, out var device, IntPtr.Zero, out _context);
        if (hr < 0)
        {
            hr = D3D11CreateDevice(IntPtr.Zero, Software, IntPtr.Zero, BgraSupport, IntPtr.Zero, 0, SdkVersion, out device, IntPtr.Zero, out _context);
        }
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            Marshal.ThrowExceptionForHR(As<ICompositorInterop>(Compositor).CreateGraphicsDevice(device, out var graphics));
            _graphics = MarshalInspectable<CompositionGraphicsDevice>.FromAbi(graphics);
            Marshal.Release(graphics);
        }
        finally
        {
            Marshal.Release(device); // the graphics device and the context hold on to it
        }
        var table = Marshal.ReadIntPtr(_context);
        _update = Marshal.GetDelegateForFunctionPointer<UpdateSubresource>(Marshal.ReadIntPtr(table, UpdateSubresourceSlot * IntPtr.Size));
    }

    /// <summary>The UI thread's stage, made if there is none. Throws if Windows can't make one.</summary>
    public static CompositionStage Current => _current ??= new CompositionStage();

    /// <summary>Lets go of the stage, so the next glow makes a new one.</summary>
    public static void Drop()
    {
        var old = _current;
        _current = null;
        old?.Dispose();
    }

    public Compositor Compositor { get; }

    /// <summary>What <paramref name="window"/> shows is the tree of visuals set as the target's root.</summary>
    public DesktopWindowTarget TargetFor(IntPtr window)
    {
        Marshal.ThrowExceptionForHR(As<ICompositorDesktopInterop>(Compositor).CreateDesktopWindowTarget(window, true, out var target));
        try
        {
            return MarshalInspectable<DesktopWindowTarget>.FromAbi(target);
        }
        finally
        {
            Marshal.Release(target);
        }
    }

    /// <summary>Hands <paramref name="picture"/> (Pbgra32) to the graphics card, pixel for pixel.</summary>
    public CompositionDrawingSurface Upload(BitmapSource picture)
    {
        var (width, height, stride) = (picture.PixelWidth, picture.PixelHeight, picture.PixelWidth * 4);
        var surface = _graphics.CreateDrawingSurface(
            new Windows.Foundation.Size(width, height), DirectXPixelFormat.B8G8R8A8UIntNormalized, DirectXAlphaMode.Premultiplied);
        var pixels = new byte[stride * height];
        picture.CopyPixels(pixels, stride, 0);
        try
        {
            var drawing = As<ICompositionDrawingSurfaceInterop>(surface);
            var texture2D = Texture2D;
            Marshal.ThrowExceptionForHR(drawing.BeginDraw(IntPtr.Zero, ref texture2D, out var texture, out var at));
            try
            {
                // The surface is a part of a bigger texture that Windows shares out.
                var box = new Box { Left = at.X, Top = at.Y, Right = at.X + width, Bottom = at.Y + height, Back = 1 };
                _update(_context, texture, 0, ref box, pixels, stride, 0);
            }
            finally
            {
                Marshal.Release(texture);
                Marshal.ThrowExceptionForHR(drawing.EndDraw());
            }
            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _graphics.Dispose();
        Marshal.Release(_context);
        Compositor.Dispose();
    }

    private static T As<T>(object winrt) where T : class
    {
        var id = typeof(T).GUID;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((IWinRTObject)winrt).NativeObject.ThisPtr, ref id, out var found));
        try
        {
            return (T)Marshal.GetObjectForIUnknown(found);
        }
        finally
        {
            Marshal.Release(found);
        }
    }

    private const int CurrentThread = 2;
    private const int Hardware = 1, Software = 5;
    private const uint BgraSupport = 0x20, SdkVersion = 7;
    private const int UpdateSubresourceSlot = 48; // in ID3D11DeviceContext
    private static readonly Guid Texture2D = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

    [StructLayout(LayoutKind.Sequential)]
    private struct QueueOptions
    {
        public int Size, ThreadType, Apartment;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left, Top, Front, Right, Bottom, Back;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Offset
    {
        public int X, Y;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void UpdateSubresource(IntPtr context, IntPtr resource, uint part, ref Box box, byte[] pixels, int rowPitch, int depthPitch);

    [ComImport, Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositorInterop
    {
        [PreserveSig] int CreateCompositionSurfaceForHandle(IntPtr swapChain, out IntPtr surface);

        [PreserveSig] int CreateCompositionSurfaceForSwapChain(IntPtr swapChain, out IntPtr surface);

        [PreserveSig] int CreateGraphicsDevice(IntPtr renderingDevice, out IntPtr graphics);
    }

    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositorDesktopInterop
    {
        [PreserveSig] int CreateDesktopWindowTarget(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
    }

    [ComImport, Guid("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositionDrawingSurfaceInterop
    {
        [PreserveSig] int BeginDraw(IntPtr part, ref Guid wanted, out IntPtr drawing, out Offset at);

        [PreserveSig] int EndDraw();
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(QueueOptions options, out IntPtr controller);

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(
        IntPtr adapter, int driver, IntPtr software, uint flags, IntPtr levels, uint levelCount, uint sdk, out IntPtr device, IntPtr level, out IntPtr context);
}
