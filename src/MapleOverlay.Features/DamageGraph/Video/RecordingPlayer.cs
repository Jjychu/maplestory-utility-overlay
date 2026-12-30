using System.Diagnostics;
using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Video;

/// <summary>
/// Plays the video linked to a fight, wherever its <see cref="Screen"/> is put: it can be moved from one place to another
/// while it plays. It can be sent to a moment of the fight, and says which moment it shows.
/// </summary>
internal sealed class RecordingPlayer
{
    /// <summary>The seconds of a jump back or on.</summary>
    public const double Step = 5;

    private readonly DispatcherTimer _ticks = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private MediaElement? _media;
    private double? _wish;
    private double _speed = 1, _volume = 0.5;

    public RecordingPlayer() => _ticks.Tick += (_, _) =>
    {
        if (_media is not null)
        {
            VideoSeconds = _media.Position.TotalSeconds;
            Refresh();
        }
    };

    /// <summary>The file name endings of videos; nothing else is handed to Windows to open.</summary>
    public static IReadOnlyList<string> Types { get; } = [".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".flv", ".ts", ".m4v"];

    /// <summary>Off in tests that say themselves when the video is open: Windows would find that their files aren't videos.</summary>
    internal bool HasPicture { get; set; } = true;

    /// <summary>The picture. It has one place at a time.</summary>
    public Border Screen { get; } = new();

    /// <summary>The video file opened last, or null before the first.</summary>
    public string? Path { get; private set; }

    /// <summary>The fight in a few words.</summary>
    public string Caption { get; private set; } = "";

    /// <summary>See <see cref="SavedFight.RecordingStart"/>; null: not known.</summary>
    public double? Start { get; private set; }

    public double FightSeconds { get; private set; }

    /// <summary>The seconds of the video, where the file tells.</summary>
    public double? Length { get; private set; }

    /// <summary>The second of the video now shown.</summary>
    public double VideoSeconds { get; private set; }

    /// <summary>The video is open and can be moved about in.</summary>
    public bool IsOpen { get; private set; }

    public bool IsPlaying => _ticks.IsEnabled;

    /// <summary>Why the video can't be shown, in words for the player; null if nothing is wrong.</summary>
    public string? Problem { get; private set; }

    public double Speed
    {
        get => _speed;
        set
        {
            _speed = value;
            ApplySpeed();
            Changed?.Invoke();
        }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = value;
            if (_media is not null)
            {
                _media.Volume = value;
            }
            Changed?.Invoke();
        }
    }

    /// <summary>Anything its controls show is different now.</summary>
    public event Action? Changed;

    /// <summary>The moment of the fight now shown; null outside the fight, while its start isn't known, and once closed.</summary>
    public event Action<double?>? At;

    /// <summary>The player said "the fight starts here": the second of the video.</summary>
    public event Action<double>? StartSet;

