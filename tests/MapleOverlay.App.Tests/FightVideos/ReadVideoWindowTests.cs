using System.IO;
using System.Windows;
using System.Windows.Threading;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.FightVideos;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.Tests.FightVideos;

public class ReadVideoWindowTests
{
    private readonly List<SavedFight> _kept = [];
    private readonly List<string> _asked = [];

    [Fact]
    public void Reads_a_video_and_hands_over_its_fight_with_its_place_in_it() => StaThread.Run(() =>
    {
        DrawnVideo? opened = null;
        var window = Window(_ => opened = new DrawnVideo(10).WithDamage());
        Assert.False(window.Start.IsEnabled);
        Finish(window.UseAsync(Path.Combine("videos", "2026-03-10 14-35-10.mp4")));
        Assert.True(window.Start.IsEnabled);

        Finish(window.ReadAsync());

        var fight = Assert.Single(_kept);
        Assert.Equal(Path.Combine("videos", "2026-03-10 14-35-10.mp4"), fight.Recording);
        Assert.InRange(fight.RecordingStart!.Value, 0, 1);
        Assert.Equal(new DateTime(2026, 3, 10, 14, 35, 10), fight.StartedUtc.LocalDateTime, TimeSpan.FromSeconds(1));
        Assert.Equal("1 fight saved.", window.Status);
        Assert.True(opened!.IsClosed);
        Assert.True(window.Start.IsEnabled);
        window.Close();
    });

    [Fact]
    public void Slots_are_picked_from_any_moment_of_the_video() => StaThread.Run(() =>
    {
        var window = Window(_ => new DrawnVideo(4).WithDamage());
        var (prompts, began) = (new List<string>(), new List<double>());
        window.SetUp = setup =>
        {
            Finish(setup.Showing);
            prompts.Add(setup.Prompt);
            began.Add(setup.At.TotalSeconds);
            setup.Fine.Value = 3; // to a cleaner picture
            if (prompts.Count == 1)
            {
                setup.Press(935, 655);
            }
            else
            {
                setup.DrawArea(new PixelRect(840, 0, 440, 180));
                setup.BoxRing();
                setup.Press(1241, 93);
                Finish(setup.Showing);
                setup.UseIcon();
            }
            Finish(setup.Showing);
            setup.Close();
            return setup.Setup;
        };
        window.SlotsChoice.IsChecked = true;
        Assert.All(window.SlotButtons, b => Assert.False(b.IsEnabled)); // no video yet
        Finish(window.UseAsync("a.mp4"));
        Assert.False(window.Start.IsEnabled); // none picked

        Click(0);
        Wait(() => window.Start.IsEnabled);
        Click(4);
        Wait(() => prompts.Count == 2 && window.SlotButtons[4].Content is System.Windows.Controls.Image);

        Assert.Equal(["Click the Slot of \"Burst\" Below", "Drag a Box Around Your Buffs"], prompts);
        Assert.Equal([2, 3], began); // it goes on where it was left
        Assert.IsType<System.Windows.Controls.Image>(window.SlotButtons[0].Content);
        Assert.Equal("+", window.SlotButtons[1].Content);
        Finish(window.ReadAsync());
        Assert.NotEmpty(Assert.Single(_kept).Damage);

        Finish(window.UseAsync("b.mp4")); // another video may have another bar
        Assert.False(window.Start.IsEnabled);
        window.Close();

        void Click(int which) => window.SlotButtons[which].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    });

    [Fact]
    public void A_characters_setup_is_asked_for() => StaThread.Run(() =>
    {
        var window = Window(_ => new DrawnVideo(3).WithDamage());
        Finish(window.UseAsync("a.mp4"));
        window.CharacterChoice.IsChecked = true;

        Finish(window.ReadAsync());

        Assert.Equal(["two"], _asked);
        window.Close();
    });

    [Fact]
    public void Says_why_nothing_came_of_it() => StaThread.Run(() =>
    {
        var window = Window(path => path switch
        {
            "none.mp4" => new DrawnVideo(3, DrawnVideo.NoUi),
            _ => throw new VideoException("Can't be played."),
        });
        Finish(window.UseAsync("broken.mp4"));
        Finish(window.ReadAsync());
        Assert.Equal("Can't be played.", window.Status);

        Finish(window.UseAsync("none.mp4"));
        Finish(window.ReadAsync());
        Assert.StartsWith("No fight found", window.Status);
        Assert.Empty(_kept);
        window.Close();
    });

    [Fact]
    public void Cancel_stops_the_reading_and_keeps_nothing() => StaThread.Run(() =>
    {
        using var reached = new ManualResetEventSlim();
        var window = Window(_ => new DrawnVideo(36000) { Shown = at => { if (at.TotalSeconds > 5) { reached.Set(); } } });
        Finish(window.UseAsync("long.mp4"));
        var reading = window.ReadAsync();
        Assert.Equal("Cancel", window.Cancel.Content);
        Assert.False(window.Start.IsEnabled);
        Wait(() => reached.IsSet);

        window.Cancel.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Finish(reading);

        Assert.StartsWith("Cancelled", window.Status);
        Assert.Equal("Close", window.Cancel.Content);
        Assert.Empty(_kept);
        window.Close();
    });

