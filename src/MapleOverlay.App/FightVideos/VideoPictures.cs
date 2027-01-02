using System.Buffers;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision;

namespace MapleOverlay.App.FightVideos;

/// <summary>A picture of a video, at the size the game was played at.</summary>
/// <param name="Time">Its own place in the video.</param>
internal sealed record VideoFrame(TimeSpan Time, TemplateImage Image);

/// <summary>
/// Shows a video picture by picture. Going to a place in a video means decoding all from the last whole picture before it,
/// which can be seconds away, so the file stays open and the pictures around the moment asked for last are kept in memory
/// (as JPEG, which is far finer than the video's own compression): those come at once. It can also play, without sound.
/// </summary>
/// <param name="open">Opens the video; called on a thread of its own, which is the only one that uses it.</param>
/// <param name="section">Where to look whether the recorder enlarged the game.</param>
internal sealed class VideoPictures(Func<IVideoSource> open, VideoSection section, string uiScale) : IDisposable
{
    /// <summary>How far to each side of the moment asked for the pictures are kept ready.</summary>
    public static readonly TimeSpan Around = TimeSpan.FromSeconds(1.5);

    private static readonly TimeSpan Kept = Around + TimeSpan.FromSeconds(0.5), Ahead = TimeSpan.FromSeconds(0.1), AheadOfEnd = TimeSpan.FromSeconds(5), Near = TimeSpan.FromSeconds(0.75),
        FarOff = TimeSpan.FromSeconds(0.25), ShownEvery = TimeSpan.FromSeconds(1 / 31.0), Late = TimeSpan.FromMilliseconds(60);

    private const int Quality = 95;
    private const double PerSecond = 120; // every picture of a video with up to as many

    private readonly object _gate = new();
    private readonly object _restoring = new();
    private readonly SortedList<TimeSpan, Task<Packed>> _frames = [];
    private readonly SemaphoreSlim _room = new(3); // pictures being packed at once
    private TimeSpan _from, _to; // of what is in _frames without a gap
    private bool _ends; // _to is the video's last picture
    private TimeSpan? _readTo; // the last picture the reader gave
    private TimeSpan _target;
    private TaskCompletionSource? _waiting;
    private TaskCompletionSource<TimeSpan?>? _stopping;
    private TimeSpan? _playFrom;
    private RecorderEnlargement? _enlarged;
    private Exception? _failed;
    private bool _started, _closed;

    /// <summary>A picture on the way to one that takes longer to reach. Raised on another thread.</summary>
    public event Action<VideoFrame>? OnTheWay;

    /// <summary>A picture while playing, whose pixels are only valid during the call. Raised on another thread, which waits for it.</summary>
    public event Action<TimeSpan, PixelSize, byte[]>? Played;

    /// <summary>It played to the end. Raised on another thread.</summary>
    public event Action? Ended;

    /// <summary>The picture shown at a moment: the last one up to it; null if there is none. Stops playing.</summary>
    /// <param name="cancel">Ends the wait for a picture that isn't there yet.</param>
    /// <exception cref="VideoException">The file can't be read.</exception>
    public async Task<VideoFrame?> FrameAsync(TimeSpan at, CancellationToken cancel = default)
    {
        Task? wait = null;
        lock (_gate)
        {
            (_target, _playFrom) = (at, null);
            Start();
            if (!Holds(at))
            {
                _waiting?.TrySetCanceled(CancellationToken.None);
                _waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                wait = _waiting.Task;
            }
            Monitor.PulseAll(_gate);
        }
        if (wait is not null)
        {
            await wait.WaitAsync(cancel).ConfigureAwait(false);
        }
        KeyValuePair<TimeSpan, Task<Packed>> frame;
        lock (_gate)
        {
            if (_frames.Count == 0)
            {
                return null;
            }
            var index = Math.Max(0, IndexAt(at));
            frame = new(_frames.GetKeyAtIndex(index), _frames.GetValueAtIndex(index));
        }
        var packed = await frame.Value.ConfigureAwait(false);
        return new VideoFrame(frame.Key, await Task.Run(() => Unpack(packed), CancellationToken.None).ConfigureAwait(false));
    }

