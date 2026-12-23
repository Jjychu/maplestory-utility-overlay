using System.Diagnostics;
using MapleOverlay.Capture.Interop;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Diagnostics;

namespace MapleOverlay.Capture;

/// <summary>
/// Captures the game window's client area with Windows Graphics Capture. Follows the window reported by an
/// <see cref="IGameWindowTracker"/>: starts a capture session when the game appears, restarts it when the game
/// restarts (new window), returns no frames while minimized or missing, and adapts when the window resizes.
/// </summary>
/// <remarks>
/// Screen-reading only: it receives the image Windows composes for the window; it never reads game memory,
/// injects anything or sends input. Use it from one thread (the <see cref="CaptureService"/> thread).
/// </remarks>
public sealed class WindowsGraphicsCaptureSource : ISuspendableFrameSource, IRegionFrameSource, IPacedFrameSource
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    [ThreadStatic]
    private static bool t_initialized;

    private readonly IGameWindowTracker _tracker;
    private readonly IWindowSystem _windows;
    private readonly FrameClock _clock;
    private readonly FreshFrameReader _reader = new(TimeProvider.System);
    private readonly Func<GameArea?> _gameArea;
    private D3D11Device? _device;
    private GraphicsCaptureSession? _session;
    private byte[] _buffer = [];
    private IReadOnlyList<ClientRect>? _regions;
    private IReadOnlyList<ClientRect>? _bufferRegions; // what _buffer holds valid pixels for; null: all of it
    private ReadLayout? _layout;
    private IReadOnlyList<ClientRect>? _layoutRegions;
    private long _retryAfter;
    private bool _disposed;

    public WindowsGraphicsCaptureSource(IGameWindowTracker tracker, IWindowSystem windows, IClock clock, Func<GameArea?>? gameArea = null)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(clock);
        _tracker = tracker;
        _windows = windows;
        _clock = new FrameClock(clock, FrameClock.PerformanceCounterNow);
        _gameArea = gameArea ?? (() => null);
    }

    /// <summary>True if this version of Windows supports Windows Graphics Capture (Windows 10 1903 or later).</summary>
    public static bool IsSupported()
    {
        EnsureThreadInitialized();
        return GraphicsCaptureSession.IsSupported();
    }

    /// <summary>The window currently being captured, or 0.</summary>
    public nint CapturedWindow => _session?.Handle ?? 0;

    public void Suspend() => CloseSession();

    /// <inheritdoc />
    public void SetRegions(IReadOnlyList<ClientRect>? regions) => Volatile.Write(ref _regions, regions);

    public CapturedFrame? TryGetFrame() => TryGetFrame(behind: false, out _);

    /// <inheritdoc />
    public CapturedFrame? TryGetFrame(bool behind, out TimeSpan waited)
    {
        waited = TimeSpan.Zero;
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureThreadInitialized();

        if (_tracker.Current is not { } window)
        {
            CloseSession(); // game closed: let go of the old window
            return null;
        }
        if (window.IsMinimized)
        {
            return null; // keep the session; frames resume when the window is restored
        }

        try
        {
            if (_session?.Handle != window.Handle)
            {
                CloseSession();
                if (Stopwatch.GetTimestamp() < _retryAfter)
                {
                    return null;
                }
                _device ??= D3D11Device.Create();
                _session = GraphicsCaptureSession.Start(window.Handle, _device, _clock);
            }

            return ReadFreshFrame(_session, _device!, behind, out waited);
        }
        catch
        {
            // Window vanished mid-call, device lost, capture refused...: start over after a short pause.
            CloseSession();
            _device?.Dispose();
            _device = null;
            _retryAfter = Stopwatch.GetTimestamp() + (long)(RetryDelay.TotalSeconds * Stopwatch.Frequency);
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        CloseSession();
        _device?.Dispose();
        _device = null;
    }

    private CapturedFrame? ReadFreshFrame(GraphicsCaptureSession session, D3D11Device device, bool behind, out TimeSpan waited)
    {
        var takeStart = Stopwatch.GetTimestamp();
        var frame = _reader.Take(session, behind, out waited);
        PerfProbe.Record("grab.latest-frame", (Stopwatch.GetElapsedTime(takeStart) - waited).Ticks);
        PerfProbe.Record("grab.wait", waited.Ticks);
        if (frame == 0)
        {
            return null;
        }

        nint texture = 0;
        try
        {
            var size = GraphicsCaptureSession.GetContentSize(frame);
            if (size.Width != session.PoolSize.Width || size.Height != session.PoolSize.Height)
            {
                // The window was resized: this frame is cropped or padded, so resize the pool and wait for the next.
                session.Recreate(device, size);
                return null;
            }

            var boundsStart = PerfProbe.Start();
            var visible = _windows.GetVisibleBounds(session.Handle);
            var client = _windows.GetClientBounds(session.Handle);
            PerfProbe.Stop("grab.window-bounds", boundsStart);
            if (visible is null || client is null)
            {
                return null;
            }
            // The scene alone when the window is bigger than it (expanded UI), else the whole client area.
            var scene = GameAreaBounds.Within(client.Value, _gameArea());
            var region = CaptureGeometry.ClientAreaInCapture(visible.Value, scene, size.Width, size.Height);
            if (region.IsEmpty)
            {
                return null;
            }

            var readStart = PerfProbe.Start();
            texture = GraphicsCaptureSession.GetTexture(frame);
            var regions = Volatile.Read(ref _regions);
            var stride = region.Width * CapturedFrame.BytesPerPixel;
            if (regions is null)
            {
                device.ReadRegion(texture, region, ref _buffer);
                _bufferRegions = null;
            }
            else
            {
                // Only the asked-for rectangles: the buffer is the whole client area (so every coordinate stays the
                // client's), but just those rows are copied over from the GPU. A new list starts from a clean buffer, so
                // nothing from the old rectangles lingers outside the new ones.
                var needed = stride * region.Height;
                if (_buffer.Length != needed)
                {
                    _buffer = new byte[needed];
                }
                else if (!ReferenceEquals(_bufferRegions, regions))
                {
                    Array.Clear(_buffer);
                }
                _bufferRegions = regions;
                if (!ReferenceEquals(_layoutRegions, regions))
                {
                    _layout = ReadRegions.Pack(regions);
                    _layoutRegions = regions;
                }
                device.ReadRegions(texture, region, _layout!, _buffer, stride);
            }
            PerfProbe.Stop("grab.readback", readStart);
            return new CapturedFrame(region.Width, region.Height, stride, _buffer, _clock.Stamp(GraphicsCaptureSession.GetCaptureTime(frame)), regions);
        }
        finally
        {
            Com.Release(ref texture);
            session.Discard(frame);
        }
    }

    private void CloseSession()
    {
        _session?.Dispose();
        _session = null;
    }

    private static void EnsureThreadInitialized()
    {
        if (!t_initialized)
        {
            // S_OK, S_FALSE (already MTA) and RPC_E_CHANGED_MODE (an STA thread) all leave WinRT usable.
            Combase.RoInitialize(Combase.RoInitMultithreaded);
            t_initialized = true;
        }
    }
}