    [Fact]
    public void Only_the_chosen_section_is_read() => StaThread.Run(() =>
    {
        var window = Window(_ => new DrawnVideo(20).WithDamage());
        Finish(window.UseAsync("2026-03-10 14-35-10.mp4"));
        Assert.Equal(VideoSection.Whole, window.Section.Section);
        window.Section.SetStart(3);
        window.Section.SetEnd(9);

        Finish(window.ReadAsync());

        var fight = Assert.Single(_kept);
        Assert.InRange(fight.RecordingStart!.Value, 3, 4);
        Assert.InRange(fight.RecordingStart!.Value + fight.Seconds, 8, 9);
        Assert.Equal(new DateTime(2026, 3, 10, 14, 35, 13), fight.StartedUtc.LocalDateTime, TimeSpan.FromSeconds(1));
        Assert.Equal("1 fight saved. It was already going at the section's start and was still going at its end: only the part in between is saved.", window.Status);

        window.Section.SetStart(12); // once more, for another part
        Finish(window.ReadAsync());
        Assert.InRange(_kept[1].RecordingStart!.Value, 12, 13);
        Assert.Equal("1 fight saved. It was already going at the section's start: only the part after that is saved.", window.Status);

        Finish(window.UseAsync("b.mp4"));
        Assert.Equal(VideoSection.Whole, window.Section.Section);
        window.Close();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(2)] // also where a section doesn't start with the video
    public void Each_fight_of_a_video_is_linked_at_its_own_place(double from) => StaThread.Run(() =>
    {
        // A boss from 4 to 10 s and again from 30 s on.
        var window = Window(_ => new DrawnVideo(40, DrawnVideo.NoBossBar)
            .Put(4, 0, 0, DrawnVideo.BossBar).Put(10, 0, 0, DrawnVideo.NoBossBar).Put(30, 0, 0, DrawnVideo.BossBar));
        Finish(window.UseAsync("2026-03-10 14-35-10.mp4"));
        window.Section.SetStart(from);

        Finish(window.ReadAsync());

        Assert.Equal(2, _kept.Count);
        Assert.All(_kept, f => Assert.Equal("2026-03-10 14-35-10.mp4", f.Recording));
        Assert.InRange(_kept[0].RecordingStart!.Value, 4, 5);
        Assert.InRange(_kept[1].RecordingStart!.Value, 30, 31);
        Assert.StartsWith("2 fights saved", window.Status);
        window.Close();
    });

    [Fact]
    public void Says_which_of_several_fights_are_cut()
    {
        var fight = new SavedFight { Kind = FightKind.Boss, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = 60 };
        var two = new FightVideoResult([fight, fight], true, true);
        Assert.Equal("", ReadVideoWindow.Cut(two));
        Assert.StartsWith(" The first was already going", ReadVideoWindow.Cut(two with { CutAtStart = true }));
        Assert.StartsWith(" The last was still going", ReadVideoWindow.Cut(two with { CutAtEnd = true }));
        Assert.Equal(
            " The first was already going at the section's start, and the last was still going at its end: only their parts inside the section are saved.",
            ReadVideoWindow.Cut(two with { CutAtStart = true, CutAtEnd = true }));
    }

    [Theory]
    [InlineData(0.01, 60, "Reading... 1%")]
    [InlineData(0.5, 2, "Reading... 50%")]
    [InlineData(0.5, 30, "Reading... 50%, less than a minute left")]
    [InlineData(0.25, 60, "Reading... 25%, about 3 min left")]
    public void Tells_how_long_it_will_take(double share, double seconds, string expected) =>
        Assert.Equal(expected, ReadVideoWindow.TimeLeft(share, TimeSpan.FromSeconds(seconds)));

    private ReadVideoWindow Window(Func<string, IVideoSource> open)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        return new ReadVideoWindow(
            [("one", "One"), ("two", "Two")], "two",
            path => new FightVideoJob(
                path, open, new CalibrationProfileStore(Path.Combine(Path.GetTempPath(), "MapleOverlayTests", "none")), new CalibrationSettings(), null,
                TimeSpan.FromSeconds(15), TimeSpan.Zero),
            id =>
            {
                _asked.Add(id);
                return FightVideoSetup.DamageOnly;
            },
            fights =>
            {
                _kept.AddRange(fights);
                return Task.CompletedTask;
            });
    }

    private static void Finish(Task task)
    {
        Wait(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private static void Wait(Func<bool> until)
    {
        var limit = DateTime.UtcNow.AddSeconds(60);
        while (!until())
        {
            Assert.True(DateTime.UtcNow < limit, "It took too long.");
            var frame = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
    }
}
