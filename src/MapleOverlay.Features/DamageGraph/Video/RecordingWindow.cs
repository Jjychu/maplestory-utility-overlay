using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.Features.DamageGraph.Graph;
using Shape = System.Windows.Shapes.Path;

namespace MapleOverlay.Features.DamageGraph.Video;

/// <summary>
/// Plays the video linked to a fight. It can be sent to a moment of the fight, and says which moment it shows.
/// </summary>
internal sealed class RecordingWindow : Window
{
    private const double Step = 5, Thumb = 14;
    private const string PlayIcon = "M1,0 L11,6 L1,12 Z", PauseIcon = "M1,0 H4 V12 H1 Z M8,0 H11 V12 H8 Z";

    /// <summary>The file name endings of videos; nothing else is handed to Windows to open.</summary>
    public static IReadOnlyList<string> Types { get; } = [".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".flv", ".ts", ".m4v"];

    private readonly Border _screen = new();
    private readonly StackPanel _message = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
    private readonly TextBlock _why = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 460 };
    private readonly Button _external = new() { Content = "Open in your video player", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
    private readonly StackPanel _controls = new() { Margin = new Thickness(12, 8, 12, 12), IsEnabled = false };
    private readonly Slider _position = new() { IsMoveToPointEnabled = true, SmallChange = Step, LargeChange = Step, Maximum = 1 };
    private readonly Grid _mark = new() { Height = 3, Margin = new Thickness(Thumb / 2, 0, Thumb / 2, 0) };
    private readonly Button _play = new() { Width = 40, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Shape _playIcon = new();
    private readonly ComboBox _speed = new() { Width = 72, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _volume = new() { Width = 90, Maximum = 1, Value = 0.5, IsMoveToPointEnabled = true, SmallChange = 0.05, LargeChange = 0.1, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _time = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _hint = new() { Text = "Where the fight starts in this video isn't known: go to the moment the boss's HP bar appears and click \"The fight starts here\".", TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 8, 0, 0) };
    private readonly DispatcherTimer _ticks = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private MediaElement? _media;
    private double? _start, _length, _wish;
    private double _fightSeconds, _at;
    private bool _opened, _showing;

    public RecordingWindow()
    {
        Title = "Recording";
        Width = 960;
        Height = 640;
        MinWidth = 480;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;

        _screen.SetResourceReference(Border.BackgroundProperty, "Theme.Panel");
        _external.Click += (_, _) => OpenExternal();
        _message.Children.Add(_why);
        _message.Children.Add(_external);
        _message.Visibility = Visibility.Collapsed;

        _playIcon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Theme.Text");
        _playIcon.HorizontalAlignment = HorizontalAlignment.Center;
        _play.Content = _playIcon;
        _play.Click += (_, _) => Toggle();
        var back = Jump("−5 s", "Back 5 seconds (Left arrow)", -Step);
        var on = Jump("+5 s", "On 5 seconds (Right arrow)", Step);

        foreach (var speed in new[] { 0.25, 0.5, 1, 2 })
        {
            _speed.Items.Add(new ComboBoxItem { Content = FormattableString.Invariant($"{speed}×"), Tag = speed });
        }
        _speed.SelectedIndex = 2;
        Label(_speed, "Speed");
        _speed.SelectionChanged += (_, _) => ApplySpeed();
        Label(_volume, "Volume");
        _volume.ValueChanged += (_, _) =>
        {
            if (_media is not null)
            {
                _media.Volume = _volume.Value;
            }
        };
        Label(_position, "Position in the video", tip: false);
        _position.ValueChanged += (_, e) =>
        {
            if (!_showing)
            {
                Seek(e.NewValue);
            }
        };

        var volumeWord = new TextBlock { Text = "Volume", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) };
        volumeWord.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        var sound = new StackPanel { Orientation = Orientation.Horizontal, Children = { _speed, volumeWord, _volume } };
        DockPanel.SetDock(sound, Dock.Right);
        var transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Children = { _play, back, on } };

        var here = new Button
        {
            Content = "The fight starts here", Margin = new Thickness(12, 0, 0, 0),
            ToolTip = "Go to the moment the boss's HP bar appears and click this; the graph and the recording then match.",
        };
        here.Click += (_, _) => StartHere();
        DockPanel.SetDock(here, Dock.Right);
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");

        _controls.Children.Add(_position);
        _controls.Children.Add(_mark);
        _controls.Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { sound, transport } });
        _controls.Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { here, _time } });
        _controls.Children.Add(_hint);

        DockPanel.SetDock(_controls, Dock.Bottom);
        Content = new DockPanel { Children = { _controls, new Grid { Children = { _screen, _message } } } };

        _ticks.Tick += (_, _) =>
        {
            if (_media is not null)
            {
                _at = _media.Position.TotalSeconds;
                Refresh();
            }
        };
        PreviewKeyDown += (_, e) => e.Handled = Pressed(e.Key);
        Closed += (_, _) =>
        {
            Release();
            At?.Invoke(null);
        };
        ShowPlaying(false);
    }

    /// <summary>The video file opened last, or null before the first.</summary>
    public string? Path { get; private set; }

    /// <summary>The moment of the fight now shown; null outside the fight, while its start isn't known, and once closed.</summary>
    public event Action<double?>? At;

    /// <summary>The player said "the fight starts here": the second of the video.</summary>
    public event Action<double>? StartSet;

    /// <summary>The second of the video now shown.</summary>
    internal double VideoSeconds => _at;

    /// <param name="start">See <see cref="SavedFight.RecordingStart"/>; null: not known, the video starts at 0.</param>
    public void Open(string path, double? start, double fightSeconds, string caption)
    {
        if (Path is not null)
        {
            _wish = null; // it was meant for the video before
        }
        Release();
        (Path, _start, _fightSeconds, _length, _at) = (path, start, fightSeconds, null, 0);
        Title = $"Recording: {caption}";
        _message.Visibility = Visibility.Collapsed;
        _hint.Visibility = start is null ? Visibility.Visible : Visibility.Collapsed;
        ShowPosition();
        if (!File.Exists(path))
        {
            Fail($"The video file wasn't found. It may have been moved, renamed or deleted:\n{path}");
            return;
        }
        var media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Volume = _volume.Value };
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
                _at = _length ?? _at;
                Refresh();
            }
        };
        _media = media;
        _screen.Child = media;
        media.Source = new Uri(System.IO.Path.GetFullPath(path));
        media.Play(); // opens it; Pause alone doesn't always
        media.Pause();
    }

    /// <summary>To a moment of the fight; plays on or stays paused. Before the video is open the wish is kept.</summary>
    public void GoTo(double fightSeconds)
    {
        if (!_opened)
        {
            _wish = fightSeconds;
        }
        else if (_start is { } start)
        {
            Seek(ToVideo(fightSeconds, start, _length));
        }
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

    /// <summary>The video's seconds before, during and after the fight.</summary>
    internal static (double Before, double Fight, double After) Parts(double start, double fightSeconds, double length)
    {
        var from = Math.Clamp(start, 0, length);
        var to = Math.Clamp(start + fightSeconds, from, length);
        return (from, to - from, length - to);
    }

    /// <summary>The time as it is written under the video.</summary>
    internal static string Written(double videoSeconds, double? start, double fightSeconds)
    {
        var video = $"{GraphText.Time(Math.Floor(videoSeconds))} in the video";
        if (start is null)
        {
            return video;
        }
        return ToFight(videoSeconds, start, fightSeconds) is { } fight ? $"{GraphText.Time(Math.Floor(fight))} of the fight, {video}"
            : $"{(videoSeconds < start ? "Before" : "After")} the fight, {video}";
    }

    /// <summary>The video is open and can be moved about in.</summary>
    internal void Opened(double? length)
    {
        (_opened, _length) = (true, length);
        _controls.IsEnabled = true;
        ApplySpeed();
        var wish = _wish ?? 0;
        _wish = null;
        Seek(_start is { } start ? ToVideo(wish, start, length) : 0);
    }

    /// <summary>Windows couldn't play the file.</summary>
    internal void Failed()
    {
        Release();
        Fail("Windows can't play this kind of file here. OBS can save as MP4, or turn this one into MP4 under File > Remux recordings.");
    }

    /// <summary>Space plays and pauses, Left and Right jump.</summary>
    internal bool Pressed(Key key)
    {
        if (!_opened || key is not (Key.Space or Key.Left or Key.Right))
        {
            return false;
        }
        if (key == Key.Space)
        {
            Toggle();
        }
        else
        {
            Seek(_at + (key == Key.Left ? -Step : Step));
        }
        return true;
    }

    private Button Jump(string text, string tip, double seconds)
    {
        var button = new Button { Content = text, ToolTip = tip, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
        button.Click += (_, _) => Seek(_at + seconds);
        return button;
    }

    private static void Label(FrameworkElement element, string name, bool tip = true)
    {
        AutomationProperties.SetName(element, name);
        if (tip)
        {
            element.ToolTip = name;
        }
    }

    private void Toggle()
    {
        if (_ticks.IsEnabled)
        {
            Pause();
            Refresh();
            return;
        }
        if (_media is null)
        {
            return;
        }
        if (_length is { } length && _at >= length - 0.1)
        {
            Seek(_start is { } start ? ToVideo(0, start, length) : 0); // over: once more from the fight's start
        }
        _media.Play();
        _media.Position = TimeSpan.FromSeconds(_at); // the first Play, also the first after the end, starts at 0
        ApplySpeed();
        _ticks.Start();
        ShowPlaying(true);
    }

    private void Pause()
    {
        _ticks.Stop();
        _media?.Pause();
        ShowPlaying(false);
    }

    private void ShowPlaying(bool playing)
    {
        _playIcon.Data = Geometry.Parse(playing ? PauseIcon : PlayIcon);
        AutomationProperties.SetName(_play, playing ? "Pause" : "Play");
        _play.ToolTip = playing ? "Pause (Space)" : "Play (Space)";
    }

    private void ApplySpeed()
    {
        if (_media is not null)
        {
            _media.SpeedRatio = (double)((ComboBoxItem)_speed.SelectedItem).Tag;
        }
    }

    private void Seek(double videoSeconds)
    {
        if (!_opened)
        {
            return;
        }
        _at = Math.Clamp(videoSeconds, 0, _length ?? double.MaxValue);
        if (_media is not null)
        {
            _media.Position = TimeSpan.FromSeconds(_at);
        }
        Refresh();
    }

    private void StartHere()
    {
        _start = _at;
        _hint.Visibility = Visibility.Collapsed;
        StartSet?.Invoke(_at);
        Refresh();
    }

    // What follows from the second now shown.
    private void Refresh()
    {
        ShowPosition();
        At?.Invoke(ToFight(_at, _start, _fightSeconds));
    }

    private void ShowPosition()
    {
        var length = _length ?? Math.Max(1, _at);
        _showing = true;
        _position.Maximum = length;
        if (!_position.IsMouseCaptureWithin) // not from under the hand that drags it
        {
            _position.Value = _at;
        }
        _showing = false;
        _time.Text = _opened ? Written(_at, _start, _fightSeconds) : "";
        _mark.ColumnDefinitions.Clear();
        _mark.Children.Clear();
        if (_start is { } start && _length is not null)
        {
            var (before, fight, after) = Parts(start, _fightSeconds, length);
            foreach (var part in new[] { before, fight, after })
            {
                _mark.ColumnDefinitions.Add(new() { Width = new GridLength(part, GridUnitType.Star) });
            }
            var bar = new Border { CornerRadius = new CornerRadius(1.5), ToolTip = "The fight" };
            bar.SetResourceReference(Border.BackgroundProperty, "Theme.Accent");
            Grid.SetColumn(bar, 1);
            _mark.Children.Add(bar);
        }
    }

    // Lets go of the file.
    private void Release()
    {
        _ticks.Stop();
        ShowPlaying(false);
        if (_media is not null)
        {
            _media.Stop();
            _media.Close();
            _media.Source = null;
            _screen.Child = null;
            _media = null;
        }
        _opened = false;
        _controls.IsEnabled = false;
    }

    private void Fail(string why)
    {
        _why.Text = why;
        _message.Visibility = Visibility.Visible;
        _external.Visibility = CanOpenExternal(Path) ? Visibility.Visible : Visibility.Collapsed;
        _hint.Visibility = Visibility.Collapsed;
        ShowPosition();
        At?.Invoke(null);
    }

    /// <summary>A file that is there and is a video by its ending: the path comes from a saved file, so nothing else is run.</summary>
    internal static bool CanOpenExternal(string? path) =>
        path is not null && Types.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) && File.Exists(path);

    private void OpenExternal()
    {
        if (!CanOpenExternal(Path))
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(System.IO.Path.GetFullPath(Path!)) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't open a recording: {ex.Message}");
        }
    }
}
