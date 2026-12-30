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
        window.Use(Path.Combine("videos", "2026-03-10 14-35-10.mp4"));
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
    public void Slots_are_picked_from_a_picture_of_the_video() => StaThread.Run(() =>
    {
        var window = Window(_ => new DrawnVideo(4).WithDamage());
        VideoSlots? shown = null;
        SlotPickRequest? asked = null;
        window.PickSlot = (request, slots) =>
        {
            (asked, shown) = (request, slots);
            var slot = new QuickslotSlot(0, request.Taken.Count);
            return new PickedSlot(slot, slots.Pictures[slot]);
        };
        window.SlotsChoice.IsChecked = true;
        Assert.All(window.SlotButtons, b => Assert.False(b.IsEnabled)); // no video yet
        window.Use("a.mp4");
        Assert.False(window.Start.IsEnabled); // none picked

        window.SlotButtons[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Wait(() => asked is not null && window.Start.IsEnabled);
        Assert.Equal((15, 30), (shown!.Columns, shown.Pictures.Count));
        Assert.Empty(asked!.Taken);

        window.SlotButtons[2].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal([new QuickslotSlot(0, 0)], asked.Taken);

        window.Use("b.mp4"); // another video may have another bar
        Assert.False(window.Start.IsEnabled);
        window.Close();
    });

    [Fact]
    public void A_characters_setup_is_asked_for() => StaThread.Run(() =>
    {
        var window = Window(_ => new DrawnVideo(3).WithDamage());
        window.Use("a.mp4");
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
        window.Use("broken.mp4");
        Finish(window.ReadAsync());
        Assert.Equal("Can't be played.", window.Status);

        window.Use("none.mp4");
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
        window.Use("long.mp4");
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
