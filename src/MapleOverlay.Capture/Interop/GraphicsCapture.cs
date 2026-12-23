namespace MapleOverlay.Capture.Interop;

/// <summary>
/// One Windows Graphics Capture session on one window: capture item, free-threaded frame pool and session.
/// Read-only: it receives the pictures Windows composes for the window and never touches the game process.
/// </summary>
internal sealed unsafe class GraphicsCaptureSession : IFrameQueue, IDisposable
{
    private const int PixelFormatB8G8R8A8 = 87;
    private const int BufferCount = 2;

    private nint _item;
    private nint _pool;
    private nint _session;

    // Not disposed: Windows may still be calling the handler while the session closes. It frees itself when collected.
    private readonly AutoResetEvent _arrived = new(false);
    private readonly FrameClock _clock;
    private long _arrivedToken;
    private bool _listening;

    private GraphicsCaptureSession(nint handle, FrameClock clock)
    {
        Handle = handle;
        _clock = clock;
    }

    /// <summary>The captured window.</summary>
    public nint Handle { get; }

    /// <summary>The size the frame pool was created for.</summary>
    public SizeInt32 PoolSize { get; private set; }

    /// <summary>True if this Windows version supports Windows Graphics Capture (Windows 10 1903+).</summary>
    public static bool IsSupported()
    {
        try
        {
            var statics = Combase.GetActivationFactory(
                "Windows.Graphics.Capture.GraphicsCaptureSession", Iids.IGraphicsCaptureSessionStatics);
            try
            {
                byte supported;
                var hr = ((delegate* unmanaged<nint, byte*, int>)Com.Vtbl(statics)[Com.FirstInspectableMethod])(statics, &supported);
                return hr >= 0 && supported != 0;
            }
            finally
            {
                Com.Release(ref statics);
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Starts capturing a window. Throws if the window can't be captured.</summary>
    public static GraphicsCaptureSession Start(nint hwnd, D3D11Device device, FrameClock clock)
    {
        var result = new GraphicsCaptureSession(hwnd, clock);
        try
        {
            result.StartCore(device);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Takes the oldest waiting frame (an IDirect3D11CaptureFrame the caller must <see cref="Discard"/>), or 0 if there
    /// is none.
    /// </summary>
    public nint TryTakeNext()
    {
        nint frame;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, nint*, int>)Com.Vtbl(_pool)[Com.FirstInspectableMethod + 1])(_pool, &frame),
            "IDirect3D11CaptureFramePool.TryGetNextFrame");
        return frame;
    }

    public void Discard(nint frame) => Com.CloseAndRelease(ref frame);

    public TimeSpan AgeOf(nint frame) => _clock.AgeOf(GetCaptureTime(frame));

    public void ResetArrival() => _arrived.Reset();

    public bool WaitForArrival(TimeSpan timeout) => _arrived.WaitOne(timeout);

    /// <summary>Re-creates the frame pool's buffers at a new size (after the window was resized).</summary>
    public void Recreate(D3D11Device device, SizeInt32 size)
    {
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, nint, int, int, SizeInt32, int>)Com.Vtbl(_pool)[Com.FirstInspectableMethod])(
                _pool, device.WinRTDevice, PixelFormatB8G8R8A8, BufferCount, size),
            "IDirect3D11CaptureFramePool.Recreate");
        PoolSize = size;
    }

    /// <summary>When Windows composed the frame: the performance counter, in 100 ns units.</summary>
    public static TimeSpan GetCaptureTime(nint frame)
    {
        long time;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, long*, int>)Com.Vtbl(frame)[Com.FirstInspectableMethod + 1])(frame, &time),
            "IDirect3D11CaptureFrame.get_SystemRelativeTime");
        return new TimeSpan(time);
    }

    /// <summary>The size of the window content in a frame.</summary>
    public static SizeInt32 GetContentSize(nint frame)
    {
        SizeInt32 size;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, SizeInt32*, int>)Com.Vtbl(frame)[Com.FirstInspectableMethod + 2])(frame, &size),
            "IDirect3D11CaptureFrame.get_ContentSize");
        return size;
    }

    /// <summary>The frame's ID3D11Texture2D. The caller must release it.</summary>
    public static nint GetTexture(nint frame)
    {
        nint surface = 0, access = 0;
        try
        {
            Com.ThrowIfFailed(
                ((delegate* unmanaged<nint, nint*, int>)Com.Vtbl(frame)[Com.FirstInspectableMethod])(frame, &surface),
                "IDirect3D11CaptureFrame.get_Surface");
            access = Com.QueryInterface(surface, Iids.IDirect3DDxgiInterfaceAccess, "QueryInterface(IDirect3DDxgiInterfaceAccess)");
            var iid = Iids.ID3D11Texture2D;
            nint texture;
            Com.ThrowIfFailed(
                ((delegate* unmanaged<nint, Guid*, nint*, int>)Com.Vtbl(access)[3])(access, &iid, &texture),
                "IDirect3DDxgiInterfaceAccess.GetInterface");
            return texture;
        }
        finally
        {
            Com.Release(ref access);
            Com.Release(ref surface);
        }
    }

    public void Dispose()
    {
        if (_listening)
        {
            _listening = false;
            // FrameArrived's remove; a failure changes nothing, as the pool is closed next.
            ((delegate* unmanaged<nint, long, int>)Com.Vtbl(_pool)[Com.FirstInspectableMethod + 3])(_pool, _arrivedToken);
        }
        Com.CloseAndRelease(ref _session);
        Com.CloseAndRelease(ref _pool);
        Com.Release(ref _item);
    }

    private void StartCore(D3D11Device device)
    {
        var interop = Combase.GetActivationFactory(
            "Windows.Graphics.Capture.GraphicsCaptureItem", Iids.IGraphicsCaptureItemInterop);
        try
        {
            var iid = Iids.IGraphicsCaptureItem;
            nint item;
            Com.ThrowIfFailed(
                ((delegate* unmanaged<nint, nint, Guid*, nint*, int>)Com.Vtbl(interop)[3])(interop, Handle, &iid, &item),
                "IGraphicsCaptureItemInterop.CreateForWindow");
            _item = item;
        }
        finally
        {
            Com.Release(ref interop);
        }

        SizeInt32 size;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, SizeInt32*, int>)Com.Vtbl(_item)[Com.FirstInspectableMethod + 1])(_item, &size),
            "IGraphicsCaptureItem.get_Size");
        size = new SizeInt32(Math.Max(1, size.Width), Math.Max(1, size.Height));

        var poolStatics = Combase.GetActivationFactory(
            "Windows.Graphics.Capture.Direct3D11CaptureFramePool", Iids.IDirect3D11CaptureFramePoolStatics2);
        try
        {
            nint pool;
            Com.ThrowIfFailed(
                ((delegate* unmanaged<nint, nint, int, int, SizeInt32, nint*, int>)Com.Vtbl(poolStatics)[Com.FirstInspectableMethod])(
                    poolStatics, device.WinRTDevice, PixelFormatB8G8R8A8, BufferCount, size, &pool),
                "Direct3D11CaptureFramePool.CreateFreeThreaded");
            _pool = pool;
            PoolSize = size;
        }
        finally
        {
            Com.Release(ref poolStatics);
        }

        var handler = new FrameArrivedHandler(_arrived).ToCom();
        try
        {
            long token;
            Com.ThrowIfFailed(
                ((delegate* unmanaged<nint, nint, long*, int>)Com.Vtbl(_pool)[Com.FirstInspectableMethod + 2])(_pool, handler, &token),
                "IDirect3D11CaptureFramePool.add_FrameArrived");
            _arrivedToken = token;
            _listening = true;
        }
        finally
        {
            Com.Release(ref handler); // the pool holds its own reference
        }

        nint session;
        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, nint, nint*, int>)Com.Vtbl(_pool)[Com.FirstInspectableMethod + 4])(_pool, _item, &session),
            "IDirect3D11CaptureFramePool.CreateCaptureSession");
        _session = session;

        // Optional extras; older Windows versions lack them, which is fine.
        SetSessionFlag(Iids.IGraphicsCaptureSession2, false); // IsCursorCaptureEnabled: keep the mouse out of detection
        SetSessionFlag(Iids.IGraphicsCaptureSession3, false); // IsBorderRequired: hide the yellow border where allowed

        Com.ThrowIfFailed(
            ((delegate* unmanaged<nint, int>)Com.Vtbl(_session)[Com.FirstInspectableMethod])(_session),
            "GraphicsCaptureSession.StartCapture");
    }

    /// <summary>Calls the boolean setter (vtable slot 7: getter at 6, setter at 7) of an optional session interface.</summary>
    private void SetSessionFlag(Guid iid, bool value)
    {
        if (Com.QueryInterface(_session, iid, out var extra) < 0)
        {
            return;
        }
        try
        {
            ((delegate* unmanaged<nint, byte, int>)Com.Vtbl(extra)[Com.FirstInspectableMethod + 1])(extra, value ? (byte)1 : (byte)0);
        }
        finally
        {
            Com.Release(ref extra);
        }
    }
}
