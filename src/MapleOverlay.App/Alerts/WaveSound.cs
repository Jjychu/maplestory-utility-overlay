using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// One generated sound (<see cref="DefaultSound"/>) played from memory through a waveOut stream of its own, so
/// Windows mixes it with whatever else is playing. <c>SoundPlayer</c> can't do that: it plays through PlaySound,
/// which plays one sound per process, so a countdown tick cut off an alert. The stream is opened on the thread
/// pool (it takes about 10 ms, more the first time) and closes by itself shortly after the sound ends;
/// <see cref="Dispose"/> stops it at once.
/// </summary>
internal sealed class WaveSound : IDisposable
{
    /// <summary>The header <see cref="DefaultSound"/> writes: the 16 bytes of format start here, the samples at <see cref="DataOffset"/>.</summary>
    private const int FormatOffset = 20;
    private const int DataOffset = 44;

    /// <summary>How long after the sound's length the stream is closed, so the device has played it out.</summary>
    private static readonly TimeSpan CloseMargin = TimeSpan.FromMilliseconds(500);

    private const uint WaveMapper = 0xFFFFFFFF;

    private readonly object _gate = new();
    private IntPtr _device;
    private IntPtr _wav;
    private IntPtr _header;
    private Timer? _close;
    private bool _stopped;

    private WaveSound()
    {
    }

    /// <summary>Starts playing <paramref name="wav"/> and returns at once; a device that refuses it is logged.</summary>
    public static WaveSound Play(byte[] wav)
    {
        var sound = new WaveSound();
        sound.Started = Task.Run(() => sound.Start(wav));
        return sound;
    }

    /// <summary>Done once the sound is playing, or won't (refused, or stopped before it began).</summary>
    internal Task Started { get; private set; } = Task.CompletedTask;

    /// <summary>The sound has been stopped or has finished, and its stream is closed.</summary>
    internal bool IsClosed
    {
        get
        {
            lock (_gate)
            {
                return _device == IntPtr.Zero;
            }
        }
    }

    private void Start(byte[] wav)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }
            try
            {
                Open(wav);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Alert sound failed: {ex.Message}");
                Close();
            }
        }
    }

    private void Open(byte[] wav)
    {
        _wav = Marshal.AllocHGlobal(wav.Length);
        Marshal.Copy(wav, 0, _wav, wav.Length);
        Check(waveOutOpen(out _device, WaveMapper, _wav + FormatOffset, IntPtr.Zero, IntPtr.Zero, 0));
        var header = new WaveHeader { Data = _wav + DataOffset, BufferLength = (uint)(wav.Length - DataOffset) };
        _header = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHeader>());
        Marshal.StructureToPtr(header, _header, false);
        Check(waveOutPrepareHeader(_device, _header, Marshal.SizeOf<WaveHeader>()));
        Check(waveOutWrite(_device, _header, Marshal.SizeOf<WaveHeader>()));
        var bytesPerSecond = Marshal.ReadInt32(_wav, FormatOffset + 8);
        var length = TimeSpan.FromSeconds((double)header.BufferLength / bytesPerSecond);
        _close = new Timer(_ => Dispose(), null, length + CloseMargin, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _stopped = true;
            Close();
        }
    }

    private void Close()
    {
        _close?.Dispose();
        _close = null;
        if (_device != IntPtr.Zero)
        {
            // Reset hands the buffer back, which it must be before it can be unprepared and freed.
            Report(waveOutReset(_device));
            if (_header != IntPtr.Zero)
            {
                Report(waveOutUnprepareHeader(_device, _header, Marshal.SizeOf<WaveHeader>()));
            }
            Report(waveOutClose(_device));
            _device = IntPtr.Zero;
        }
        Marshal.FreeHGlobal(_header);
        Marshal.FreeHGlobal(_wav);
        _header = _wav = IntPtr.Zero;
    }

    private static void Check(int result)
    {
        if (result != 0)
        {
            throw new InvalidOperationException($"The sound device refused the sound (waveOut error {result}).");
        }
    }

    private static void Report(int result)
    {
        if (result != 0)
        {
            Trace.TraceWarning($"Closing a sound failed (waveOut error {result}).");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public uint BufferLength;
        public uint BytesRecorded;
        public IntPtr User;
        public uint Flags;
        public uint Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveOutOpen(out IntPtr device, uint id, IntPtr format, IntPtr callback, IntPtr instance, uint flags);

    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr device);
}
