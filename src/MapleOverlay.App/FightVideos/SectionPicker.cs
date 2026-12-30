using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Shape = System.Windows.Shapes.Path;

namespace MapleOverlay.App.FightVideos;

/// <summary>
/// Shows a video and lets the player choose the section of it that is read: by two handles under the picture, by "Set
/// Here" at the moment shown, or by typing times. The whole video at first. The video is only looked at, without sound.
/// </summary>
internal sealed class SectionPicker : StackPanel
{
    private const double HandleWidth = 10, BarHeight = 28;
    private const string PlayIcon = "M1,0 L11,6 L1,12 Z", PauseIcon = "M1,0 H4 V12 H1 Z M8,0 H11 V12 H8 Z";

    private static readonly ControlTemplate HandleTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Thumb">
            <Border x:Name="Grip" CornerRadius="3" Background="{DynamicResource Theme.Accent}" Margin="1,3" BorderThickness="0" />
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="Grip" Property="Background" Value="{DynamicResource Theme.AccentBright}" />
                </Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True">
                    <Setter TargetName="Grip" Property="Background" Value="{DynamicResource Theme.AccentBright}" />
                </Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private readonly Border _screen = new() { ClipToBounds = true };
    private readonly TextBlock _message = new()
    {
        Text = "Pick a video to choose which part of it is read.", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24),
    };
    private readonly StackPanel _controls = new() { IsEnabled = false };
    private readonly Canvas _bar = new() { Height = BarHeight, Background = Brushes.Transparent, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Border _track = new() { Height = 6, CornerRadius = new CornerRadius(3), IsHitTestVisible = false };
    private readonly Border _range = new() { Height = 6, IsHitTestVisible = false };
    private readonly Border _playhead = new() { Width = 3, Height = BarHeight, CornerRadius = new CornerRadius(1), IsHitTestVisible = false };
    private readonly Shape _playIcon = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _play = new() { Width = 40, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _time = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _sum = new() { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _ticks = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private MediaElement? _media;
    private TimeSpan? _length;
    private double _at;
    private bool _opened;

    public SectionPicker()
    {
        StartHandle = Handle("Start of the section");
        EndHandle = Handle("End of the section");
        StartBox = Box("Start of the section");
        EndBox = Box("End of the section");
        Drags(StartHandle, () => Section.From.TotalSeconds, DragStart);
        Drags(EndHandle, () => End, DragEnd);
        Types(StartBox, SetStart);
        Types(EndBox, SetEnd);

        _screen.SetResourceReference(Border.BackgroundProperty, "Theme.Panel");
        _message.SetResourceReference(StyleProperty, "Muted");
        _track.SetResourceReference(Border.BackgroundProperty, "Theme.Control");
        _range.SetResourceReference(Border.BackgroundProperty, "Theme.Accent");
        _playhead.SetResourceReference(Border.BackgroundProperty, "Theme.Text");
        _time.SetResourceReference(StyleProperty, "Muted");
        _sum.SetResourceReference(StyleProperty, "Muted");
        _playIcon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Theme.Text");

        foreach (var line in new[] { _track, _range })
        {
            Canvas.SetTop(line, (BarHeight - line.Height) / 2);
        }
        foreach (var part in new UIElement[] { _track, _range, StartHandle, EndHandle, _playhead })
        {
            _bar.Children.Add(part);
        }
        _bar.SizeChanged += (_, _) => Place();
        _bar.IsEnabledChanged += (_, _) => Dim();
        Dim();
        _bar.MouseLeftButtonDown += (_, e) =>
        {
            _bar.CaptureMouse();
            GoTo(SecondAt(e.GetPosition(_bar).X));
        };
        _bar.MouseMove += (_, e) =>
        {
            if (_bar.IsMouseCaptured)
            {
                GoTo(SecondAt(e.GetPosition(_bar).X));
            }
        };
        _bar.MouseLeftButtonUp += (_, _) => _bar.ReleaseMouseCapture();

        _play.Content = _playIcon;
        _play.Click += (_, _) => Toggle();
        _ticks.Tick += (_, _) =>
        {
            if (_media is not null)
            {
                _at = _media.Position.TotalSeconds;
                Place();
            }
        };
        StartHere = Plain("Set Here", "Start the section at the moment shown");
        StartHere.Click += (_, _) => SetStart(_at);
        EndHere = Plain("Set Here", "End the section at the moment shown");
        EndHere.Click += (_, _) => SetEnd(_at);
        WholeVideo = Plain("Whole Video", "Read all of the video");
        WholeVideo.Margin = new Thickness(0);
        WholeVideo.Click += (_, _) => Use(VideoSection.Whole);

        var steps = new StackPanel { Orientation = Orientation.Horizontal, Children = { _play } };
        foreach (var (text, seconds) in new[] { ("−5 s", -5), ("−1 s", -1), ("+1 s", 1), ("+5 s", 5) })
        {
            var step = Plain(text, seconds < 0 ? $"Back {-seconds} s" : $"On {seconds} s");
            step.Click += (_, _) => GoTo(_at + seconds);
            steps.Children.Add(step);
        }
        DockPanel.SetDock(_time, Dock.Right);
        DockPanel.SetDock(WholeVideo, Dock.Right);
        var times = new StackPanel
        {
            Orientation = Orientation.Horizontal, Children = { Word("Start", 0), StartBox, StartHere, Word("End", 14), EndBox, EndHere },
        };
        _controls.Children.Add(_bar);
        _controls.Children.Add(new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { _time, steps } });
        _controls.Children.Add(new DockPanel { Margin = new Thickness(0, 10, 0, 0), Children = { WholeVideo, times } });
        _controls.Children.Add(_sum);
        Children.Add(new Grid { Children = { _screen, _message } });
        Children.Add(_controls);
        SizeChanged += (_, _) => _screen.Height = ActualWidth * 9 / 16;
        ShowPlaying(false);
        Refresh();
    }

    /// <summary>What is chosen.</summary>
    public VideoSection Section { get; private set; } = VideoSection.Whole;

    /// <summary>How long the video is; a section can be chosen once this is known.</summary>
    public TimeSpan? Length
    {
        get => _length;
        set
        {
            _length = value;
            _controls.IsEnabled = value is not null;
            Refresh();
        }
    }

    internal Thumb StartHandle { get; }

    internal Thumb EndHandle { get; }

    internal TextBox StartBox { get; }

    internal TextBox EndBox { get; }

    internal Button StartHere { get; }

    internal Button EndHere { get; }

    internal Button WholeVideo { get; }

    internal string Sum => _sum.Text;

    /// <summary>The second of the video now shown.</summary>
    internal double At => _at;

    // The last second that can be chosen, and the one the section ends at.
    private double Last => Math.Floor(_length?.TotalSeconds ?? 0);

    private double End => Section.To?.TotalSeconds ?? Last;

    /// <summary>Shows another video, whole.</summary>
    public void Open(string path)
    {
        Close();
        _at = 0;
        Length = null;
        Use(VideoSection.Whole);
        if (!File.Exists(path))
        {
            Say("The video can't be shown here.");
            return;
        }
        Say("Opening the video...");
        var media = _media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, IsMuted = true };
        media.MediaOpened += (_, _) =>
        {
            if (media == _media)
            {
                _opened = true;
                _play.IsEnabled = true;
                _message.Visibility = Visibility.Collapsed;
                GoTo(_at);
            }
        };
        media.MediaFailed += (_, e) =>
        {
            if (media == _media)
            {
                Trace.TraceWarning($"Couldn't show a video: {e.ErrorException?.Message}");
                Close();
                Say("Windows can't show this video here. The section can still be chosen by its times.");
            }
        };
        media.MediaEnded += (_, _) =>
        {
            if (media == _media)
            {
                Pause();
            }
        };
        _screen.Child = media;
        media.Source = new Uri(Path.GetFullPath(path));
        media.Play(); // opens it; Pause alone doesn't always
        media.Pause();
    }

    public void Pause()
    {
        _ticks.Stop();
        _media?.Pause();
        ShowPlaying(false);
    }

    /// <summary>Lets go of the file.</summary>
    public void Close()
    {
        Pause();
        (_opened, _play.IsEnabled) = (false, false);
        if (_media is { } media)
        {
            _media = null;
            media.Stop();
            media.Close();
            media.Source = null;
            _screen.Child = null;
        }
    }

    /// <summary>Shows a moment of the video.</summary>
    internal void GoTo(double seconds)
    {
        _at = Math.Clamp(seconds, 0, _length?.TotalSeconds ?? 0);
        if (_opened)
        {
            _media!.Position = TimeSpan.FromSeconds(_at);
        }
        Place();
    }

    internal void SetStart(double seconds) => Use(Section.StartingAt(seconds, _length?.TotalSeconds ?? 0));

    internal void SetEnd(double seconds) => Use(Section.EndingAt(seconds, _length?.TotalSeconds ?? 0));

    // A handle stops at the other one, and the picture goes along.
    internal void DragStart(double seconds)
    {
        SetStart(Math.Min(seconds, End - VideoSection.Shortest));
        GoTo(Section.From.TotalSeconds);
    }

    internal void DragEnd(double seconds)
    {
        SetEnd(Math.Max(seconds, Section.From.TotalSeconds + VideoSection.Shortest));
        GoTo(End);
    }

    private void Use(VideoSection section)
    {
        Section = section;
        Refresh();
    }

    private void Refresh()
    {
        if (_length is { } length)
        {
            var whole = VideoSection.Written(Last);
            StartBox.Text = VideoSection.Written(Section.From.TotalSeconds);
            EndBox.Text = VideoSection.Written(End);
            _sum.Text = Section == VideoSection.Whole ? $"The whole video is read, {whole}."
                : $"{VideoSection.Written(End - Section.From.TotalSeconds)} of {whole} is read. Nothing outside it gets into the graph.";
        }
        else
        {
            StartBox.Text = EndBox.Text = _sum.Text = "";
        }
        WholeVideo.IsEnabled = Section != VideoSection.Whole;
        Place();
    }

    // Puts the handles, the line between them and the moment shown where they belong.
    private void Place()
    {
        var width = Math.Max(0, _bar.ActualWidth - HandleWidth);
        double X(double seconds) => (HandleWidth / 2) + (Last > 0 ? width * Math.Clamp(seconds / Last, 0, 1) : 0);
        var (from, to) = (X(Section.From.TotalSeconds), _length is null ? X(0) + width : X(End));
        Canvas.SetLeft(_track, HandleWidth / 2);
        _track.Width = width;
        Canvas.SetLeft(_range, from);
        _range.Width = to - from;
        Canvas.SetLeft(StartHandle, from - (HandleWidth / 2));
        Canvas.SetLeft(EndHandle, to - (HandleWidth / 2));
        Canvas.SetLeft(_playhead, X(_at) - (_playhead.Width / 2));
        _time.Text = _length is null ? "" : $"{VideoSection.Written(Math.Floor(_at))} of {VideoSection.Written(Last)}";
    }

    private void Dim() => _bar.Opacity = _bar.IsEnabled ? 1 : 0.4;

    private double SecondAt(double x)
    {
        var width = _bar.ActualWidth - HandleWidth;
        return width > 0 ? Math.Clamp((x - (HandleWidth / 2)) / width, 0, 1) * Last : 0;
    }

    private void Toggle()
    {
        if (_ticks.IsEnabled)
        {
            Pause();
            return;
        }
        if (!_opened)
        {
            return;
        }
        if (_at >= Last)
        {
            _at = Section.From.TotalSeconds;
        }
        _media!.Play();
        _media.Position = TimeSpan.FromSeconds(_at); // the first Play, also the first after the end, starts at 0
        _ticks.Start();
        ShowPlaying(true);
    }

    private void ShowPlaying(bool playing)
    {
        _playIcon.Data = Geometry.Parse(playing ? PauseIcon : PlayIcon);
        _play.ToolTip = playing ? "Pause" : "Play, without sound";
        AutomationProperties.SetName(_play, playing ? "Pause" : "Play");
    }

    private void Say(string text)
    {
        _message.Text = text;
        _message.Visibility = Visibility.Visible;
    }

    private static Thumb Handle(string name)
    {
        var handle = new Thumb { Width = HandleWidth, Height = BarHeight, Template = HandleTemplate, Cursor = Cursors.SizeWE, Focusable = true, FocusVisualStyle = null };
        AutomationProperties.SetName(handle, name);
        handle.ToolTip = $"{name}: drag it, or use the arrow keys";
        return handle;
    }

    private void Drags(Thumb handle, Func<double> now, Action<double> set)
    {
        var grabbed = 0.0; // how far beside its middle
        handle.DragStarted += (_, _) =>
        {
            Pause();
            handle.Focus();
            grabbed = Mouse.GetPosition(_bar).X - Canvas.GetLeft(handle) - (HandleWidth / 2);
        };
        handle.DragDelta += (_, _) => set(SecondAt(Mouse.GetPosition(_bar).X - grabbed));
        handle.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right)
            {
                set(now() + (e.Key == Key.Left ? -1 : 1));
                e.Handled = true;
            }
        };
    }

    private static TextBox Box(string name)
    {
        var box = new TextBox { Width = 66, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Minutes and seconds, such as 2:10" };
        AutomationProperties.SetName(box, name);
        return box;
    }

    // What was typed counts once the box is left or Enter is pressed; what isn't a time is put back.
    private void Types(TextBox box, Action<double> set)
    {
        box.LostKeyboardFocus += (_, _) => Typed();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Typed();
                e.Handled = true;
            }
        };

        void Typed()
        {
            var shown = box == StartBox ? VideoSection.Written(Section.From.TotalSeconds) : VideoSection.Written(End);
            if (_length is null || box.Text == shown)
            {
                return;
            }
            if (VideoSection.Typed(box.Text) is { } seconds)
            {
                set(seconds);
                GoTo(box == StartBox ? Section.From.TotalSeconds : End);
            }
            Refresh();
        }
    }

    private static Button Plain(string text, string tip) =>
        new() { Content = text, ToolTip = tip, Height = 28, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Word(string text, double left) =>
        new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(left, 0, 8, 0) };
}
