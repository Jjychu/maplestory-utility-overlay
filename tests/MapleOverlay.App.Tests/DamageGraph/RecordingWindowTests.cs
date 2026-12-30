using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Features.DamageGraph.Video;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>
/// The player of a fight's video, without a real video: empty files stand in and the test says when they are open. With
/// MAPLEOVERLAY_RENDER_DIR set, pictures of the window are saved there.
/// </summary>
public class RecordingWindowTests
{
    [Theory]
    [InlineData(0, 30, 600.0, 30)]
    [InlineData(20, -10, 600.0, 10)]
    [InlineData(5, -10, 600.0, 0)]
    [InlineData(500, 200, 600.0, 600)]
    [InlineData(500, 200, null, 700)]
    public void A_moment_of_the_fight_is_found_in_the_video(double fight, double start, double? length, double video) =>
        Assert.Equal(video, RecordingPlayer.ToVideo(fight, start, length));

    [Theory]
    [InlineData(72, 30.0, 42.0)]
    [InlineData(29.97, 30.0, 0.0)]
    [InlineData(29, 30.0, null)]
    [InlineData(130.02, 30.0, 100.0)]
    [InlineData(131, 30.0, null)]
    [InlineData(5, -10.0, 15.0)]
    [InlineData(50, null, null)]
    public void A_second_of_the_video_is_a_moment_of_the_fight_only_inside_it(double video, double? start, double? fight) =>
        Assert.Equal(fight, RecordingPlayer.ToFight(video, start, 100));

    [Fact]
    public void The_fights_part_of_the_video_stays_in_it_and_the_time_says_both()
    {
        Assert.Equal((30, 100, 470), RecordingWindow.Parts(30, 100, 600));
        Assert.Equal((0, 90, 510), RecordingWindow.Parts(-10, 100, 600));
        Assert.Equal((550, 50, 0), RecordingWindow.Parts(550, 100, 600));
        Assert.Equal("0:42 of the fight, 3:17 in the video", RecordingPlayer.Written(197.6, 155, 300));
        Assert.Equal("Before the fight, 0:10 in the video", RecordingPlayer.Written(10, 155, 300));
        Assert.Equal("After the fight, 9:00 in the video", RecordingPlayer.Written(540, 155, 300));
        Assert.Equal("3:17 in the video", RecordingPlayer.Written(197, null, 300));
    }

    [Fact]
    public void A_missing_file_is_said_so_and_cannot_be_opened_elsewhere() => StaThread.Run(() =>
    {
        var window = Window();
        double? shown = 1;
        window.Player.At += at => shown = at;
        const string path = @"Q:\Videos\2026-03-10 14-35-10.mp4";

        window.Player.Open(path, 30, 100, "Invented boss");
        Render(window, "74-recording-missing");

        Assert.Equal((path, "Recording: Invented boss", (double?)null), (window.Player.Path, window.Title, shown));
        Assert.Contains(All<TextBlock>(window), t => t.Text.StartsWith("The video file wasn't found", StringComparison.Ordinal));
        Assert.Equal(Visibility.Collapsed, Button(window, "Open in your video player").Visibility);
        Assert.False(Button(window, "The fight starts here").IsEnabled);
        Assert.False(window.Player.Pressed(Key.Space));
        window.Close();
    });

    [Fact]
    public void A_file_windows_cannot_play_can_be_opened_elsewhere_only_if_it_is_a_video() => StaThread.Run(() =>
    {
        using var folder = new TempFolder();
        foreach (var (name, offered) in new[] { ("fight.MKV", true), ("fight.exe", false) })
        {
            var window = Window();
            window.Player.Open(folder.File(name), null, 100, "Invented boss");

            window.Player.Failed();
            Arrange(window);

            Assert.Contains(All<TextBlock>(window), t => t.Text.StartsWith("Windows can't play", StringComparison.Ordinal));
            Assert.Equal(offered ? Visibility.Visible : Visibility.Collapsed, Button(window, "Open in your video player").Visibility);
            window.Close();
        }
    });