    /// <summary>The place of the picture after or before the one shown at a moment; null if it isn't known yet.</summary>
    public TimeSpan? Beside(TimeSpan at, int direction)
    {
        lock (_gate)
        {
            var index = Holds(at) ? Math.Max(0, IndexAt(at)) + direction : -1;
            return index >= 0 && index < _frames.Count && _frames.GetKeyAtIndex(index) is var time && time >= _from && time <= _to ? time : null;
        }
    }

    /// <summary>Plays from a moment until <see cref="StopAsync"/>, <see cref="FrameAsync"/> or the end.</summary>
    public void Play(TimeSpan from)
    {
        lock (_gate)
        {
            _waiting?.TrySetCanceled();
            (_waiting, _playFrom) = (null, from);
            Start();
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Stops playing; gives the place of the picture it stopped at, null if it wasn't playing any more.</summary>
    public Task<TimeSpan?> StopAsync()
    {
        lock (_gate)
        {
            if (_playFrom is null)
            {
                return Task.FromResult<TimeSpan?>(null);
            }
            _playFrom = null;
            _stopping = new TaskCompletionSource<TimeSpan?>(TaskCreationOptions.RunContinuationsAsynchronously);
            Monitor.PulseAll(_gate);
            return _stopping.Task;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            (_closed, _playFrom) = (true, null);
            _waiting?.TrySetCanceled();
            _stopping?.TrySetResult(null);
            _frames.Clear();
            Monitor.PulseAll(_gate);
        }
    }

    // ---- Under the lock

    private void Start()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (_failed is { } failed)
        {
            throw failed is VideoException ? new VideoException(failed.Message, failed) : new InvalidOperationException("The video couldn't be gone through.", failed);
        }
        if (!_started)
        {
            _started = true;
            new Thread(Work) { IsBackground = true, Name = "Video pictures" }.Start();
        }
    }

    private bool Holds(TimeSpan at) => _frames.Count > 0 && at >= _from && (at <= _to || _ends);

    // The last one up to a moment; -1 if all are later.
    private int IndexAt(TimeSpan at)
    {
        var (low, high) = (0, _frames.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = _frames.GetKeyAtIndex(middle) <= at ? (middle + 1, high) : (low, middle);
        }
        return low - 1;
    }

    private void Forget(Func<TimeSpan, bool> which)
    {
        foreach (var time in _frames.Keys.Where(which).ToList())
        {
            _frames.Remove(time);
        }
    }

    private void Trim()
    {
        Forget(t => t < _target - Kept || t > _target + Kept);
        if (_frames.Count > 0)
        {
            if (_frames.GetKeyAtIndex(0) > _from && _from < _target - Kept)
            {
                _from = _frames.GetKeyAtIndex(0);
            }
            if (_frames.GetKeyAtIndex(_frames.Count - 1) is var last && last < _to)
            {
                (_to, _ends) = (last, false);
            }
        }
    }

    // ---- On the video's own thread

    private enum Next
    {
        Jump,
        Forward,
        Back,
        Play,
    }

    private void Work()
    {
        IVideoSource? video = null;
        try
        {
            video = open();
            _enlarged = FightVideoReader.FindEnlargement(video, section, uiScale, CancellationToken.None);
            while (WhatNext() is { } next)
            {
                var hopeless = false;
                switch (next)
                {
                    case Next.Jump:
                        hopeless = !Jump(video);
                        break;
                    case Next.Forward:
                        Forward(video);
                        break;
                    case Next.Back:
                        Back(video);
                        break;
                    case Next.Play:
                        PlayOn(video);
                        break;
                }
                lock (_gate)
                {
                    if (Holds(_target) || hopeless)
                    {
                        _waiting?.TrySetResult();
                        _waiting = null;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            lock (_gate)
            {
                _failed = ex;
                _waiting?.TrySetException(ex);
                _stopping?.TrySetResult(null);
            }
        }
        finally
        {
            (video as IDisposable)?.Dispose();
        }
    }

    // Waits until there is something to do; null once closed.
    private Next? WhatNext()
    {
        lock (_gate)
        {
            while (!_closed)
            {
                if (_playFrom is null)
                {
                    _stopping?.TrySetResult(null); // stopped before it began
                    _stopping = null;
                }
                if (_playFrom is not null)
                {
                    return Next.Play;
                }
                if (_waiting is not null || _frames.Count > 0)
                {
                    if (!Holds(_target))
                    {
                        // A little further on is reached sooner by reading on.
                        return _frames.Count > 0 && _readTo == _to && _target > _to && _target - _to < Around ? Next.Forward : Next.Jump;
                    }
                    if (!_ends && _to - _target < Near)
                    {
                        return Next.Forward;
                    }
                    if (_from > TimeSpan.Zero && _target - _from < Near)
                    {
                        return Next.Back;
                    }
                }
                Monitor.Wait(_gate);
            }
            return null;
        }
    }

    // False if there is no picture to be had.
    private bool Jump(IVideoSource video)
    {
        foreach (var ahead in new[] { Ahead, AheadOfEnd })
        {
            TimeSpan target, from;
            lock (_gate)
            {
                target = _target;
                _frames.Clear();
                from = target > ahead ? target - ahead : TimeSpan.Zero;
                (_from, _to, _ends) = (from, from, false);
            }
            if (!video.GoTo(from))
            {
                _ = video.GoTo(TimeSpan.Zero);
            }
            var first = true;
            var whole = Gather(video, from, () => _target >= from && _target <= target + Around, time =>
            {
                var far = first && time < target - FarOff;
                first = false;
                return far;
            }, until: () => _target);
            if (!whole || _frames.Count > 0)
            {
                return true;
            }
        }
        return false; // the sound can go on after the last picture, but not for long
    }

    private void Forward(IVideoSource video)
    {
        var after = _to;
        if (_readTo != after && !video.GoTo(after))
        {
            _ = video.GoTo(TimeSpan.Zero);
        }
        Gather(video, after + TimeSpan.FromTicks(1), () => Holds(_target) || (_target > _to && _target - _to < Around), _ => false, until: () => _target + Around);
    }

    // Reads on, keeping what isn't before a moment, until a picture after another moment or while it is still wanted. True if
    // it came to the video's end.
    private bool Gather(IVideoSource video, TimeSpan from, Func<bool> isWanted, Func<TimeSpan, bool> isOnTheWay, Func<TimeSpan> until)
    {
        var stopped = false;
        video.Read(picture =>
        {
            _readTo = picture.Time;
            if (isOnTheWay(picture.Time))
            {
                var raw = Copy(picture);
                OnTheWay?.Invoke(new VideoFrame(picture.Time, ToImage(raw)));
                ArrayPool<byte>.Shared.Return(raw.Data);
            }
            var packed = picture.Time >= from ? Pack(Copy(picture)) : null;
            lock (_gate)
            {
                if (_closed || _playFrom is not null || !isWanted())
                {
                    stopped = true;
                    if (packed is not null && _frames.Count > 0)
                    {
                        Add(picture.Time, packed);
                    }
                    return false;
                }
                if (packed is null)
                {
                    return true;
                }
                Add(picture.Time, packed);
                if (_waiting is not null && Holds(_target))
                {
                    _waiting.TrySetResult();
                    _waiting = null;
                }
                return !(stopped = picture.Time > until());
            }
        }, PerSecond);
        lock (_gate)
        {
            _ends |= !stopped && _frames.Count > 0;
        }
        return !stopped;

        void Add(TimeSpan time, Task<Packed> packed)
        {
            _frames[time] = packed;
            _to = time;
            Trim();
        }
    }

    private void Back(IVideoSource video)
    {
        TimeSpan from, before;
        lock (_gate)
        {
            before = _from;
            from = _target > Around ? _target - Around : TimeSpan.Zero;
        }
        if (!video.GoTo(from))
        {
            _ = video.GoTo(TimeSpan.Zero);
        }
        var got = new List<(TimeSpan Time, Task<Packed> Packed)>();
        var done = true;
        video.Read(picture =>
        {
            _readTo = picture.Time;
            if (picture.Time >= before)
            {
                return false;
            }
            if (picture.Time >= from)
            {
                got.Add((picture.Time, Pack(Copy(picture))));
            }
            lock (_gate)
            {
                // Also for a moment in what is being read now.
                return done = !_closed && _playFrom is null && _target >= from && (_target <= _to || _ends);
            }
        }, PerSecond);
        lock (_gate)
        {
            if (done && !_closed)
            {
                foreach (var (time, packed) in got)
                {
                    _frames[time] = packed;
                }
                _from = from;
                Trim();
            }
        }
    }

    private void PlayOn(IVideoSource video)
    {
        TimeSpan from;
        lock (_gate)
        {
            if (_playFrom is not { } asked)
            {
                return;
            }
            from = asked;
        }
        if (_readTo is not { } at || at > from || from - at > FarOff)
        {
            if (!video.GoTo(from))
            {
                _ = video.GoTo(TimeSpan.Zero);
            }
        }
        var clock = new System.Diagnostics.Stopwatch();
        TimeSpan start = default, shown = TimeSpan.MinValue;
        var shownAt = TimeSpan.Zero; // by the clock
        byte[]? pixels = null;
        var stopped = false;
        video.Read(picture =>
        {
            _readTo = picture.Time;
            if (picture.Time < from && IsPlaying(from))
            {
                return true;
            }
            if (!clock.IsRunning)
            {
                start = picture.Time;
                clock.Start();
            }
            var due = picture.Time - start;
            lock (_gate)
            {
                while (_playFrom == from && !_closed && due - clock.Elapsed is var left && left > TimeSpan.FromMilliseconds(1))
                {
                    Monitor.Wait(_gate, left);
                }
            }
            if (!IsPlaying(from))
            {
                // What was there stays only for a moment in it; else this picture is where the next ones go on from.
                stopped = true;
                var packed = Pack(Copy(picture));
                lock (_gate)
                {
                    if (_stopping is not null)
                    {
                        _frames.Clear();
                        _frames[picture.Time] = packed;
                        (_from, _to, _ends, _target) = (picture.Time, picture.Time, false, picture.Time);
                        _stopping.TrySetResult(picture.Time);
                        _stopping = null;
                    }
                }
                return false;
            }
            // A PC that can't keep up shows fewer pictures first; only if decoding alone is too slow, the video is too.
            var late = clock.Elapsed - due > Late && clock.Elapsed - shownAt < TimeSpan.FromMilliseconds(250);
            if (!late && (shown == TimeSpan.MinValue || picture.Time - shown >= ShownEvery))
            {
                var raw = Copy(picture);
                var (size, filled) = Fill(raw, ref pixels);
                ArrayPool<byte>.Shared.Return(raw.Data);
                Played?.Invoke(picture.Time, size, filled);
                (shown, shownAt) = (picture.Time, clock.Elapsed);
            }
            return true;
        }, PerSecond);
        if (!stopped)
        {
            lock (_gate)
            {
                _playFrom = null;
                _stopping?.TrySetResult(null);
                _stopping = null;
            }
            Ended?.Invoke();
        }
    }

    private bool IsPlaying(TimeSpan from)
    {
        lock (_gate)
        {
            return !_closed && _playFrom == from;
        }
    }

    // ---- Pictures

    private sealed record Raw(byte[] Data, int Stride, int Rows, int Left, int Top, int Width, int Height, TimeSpan Time, bool IsBt601, bool IsFullRange);

    // Its data is to be given back to the pool.
    private static Raw Copy(VideoPicture p)
    {
        var data = ArrayPool<byte>.Shared.Rent(p.Data.Length);
        p.Data.CopyTo(data);
        return new(data, p.Stride, p.Rows, p.Left, p.Top, p.Width, p.Height, p.Time, p.IsBt601, p.IsFullRange);
    }

    /// <summary>A decoded picture as a grey JPEG: its brightness, and under it the blue values beside the red ones.</summary>
    private sealed record Packed(byte[] Jpeg, int Width, int Height, TimeSpan Time, bool IsBt601, bool IsFullRange);

    // Brightness and colours are packed as the video has them. A JPEG in colour would blur the colours at the icons' edges.
    private Task<Packed> Pack(Raw raw)
    {
        _room.Wait();
        return Task.Run(() =>
        {
            var (width, height) = ((raw.Width + 1) & ~1, (raw.Height + 1) & ~1);
            var grey = ArrayPool<byte>.Shared.Rent(width * height * 3 / 2);
            try
            {
                for (var y = 0; y < height; y++)
                {
                    var row = raw.Data.AsSpan(((raw.Top + Math.Min(y, raw.Height - 1)) * raw.Stride) + raw.Left, raw.Width);
                    row.CopyTo(grey.AsSpan(y * width));
                    grey[(y * width) + width - 1] = row[^1];
                }
                for (var y = 0; y < height / 2; y++)
                {
                    var colours = raw.Data.AsSpan(((raw.Rows + (raw.Top / 2) + y) * raw.Stride) + raw.Left, width);
                    var to = grey.AsSpan((height + y) * width, width);
                    for (var x = 0; x < width / 2; x++)
                    {
                        (to[x], to[(width / 2) + x]) = (colours[2 * x], colours[(2 * x) + 1]);
                    }
                }
                var encoder = new JpegBitmapEncoder { QualityLevel = Quality };
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height * 3 / 2, 96, 96, PixelFormats.Gray8, null, grey, width)));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                return new Packed(stream.ToArray(), raw.Width, raw.Height, raw.Time, raw.IsBt601, raw.IsFullRange);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(grey);
                ArrayPool<byte>.Shared.Return(raw.Data);
                _room.Release();
            }
        });
    }

    private TemplateImage Unpack(Packed packed)
    {
        using var stream = new MemoryStream(packed.Jpeg);
        var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var (width, height) = (bitmap.PixelWidth, bitmap.PixelHeight / 3 * 2);
        var grey = ArrayPool<byte>.Shared.Rent(width * height * 3 / 2);
        var data = ArrayPool<byte>.Shared.Rent(width * height * 3 / 2);
        try
        {
            bitmap.CopyPixels(grey, width, 0);
            grey.AsSpan(0, width * height).CopyTo(data);
            for (var y = height; y < height * 3 / 2; y++)
            {
                var from = grey.AsSpan(y * width, width);
                var to = data.AsSpan(y * width, width);
                for (var x = 0; x < width / 2; x++)
                {
                    (to[2 * x], to[(2 * x) + 1]) = (from[x], from[(width / 2) + x]);
                }
            }
            return ToImage(new Raw(data, width, height, 0, 0, packed.Width, packed.Height, packed.Time, packed.IsBt601, packed.IsFullRange));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(grey);
            ArrayPool<byte>.Shared.Return(data);
        }
    }

    private TemplateImage ToImage(Raw raw)
    {
        byte[]? pixels = null;
        var (size, filled) = Fill(raw, ref pixels);
        return new TemplateImage(size.Width, size.Height, filled);
    }

    // The game's picture at its own size. The buffer is used again if it fits.
    private (PixelSize Size, byte[] Pixels) Fill(Raw raw, ref byte[]? pixels)
    {
        var bgra = pixels;
        var length = raw.Width * raw.Height * CapturedFrame.BytesPerPixel;
        if (bgra?.Length != length)
        {
            pixels = bgra = new byte[length];
        }
        var luma = new byte[raw.Width * raw.Height];
        new VideoPixels(raw.IsBt601, raw.IsFullRange).Fill(
            raw.Data, raw.Stride, raw.Rows, raw.Left, raw.Top, raw.Width, bgra, luma, new ClientRect(0, 0, raw.Width, raw.Height));
        if (_enlarged is null)
        {
            return (new(raw.Width, raw.Height), bgra!);
        }
        lock (_restoring) // it gives the same buffer every time
        {
            var game = _enlarged.Restore(new CapturedFrame(raw.Width, raw.Height, raw.Width * CapturedFrame.BytesPerPixel, bgra!, raw.Time, null, luma), null);
            return (new(game.Width, game.Height), game.Pixels.ToArray());
        }
    }
}
