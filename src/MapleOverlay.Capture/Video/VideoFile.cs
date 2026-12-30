using System.Runtime.InteropServices;
using MapleOverlay.Capture.Interop;

namespace MapleOverlay.Capture.Video;

/// <summary>A decoded picture of a video, as NV12: every pixel's brightness, then a blue and a red value for each 2 x 2 pixels.</summary>
/// <param name="data">Only valid during the call that hands it over.</param>
/// <param name="time">Its place in the video, from 0.</param>
/// <param name="isBt601">How its colours were made: by BT.601, or by BT.709.</param>
/// <param name="isFullRange">Whether brightness goes from 0 to 255 instead of 16 to 235.</param>
public readonly ref struct VideoPicture(
    ReadOnlySpan<byte> data, int stride, int rows, int left, int top, int width, int height, TimeSpan time, bool isBt601, bool isFullRange)
{
    public ReadOnlySpan<byte> Data { get; } = data;

    /// <summary>Bytes from one row to the next, for both parts.</summary>
    public int Stride { get; } = stride;

    /// <summary>Rows of brightness before the colours start; can be more than are shown (1088 for 1080).</summary>
    public int Rows { get; } = rows;

    /// <summary>Where the part that is shown starts; even.</summary>
    public int Left { get; } = left;

    public int Top { get; } = top;

    public int Width { get; } = width;

    public int Height { get; } = height;

    public TimeSpan Time { get; } = time;

    public bool IsBt601 { get; } = isBt601;

    public bool IsFullRange { get; } = isFullRange;
}

/// <summary>What is done with a picture; false stops the reading.</summary>
public delegate bool OnPicture(VideoPicture picture);

/// <summary>A video whose pictures can be gone through. Replaced by a fake in tests.</summary>
public interface IVideoSource
{
    /// <summary>The size it is shown at.</summary>
    int Width { get; }

    int Height { get; }

    /// <summary>How long it is; null if the file doesn't say.</summary>
    TimeSpan? Duration { get; }

    /// <summary>
    /// Hands over pictures from here to the end, at most <paramref name="perSecond"/> of each second. The next call goes on
    /// where this one stopped.
    /// </summary>
    /// <exception cref="VideoException">The rest can't be decoded.</exception>
    void Read(OnPicture picture, double perSecond, CancellationToken cancel = default);

    /// <summary>Goes to the picture at or somewhat before a moment. False if the file doesn't allow it.</summary>
    bool GoTo(TimeSpan time);
}

/// <summary>Thrown when Windows can't open or decode a video. The message can be shown to the player.</summary>
public sealed class VideoException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Decodes a video file from start to end with Windows' own decoders (Media Foundation), as fast as they go and without
/// showing anything. One thread at a time, and not one that shows windows.
/// </summary>
public sealed unsafe class VideoFile : IVideoSource, IDisposable
{
    private const uint Version = 0x00020070; // MF_VERSION
    private nint _reader;
    private bool _started;
    private Format _format;

    private readonly record struct Format(int Stride, int Rows, int Left, int Top, int Width, int Height, bool IsBt601, bool IsFullRange);