    [Fact]
    public void A_moment_asked_for_before_the_video_is_open_is_gone_to_once_it_is() => StaThread.Run(() =>
    {
        using var folder = new TempFolder();
        var window = Window();
        var shown = new List<double?>();
        window.Player.At += shown.Add;

        window.Player.GoTo(5);
        window.Player.Open(folder.File("fight.mp4"), 30, 100, "Invented boss");
        window.Player.GoTo(42);
        Assert.Empty(shown);
        window.Player.Opened(600);

        Assert.Equal((72, 42), (window.Player.VideoSeconds, shown[^1]));
        window.Player.GoTo(10);
        Assert.Equal((40, 10), (window.Player.VideoSeconds, shown[^1]));
        Assert.True(window.Player.Pressed(Key.Right));
        Assert.Equal((45, 15), (window.Player.VideoSeconds, shown[^1]));
        Click(Button(window, "−5 s"));
        Assert.Equal((40, 10), (window.Player.VideoSeconds, shown[^1]));
        All<Slider>(window).Single(s => Name(s) == "Position in the video").Value = 5;
        Assert.Equal((5, (double?)null), (window.Player.VideoSeconds, shown[^1]));

        window.Player.Open(folder.File("other.mp4"), 30, 100, "Another");
        window.Player.Opened(600);
        Assert.Equal((30, 0), (window.Player.VideoSeconds, shown[^1])); // a video opens at the fight's start
        window.Player.Close();
        Assert.Null(shown[^1]);
    });

    [Fact]
    public void The_player_says_where_the_fight_starts() => StaThread.Run(() =>
    {
        using var folder = new TempFolder();
        var window = Window();
        var shown = new List<double?>();
        var starts = new List<double>();
        window.Player.At += shown.Add;
        window.Player.StartSet += starts.Add;
        window.Player.Open(folder.File("fight.mp4"), null, 100, "Invented boss");
        window.Player.Opened(600);
        var hint = All<TextBlock>(window).Single(t => t.Text.StartsWith("Where the fight starts", StringComparison.Ordinal));
        Assert.Equal((0, (double?)null, Visibility.Visible), (window.Player.VideoSeconds, shown[^1], hint.Visibility));
        window.Player.GoTo(50); // nowhere to go to yet
        Assert.Equal(0, window.Player.VideoSeconds);
        All<Slider>(window).Single(s => Name(s) == "Position in the video").Value = 155;

        Click(Button(window, "The fight starts here"));

        Assert.Equal([155], starts);
        Assert.Equal((0, Visibility.Collapsed), (shown[^1], hint.Visibility));
        window.Player.GoTo(42);
        Assert.Equal((197, 42), (window.Player.VideoSeconds, shown[^1]));
        Render(window, "73-recording");
        window.Close();
    });

    [Fact]
    public void Everything_fits_in_the_smallest_window() => StaThread.Run(() =>
    {
        using var folder = new TempFolder();
        var window = Window();
        window.Player.Open(folder.File("fight.mp4"), null, 3000, "Invented boss");
        window.Player.Opened(36000);
        var size = new Size(window.MinWidth - 16, window.MinHeight - 39);

        Render(window, "75-recording-smallest", size);

        var root = (FrameworkElement)window.Content;
        foreach (var element in All<FrameworkElement>(window).Where(e => e is ButtonBase or Slider or ComboBox))
        {
            if (element.IsVisible || element.ActualWidth > 0)
            {
                var area = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
                Assert.True(area.Left >= 0 && area.Right <= size.Width && area.Bottom <= size.Height, $"{Name(element)} {area}");
            }
        }
        window.Close();
    });

    private static RecordingWindow Window()
    {
        var window = new RecordingWindow(new RecordingPlayer());
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        return window;
    }

    private static Size Arrange(Window window, Size? to = null)
    {
        var root = (FrameworkElement)window.Content;
        var size = to ?? new Size(944, 601);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        return size;
    }

    private static void Render(Window window, string name, Size? to = null)
    {
        var size = Arrange(window, to);
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("Theme.Bg"), null, new Rect(size));
        }
        picture.Render(back);
        picture.Render((Visual)window.Content);
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(folder, $"{name}.png"));
            png.Save(file);
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string Name(DependencyObject element) => System.Windows.Automation.AutomationProperties.GetName(element);

    private static Button Button(DependencyObject from, string content) => All<Button>(from).Single(b => Equals(b.Content, content));

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    private sealed class TempFolder : IDisposable
    {
        private readonly string _path = Directory.CreateTempSubdirectory("recording").FullName;

        /// <summary>An empty file of that name.</summary>
        public string File(string name)
        {
            var path = Path.Combine(_path, name);
            System.IO.File.WriteAllBytes(path, []);
            return path;
        }

        public void Dispose() => Directory.Delete(_path, recursive: true);
    }
}
