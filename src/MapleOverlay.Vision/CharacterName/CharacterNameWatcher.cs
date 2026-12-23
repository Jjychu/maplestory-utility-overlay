using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.CharacterName;

/// <summary>Two pictures of the name area, a check apart, that show the same new name. Each is tightly packed BGRA.</summary>
public sealed record NameChange(int ClientWidth, int ClientHeight, byte[] First, byte[] Second);

/// <summary>
/// Notices that the name in the status bar changed, without reading it: every <see cref="Every"/> it looks for the pixels of
/// the name's colour in <see cref="CharacterNameReader.Region"/>. Only pixels seen in two looks running count, so the
/// map moving behind the bar drops out. A change is handed out once it has held still, and then not again until the
/// name differs from that one. A picture with hardly any such pixels (loading screen, cutscene, chat box over the
/// name) changes nothing. Screen-reading only.
/// </summary>
public sealed class CharacterNameWatcher
{
    public static readonly TimeSpan DefaultEvery = TimeSpan.FromSeconds(1);

    private long _everyTicks = DefaultEvery.Ticks;

    /// <summary>The time between two looks. Set from any thread; it applies at the next frame.</summary>
    public TimeSpan Every
    {
        get => TimeSpan.FromTicks(Interlocked.Read(ref _everyTicks));
        set => Interlocked.Exchange(ref _everyTicks, value.Ticks);
    }

    /// <summary>How long before an unreadable or doubtful name is read again, and how many times.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(10);

    public const int Retries = 3;

    // Fewer name-coloured pixels than this is no name (the smallest names draw well over a hundred).
    private const int Fewest = 30;

    private readonly object _gate = new();
    private TimeSpan? _last;
    private bool[]? _previous;
    private bool[]? _settling;
    private bool[]? _read;
    private byte[]? _previousPicture;
    private TimeSpan? _retryAt;
    private int _retries;

    /// <summary>Forgets everything, so the name now on screen counts as new.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _previous = _settling = _read = null;
            _previousPicture = null;
            _last = _retryAt = null;
            _retries = 0;
        }
    }

    /// <summary>The last change handed out couldn't be read: hand the same name out again after a while.</summary>
    public void Retry()
    {
        lock (_gate)
        {
            if (_retries < Retries && _last is { } now)
            {
                _retries++;
                _retryAt = now + RetryAfter;
            }
        }
    }

    /// <summary>The change to read, or null. A frame that wasn't read at the name area doesn't use up the turn.</summary>
    public NameChange? Sample(CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        lock (_gate)
        {
            if (_last is { } last && frame.Timestamp - last < Every)
            {
                return null;
            }
            var (x, y, w, h) = CharacterNameReader.Region(frame.Width, frame.Height);
            if (frame.ReadRegions is { } read && !ReadRegions.Covers(read, new Core.ClientRect(x, y, w, h)))
            {
                return null;
            }
            _last = frame.Timestamp;

            var picture = new byte[w * h * 4];
            var pixels = frame.Pixels.Span;
            for (var row = 0; row < h; row++)
            {
                pixels.Slice((y + row) * frame.Stride + x * 4, w * 4).CopyTo(picture.AsSpan(row * w * 4));
            }
            var now = CharacterNameReader.NamePixels(picture);
            var (before, beforePicture) = (_previous, _previousPicture);
            (_previous, _previousPicture) = (now, picture);
            if (before is null || before.Length != now.Length)
            {
                _settling = null;
                return null;
            }

            var held = new bool[now.Length];
            var count = 0;
            for (var i = 0; i < held.Length; i++)
            {
                held[i] = now[i] && before[i];
                count += held[i] ? 1 : 0;
            }
            if (count < Fewest)
            {
                _settling = null;
                return null;
            }
            var settled = _settling is not null && Same(held, _settling);
            _settling = held;
            if (!settled)
            {
                return null;
            }

            var changed = _read is null || !Same(held, _read);
            if (!changed && !(_retryAt is { } due && frame.Timestamp >= due))
            {
                return null;
            }
            if (changed)
            {
                _retries = 0;
            }
            _retryAt = null;
            _read = held;
            return new NameChange(frame.Width, frame.Height, beforePicture!, picture);
        }
    }

    // Alike when at most a twentieth of the pixels differ (a few map pixels can be of the name's colour).
    private static bool Same(bool[] a, bool[] b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }
        int differ = 0, set = 0;
        for (var i = 0; i < a.Length; i++)
        {
            differ += a[i] != b[i] ? 1 : 0;
            set += a[i] || b[i] ? 1 : 0;
        }
        return differ <= set / 20;
    }
}