    /// <exception cref="VideoException">The file can't be read, or no decoder for it is installed.</exception>
    public VideoFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        nint attributes = 0, type = 0;
        try
        {
            Com.ThrowIfFailed(MediaFoundation.MFStartup(Version, 0), "MFStartup");
            _started = true;
            Com.ThrowIfFailed(MediaFoundation.MFCreateAttributes(&attributes, 1), "MFCreateAttributes");
            // For what isn't decoded to NV12 as it is, such as 10-bit video.
            Com.ThrowIfFailed(MediaFoundation.SetUInt32(attributes, MediaFoundation.AdvancedVideoProcessing, 1), "Allowing conversion");
            nint reader = 0;
            Com.ThrowIfFailed(MediaFoundation.MFCreateSourceReaderFromURL(path, attributes, &reader), "Opening the video");
            _reader = reader;
            Com.ThrowIfFailed(MediaFoundation.SelectStream(_reader, MediaFoundation.AllStreams, false), "Leaving the sound out");
            Com.ThrowIfFailed(MediaFoundation.SelectStream(_reader, MediaFoundation.FirstVideoStream, true), "Finding the picture");
            Com.ThrowIfFailed(MediaFoundation.MFCreateMediaType(&type), "MFCreateMediaType");
            Com.ThrowIfFailed(MediaFoundation.SetGuid(type, MediaFoundation.MajorType, MediaFoundation.Video), "Choosing video");
            Com.ThrowIfFailed(MediaFoundation.SetGuid(type, MediaFoundation.Subtype, MediaFoundation.Nv12), "Choosing NV12");
            Com.ThrowIfFailed(MediaFoundation.SetCurrentType(_reader, MediaFoundation.FirstVideoStream, type), "Finding a decoder");
            _format = ReadFormat();
            Duration = MediaFoundation.DurationOf(_reader) is { } ticks and > 0 ? TimeSpan.FromTicks(ticks) : null;
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException)
        {
            Dispose();
            throw new VideoException(
                ex is COMException ? "Windows can't play this video. Its file may be damaged or still being written, or its codec isn't installed (HEVC and AV1 come from the Microsoft Store)."
                    : "This edition of Windows has no video decoders. Install its Media Feature Pack.", ex);
        }
        finally
        {
            Com.Release(ref type);
            Com.Release(ref attributes);
        }
    }

    public int Width => _format.Width;

    public int Height => _format.Height;

    public TimeSpan? Duration { get; }

    public void Read(OnPicture picture, double perSecond, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ObjectDisposedException.ThrowIf(_reader == 0, this);
        var pace = new FramePace(perSecond);
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                uint flags;
                long ticks;
                nint sample = 0;
                Com.ThrowIfFailed(MediaFoundation.ReadSample(_reader, MediaFoundation.FirstVideoStream, &flags, &ticks, &sample), "Reading the video");
                try
                {
                    if ((flags & MediaFoundation.ReadError) != 0)
                    {
                        throw new COMException("The decoder gave up.");
                    }
                    if ((flags & MediaFoundation.TypeChanged) != 0)
                    {
                        _format = ReadFormat();
                    }
                    var time = TimeSpan.FromTicks(ticks);
                    if (sample != 0 && pace.Takes(time) && !Hand(sample, time, picture))
                    {
                        return;
                    }
                    if ((flags & MediaFoundation.EndOfStream) != 0)
                    {
                        return;
                    }
                }
                finally
                {
                    Com.Release(ref sample);
                }
            }
        }
        catch (COMException ex)
        {
            throw new VideoException("The video can't be read any further: " + ex.Message, ex);
        }
    }

    public bool GoTo(TimeSpan time)
    {
        ObjectDisposedException.ThrowIf(_reader == 0, this);
        return MediaFoundation.SetPosition(_reader, Math.Max(0, time.Ticks)) >= 0;
    }

    private bool Hand(nint sample, TimeSpan time, OnPicture picture)
    {
        nint buffer = 0;
        try
        {
            Com.ThrowIfFailed(MediaFoundation.ConvertToContiguousBuffer(sample, &buffer), "Getting the picture");
            byte* bytes;
            uint length;
            Com.ThrowIfFailed(MediaFoundation.Lock(buffer, &bytes, &length), "Reading the picture");
            try
            {
                var f = _format;
                if (length < (long)f.Stride * f.Rows * 3 / 2)
                {
                    throw new COMException($"A picture has {length} bytes, too few for {f.Stride} x {f.Rows}.");
                }
                return picture(new VideoPicture(new ReadOnlySpan<byte>(bytes, (int)length), f.Stride, f.Rows, f.Left, f.Top, f.Width, f.Height, time, f.IsBt601, f.IsFullRange));
            }
            finally
            {
                MediaFoundation.Unlock(buffer);
            }
        }
        finally
        {
            Com.Release(ref buffer);
        }
    }

    private Format ReadFormat()
    {
        nint type = 0;
        try
        {
            Com.ThrowIfFailed(MediaFoundation.GetCurrentType(_reader, MediaFoundation.FirstVideoStream, &type), "Reading the video's format");
            if (!MediaFoundation.TryGetUInt64(type, MediaFoundation.FrameSize, out var size) || size == 0)
            {
                throw new COMException("The video has no size.");
            }
            var (width, rows) = ((int)(size >> 32), (int)(size & 0xFFFFFFFF));
            var stride = MediaFoundation.TryGetUInt32(type, MediaFoundation.DefaultStride, out var given) && (int)given >= width ? (int)given : width;
            var (left, top, shownWidth, shownHeight) = (0, 0, width, rows);
            if (MediaFoundation.TryGetBlob<MediaFoundation.VideoArea>(type, MediaFoundation.DisplayAperture, out var area)
                && area is { X: >= 0, Y: >= 0, Width: > 0, Height: > 0 } && area.X + area.Width <= width && area.Y + area.Height <= rows)
            {
                (left, top, shownWidth, shownHeight) = (area.X & ~1, area.Y & ~1, area.Width, area.Height);
            }
            const uint Bt601 = 2, FullRange = 1;
            var isBt601 = MediaFoundation.TryGetUInt32(type, MediaFoundation.YuvMatrix, out var matrix) ? matrix == Bt601 : shownHeight < 720;
            var isFull = MediaFoundation.TryGetUInt32(type, MediaFoundation.NominalRange, out var range) && range == FullRange;
            return new Format(stride, rows, left, top, shownWidth, shownHeight, isBt601, isFull);
        }
        finally
        {
            Com.Release(ref type);
        }
    }

    public void Dispose()
    {
        Com.Release(ref _reader);
        if (_started)
        {
            _started = false;
            _ = MediaFoundation.MFShutdown();
        }
    }
}

/// <summary>Picks the pictures to look at out of a video with more of them, evenly.</summary>
internal sealed class FramePace(double perSecond)
{
    private readonly TimeSpan _step = TimeSpan.FromSeconds(1 / perSecond);
    private TimeSpan? _next;

    public bool Takes(TimeSpan time)
    {
        // Times are rounded and a 30 fps video's don't fall on a 15 fps grid: one just before its turn is taken.
        var early = _step / 8;
        if (_next is { } next && time < next - early && time > next - (2 * _step))
        {
            return false;
        }
        _next = _next is { } due && time - due < _step && time >= due - early ? due + _step : time + _step;
        return true;
    }
}
