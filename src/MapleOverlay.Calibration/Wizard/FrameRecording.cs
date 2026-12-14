using MapleOverlay.Core.Detection;

namespace MapleOverlay.Calibration.Wizard;

/// <summary>One calibrated search region cut out of a recorded frame. <see cref="Origin"/> is relative to the client area.</summary>
public sealed record RecordedCrop(PixelRect Origin, TemplateImage Image);

/// <summary>One recorded moment: only the crops of the search regions, not the whole frame, to keep memory small.</summary>
public sealed class RecordedFrame
{
    public RecordedFrame(TimeSpan time, IReadOnlyList<RecordedCrop> crops)
    {
        ArgumentNullException.ThrowIfNull(crops);
        Time = time;
        Crops = crops;
        ByteSize = crops.Sum(c => (long)c.Image.Width * c.Image.Height * TemplateImage.BytesPerPixel);
    }

    /// <summary>Capture time on the clock the frames were stamped with.</summary>
    public TimeSpan Time { get; }

    public IReadOnlyList<RecordedCrop> Crops { get; }

    /// <summary>Pixel memory held by the crops.</summary>
    public long ByteSize { get; }
}

/// <summary>
/// A rolling buffer of the most recent frames. Oldest frames are dropped when they are older than
/// <see cref="MaxDuration"/> (measured against the newest frame) or when the pixels would exceed <see cref="MaxBytes"/>.
/// The newest frame is always kept. Not thread safe by itself; <see cref="FrameRecorder"/> locks around it.
/// </summary>
public sealed class FrameRingBuffer
{
    public static readonly TimeSpan DefaultMaxDuration = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 512 MB of crop pixels: room for the full <see cref="DefaultMaxDuration"/> at 60 fps with generous 1440p buff bar
    /// and favorites boxes (about 0.9 MB a frame). Bigger boxes keep less time.
    /// </summary>
    public const long DefaultMaxBytes = 512L * 1024 * 1024;

    private readonly Queue<RecordedFrame> _frames = new();

    public FrameRingBuffer(TimeSpan? maxDuration = null, long maxBytes = DefaultMaxBytes)
    {
        MaxDuration = maxDuration ?? DefaultMaxDuration;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(MaxDuration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        MaxBytes = maxBytes;
    }

    public TimeSpan MaxDuration { get; }

    public long MaxBytes { get; }

    public int Count => _frames.Count;

    public long TotalBytes { get; private set; }

    /// <summary>Time from the oldest frame held to the newest.</summary>
    public TimeSpan Duration => _frames.Count == 0 ? TimeSpan.Zero : _newest - _frames.Peek().Time;

    private TimeSpan _newest;

    /// <param name="dropped">Told about each frame pushed out, so its pixel buffers can be used again.</param>
    public void Add(RecordedFrame frame, Action<RecordedFrame>? dropped = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frames.Enqueue(frame);
        TotalBytes += frame.ByteSize;
        _newest = frame.Time;
        while (_frames.Count > 1
            && (TotalBytes > MaxBytes || frame.Time - _frames.Peek().Time > MaxDuration))
        {
            var oldest = _frames.Dequeue();
            TotalBytes -= oldest.ByteSize;
            dropped?.Invoke(oldest);
        }
    }

    /// <summary>The frames, oldest first.</summary>
    public IReadOnlyList<RecordedFrame> Snapshot() => [.. _frames];
}

/// <summary>Records the search regions of incoming frames into a <see cref="FrameRingBuffer"/>. Safe to call from the capture thread.</summary>
public sealed class FrameRecorder
{
    private readonly object _gate = new();
    private readonly FrameRingBuffer _buffer;
    private readonly PixelSize _clientSize;
    private readonly IReadOnlyList<PixelRect> _regions;
    private bool _frozen;

    // Crops of frames that fell out of the buffer, written over by the next frames: at 60 fps allocating new ones every
    // time would let dead buffers pile up to far more than the buffer itself holds.
    private readonly Stack<IReadOnlyList<RecordedCrop>> _spare = new();
    private const int MaxSpare = 2;

    /// <param name="clientSize">Frames of any other size are ignored (the regions mean nothing there).</param>
    /// <param name="regions">Client-area rectangles to keep from every frame.</param>
    public FrameRecorder(PixelSize clientSize, IEnumerable<PixelRect> regions, FrameRingBuffer? buffer = null)
    {
        ArgumentNullException.ThrowIfNull(regions);
        _clientSize = clientSize;
        _regions = [.. regions.Where(r => r.FitsInside(clientSize)).Distinct()];
        _buffer = buffer ?? new FrameRingBuffer();
    }

    public int RegionCount => _regions.Count;

    /// <summary>Frames currently held.</summary>
    public int Count
    {
        get { lock (_gate) { return _buffer.Count; } }
    }