    /// <param name="start">See <see cref="SavedFight.RecordingStart"/>; null: not known, the video starts at 0.</param>
    public void Open(string path, double? start, double fightSeconds, string caption)
    {
        if (Path is not null)
        {
            _wish = null; // it was meant for the video before
        }
        Release();
        (Path, Start, FightSeconds, Caption, Length, VideoSeconds, Problem) = (path, start, fightSeconds, caption, null, 0, null);
        if (!File.Exists(path))
        {
            Fail($"The video file wasn't found. It may have been moved, renamed or deleted:\n{path}");
            return;
        }
        if (!HasPicture)
        {
            Changed?.Invoke();
            return;
        }
        var media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Volume = _volume };
        media.MediaOpened += (_, _) =>
        {
            if (media == _media)
            {
                Opened(media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan.TotalSeconds : null);
            }
        };
        media.MediaFailed += (_, e) =>
        {
            if (media == _media)
            {
                Trace.TraceWarning($"Couldn't play a recording: {e.ErrorException?.Message}");
                Failed();
            }
        };
        media.MediaEnded += (_, _) =>
        {
            if (media == _media)
            {
                Pause();
                VideoSeconds = Length ?? VideoSeconds;
                Refresh();
            }
        };
        _media = media;
        Screen.Child = media;
        media.Source = new Uri(System.IO.Path.GetFullPath(path));
        media.Play(); // opens it; Pause alone doesn't always
        media.Pause();
        Changed?.Invoke();
    }

    /// <summary>Lets go of the video.</summary>
    public void Close()
    {
        Release();
        (Path, Problem, _wish) = (null, null, null);
        Changed?.Invoke();
        At?.Invoke(null);
    }

    /// <summary>To a moment of the fight; plays on or stays paused. Before the video is open the wish is kept.</summary>
    public void GoTo(double fightSeconds)
    {
        if (!IsOpen)
        {
            _wish = fightSeconds;
        }
        else if (Start is { } start)
        {
            Seek(ToVideo(fightSeconds, start, Length));
        }
    }

    /// <summary>To a second of the video.</summary>
    public void Seek(double videoSeconds)
    {
        if (!IsOpen)
        {
            return;
        }
        VideoSeconds = Math.Clamp(videoSeconds, 0, Length ?? double.MaxValue);
        if (_media is not null)
        {
            _media.Position = TimeSpan.FromSeconds(VideoSeconds);
        }
        Refresh();
    }

    /// <summary>So many seconds on, or back.</summary>
    public void Jump(double seconds) => Seek(VideoSeconds + seconds);

    /// <summary>Plays or pauses.</summary>
    public void Toggle()
    {
        if (IsPlaying)
        {
            Pause();
            Refresh();
            return;
        }
        if (_media is null || !IsOpen)
        {
            return;
        }
        if (Length is { } length && VideoSeconds >= length - 0.1)
        {
            Seek(Start is { } start ? ToVideo(0, start, length) : 0); // over: once more from the fight's start
        }
        _media.Play();
        _media.Position = TimeSpan.FromSeconds(VideoSeconds); // the first Play, also the first after the end, starts at 0
        ApplySpeed();
        _ticks.Start();
        Changed?.Invoke();
    }

    /// <summary>The fight starts at the second now shown.</summary>
    public void StartHere()
    {
        Start = VideoSeconds;
        StartSet?.Invoke(VideoSeconds);
        Refresh();
    }

    /// <summary>Space plays and pauses, Left and Right jump.</summary>
    public bool Pressed(Key key)
    {
        if (!IsOpen || key is not (Key.Space or Key.Left or Key.Right))
        {
            return false;
        }
        if (key == Key.Space)
        {
            Toggle();
        }
        else
        {
            Jump(key == Key.Left ? -Step : Step);
        }
        return true;
    }

    /// <summary>The second of the video that shows a moment of the fight, as near as the video has it.</summary>
    internal static double ToVideo(double fightSeconds, double start, double? length) =>
        Math.Clamp(start + fightSeconds, 0, length ?? double.MaxValue);

    /// <summary>The moment of the fight at a second of the video; null outside the fight or without a known start.</summary>
    internal static double? ToFight(double videoSeconds, double? start, double fightSeconds)
    {
        const double Near = 0.05; // a seek can land a frame beside the moment asked for
        return videoSeconds - start is { } fight && fight >= -Near && fight <= fightSeconds + Near
            ? Math.Clamp(fight, 0, fightSeconds)
            : null;
    }

    /// <summary>The time in words.</summary>
    /// <param name="withVideo">Also the time in the video, where the time in the fight is known.</param>
    internal static string Written(double videoSeconds, double? start, double fightSeconds, bool withVideo = true)
    {
        var video = $"{GraphText.Time(Math.Floor(videoSeconds))} in the video";
        if (start is null)
        {
            return video;
        }
        var fight = ToFight(videoSeconds, start, fightSeconds) is { } at ? $"{GraphText.Time(Math.Floor(at))} of the fight"
            : $"{(videoSeconds < start ? "Before" : "After")} the fight";
        return withVideo ? $"{fight}, {video}" : fight;
    }

    /// <summary>The video is open.</summary>
    internal void Opened(double? length)
    {
        (IsOpen, Length) = (true, length);
        ApplySpeed();
        var wish = _wish ?? 0;
        _wish = null;
        Seek(Start is { } start ? ToVideo(wish, start, length) : 0);
    }

    /// <summary>Windows couldn't play the file.</summary>
    internal void Failed()
    {
        Release();
        Fail("Windows can't play this kind of file here. OBS can save as MP4, or turn this one into MP4 under File > Remux recordings.");
    }

    private void Fail(string why)
    {
        Problem = why;
        Changed?.Invoke();
        At?.Invoke(null);
    }

    private void Pause()
    {
        _ticks.Stop();
        _media?.Pause();
    }

    private void ApplySpeed()
    {
        if (_media is not null)
        {
            _media.SpeedRatio = _speed;
        }
    }

    // What follows from the second now shown.
    private void Refresh()
    {
        Changed?.Invoke();
        At?.Invoke(ToFight(VideoSeconds, Start, FightSeconds));
    }

    // Lets go of the file.
    private void Release()
    {
        _ticks.Stop();
        if (_media is not null)
        {
            _media.Stop();
            _media.Close();
            _media.Source = null;
            Screen.Child = null;
            _media = null;
        }
        IsOpen = false;
    }
}