    /// <summary>Time from the oldest frame held to the newest.</summary>
    public TimeSpan Duration
    {
        get { lock (_gate) { return _buffer.Duration; } }
    }

    /// <summary>Records <paramref name="frame"/> unless it is the wrong size or recording was stopped. Returns true if it was kept.</summary>
    public bool Record(CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_regions.Count == 0 || frame.Width != _clientSize.Width || frame.Height != _clientSize.Height)
        {
            return false;
        }
        IReadOnlyList<RecordedCrop>? crops;
        lock (_gate)
        {
            if (_frozen)
            {
                return false;
            }
            _spare.TryPop(out crops);
        }
        if (crops is null)
        {
            crops = _regions.Select(r => new RecordedCrop(r, TemplateImage.FromFrame(frame, r))).ToArray();
        }
        else
        {
            foreach (var crop in crops)
            {
                crop.Image.Overwrite(frame, crop.Origin);
            }
        }
        lock (_gate)
        {
            if (_frozen)
            {
                return false;
            }
            _buffer.Add(new RecordedFrame(frame.Timestamp, crops), old =>
            {
                if (_spare.Count < MaxSpare)
                {
                    _spare.Push(old.Crops);
                }
            });
            return true;
        }
    }

    /// <summary>Stops recording and returns what was kept (possibly empty).</summary>
    public RecordedClip Freeze()
    {
        lock (_gate)
        {
            _frozen = true;
            _spare.Clear();
            return new RecordedClip(_clientSize, _buffer.Snapshot());
        }
    }
}

/// <summary>A frozen recording, oldest frame first.</summary>
public sealed class RecordedClip(PixelSize clientSize, IReadOnlyList<RecordedFrame> frames)
{
    public PixelSize ClientSize { get; } = clientSize;

    public IReadOnlyList<RecordedFrame> Frames { get; } = frames;

    public int Count => Frames.Count;

    /// <summary>How long before the newest frame frame <paramref name="index"/> was captured.</summary>
    public TimeSpan BeforeEnd(int index) => Frames[^1].Time - Frames[index].Time;

    /// <summary>
    /// The full-size image for <paramref name="index"/>: <paramref name="background"/> (the screenshot) with the recorded
    /// crops pasted at their client-area positions. Because the crops go back where they came from, a box drawn on this
    /// image already has client-area coordinates and can be used as an icon's <c>SourceRect</c> unchanged.
    /// </summary>
    public TemplateImage Compose(int index, TemplateImage background)
    {
        ArgumentNullException.ThrowIfNull(background);
        if (background.Size != ClientSize)
        {
            throw new ArgumentException($"The background must be {ClientSize}, not {background.Size}.", nameof(background));
        }
        var pixels = background.Pixels.ToArray();
        var stride = background.Width * TemplateImage.BytesPerPixel;
        foreach (var crop in Frames[index].Crops)
        {
            var rowBytes = crop.Origin.Width * TemplateImage.BytesPerPixel;
            var source = crop.Image.Pixels.Span;
            for (var row = 0; row < crop.Origin.Height; row++)
            {
                source.Slice(row * rowBytes, rowBytes)
                    .CopyTo(pixels.AsSpan((crop.Origin.Y + row) * stride + crop.Origin.X * TemplateImage.BytesPerPixel, rowBytes));
            }
        }
        return new TemplateImage(background.Width, background.Height, pixels);
    }
}

/// <summary>The player's position in a <see cref="RecordedClip"/>: step left/right or jump to a frame.</summary>
public sealed class FrameScrubber
{
    public FrameScrubber(RecordedClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        Clip = clip;
        Index = Math.Max(0, clip.Count - 1); // the newest frame; the icon was just seen, so it is near the end
    }

    public RecordedClip Clip { get; }

    public int Index { get; private set; }

    public bool HasFrames => Clip.Count > 0;

    public bool CanStepBack => Index > 0;

    public bool CanStepForward => Index < Clip.Count - 1;

    /// <summary>Moves by <paramref name="delta"/> frames, stopping at either end.</summary>
    public void Step(int delta) => Seek(Index + delta);

    public void Seek(int index) => Index = Clip.Count == 0 ? 0 : Math.Clamp(index, 0, Clip.Count - 1);

    /// <summary>For example "Frame 41 of 150, 3.5 s before the end".</summary>
    public string Label => !HasFrames
        ? "No frames were recorded."
        : Index == Clip.Count - 1
            ? $"Frame {Index + 1} of {Clip.Count}, the last one"
            : $"Frame {Index + 1} of {Clip.Count}, {Clip.BeforeEnd(Index).TotalSeconds:0.00} s before the end";

    /// <summary>The current frame's full-size image over <paramref name="background"/>.</summary>
    public TemplateImage Compose(TemplateImage background) => Clip.Compose(Index, background);
}
