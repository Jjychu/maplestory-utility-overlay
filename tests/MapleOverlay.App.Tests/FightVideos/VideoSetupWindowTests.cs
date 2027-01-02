using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.FightVideos;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Vision.BossBar;

namespace MapleOverlay.App.Tests.FightVideos;

/// <summary>Setting up what to look for on a video's own pictures. With MAPLEOVERLAY_RENDER_DIR set, pictures of the windows are saved there.</summary>
public class VideoSetupWindowTests
{
    private static readonly QuickslotBarSetup Bar = new(QuickslotAlignment.Left, 15);
    private const string Origin = RecordedSkill.OriginId;

    [Fact]
    public void Skills_buffs_and_the_bind_are_picked_on_the_picture() => StaThread.Run(() =>
    {
        var window = Window(Bar);
        Render(window, "1-opened");

        window.PickSlot(Origin, "Origin");
        window.Press(900, 655); // upper row, sixth slot
        Assert.Equal("", window.Prompt);
        window.AddSkills();
        Assert.Equal("Click the Skills to Add Below", window.Prompt);
        Render(window, "2-adding-skills");
        window.Press(935, 655);
        window.Press(970, 655);
        window.Press(970, 655); // and away again
        window.Press(10, 10); // no slot there
        window.BoxIcon("x", "x"); // ends the adding

        Assert.Equal([new QuickslotSlot(0, 5), new QuickslotSlot(0, 6)], window.Setup.Skills.Select(s => s.Slot));
        Assert.Equal((Origin, 32, 32), (window.Setup.Skills[0].Id, window.Setup.Skills[0].Picture.Width, window.Setup.Skills[0].Picture.Height));

        window.AddBuff();
        Assert.StartsWith("Drag a box around", window.Hint);
        window.DrawArea(new PixelRect(840, 0, 440, 180));
        window.DrawArea(new PixelRect(708, 556, 138, 72), favorites: true);
        Assert.Equal((840, 708), (window.Setup.BuffArea!.Value.X, window.Setup.Favorites!.Value.X));
        window.BoxIcon(window.Setup.Buffs[0].Id, window.Setup.Buffs[0].Name);
        Render(window, "3-before-boxing-a-buff");
        Assert.Equal("Click the Icon of \"Buff 1\"", window.Prompt);
        window.Press(1241, 93);
        Assert.Equal("", window.Prompt);
        Render(window, "3-boxing-a-buff");
        window.UseIcon();
        window.BoxIcon(BossBindDetector.IconId, "Bind");
        window.Press(293, 38);
        window.UseIcon();

        Assert.Equal(new PixelRect(1225, 77, 32, 32), window.Setup.Buffs[0].Box);
        Assert.Equal(32, window.Setup.Bind?.Picture?.Width);
        Assert.Equal("2 skills, 1 buff, the bind", window.Setup.Describe());
        Render(window, "4-set-up");
        window.Close();
    });

    [Fact]
    public void A_slot_is_only_picked_once() => StaThread.Run(() =>
    {
        var window = Window(Bar);
        window.PickSlot(Origin, "Origin");
        window.Press(900, 655);
        window.PickSlot(RecordedSkill.AscentId, "Ascent");
        window.Press(900, 655);

        Assert.Equal("That slot is already picked for \"Origin\".", window.Hint);
        Assert.Equal(Origin, Assert.Single(window.Setup.Skills).Id);
        window.Close();
    });

    [Fact]
    public void A_bar_that_was_not_found_is_set_by_hand() => StaThread.Run(() =>
    {
        var window = Window(null);
        window.PickSlot(Origin, "Origin");
        window.Press(900, 655);
        Assert.Empty(window.Setup.Skills);
        Render(window, "5-no-bar");

        window.SetBar(Bar, UiLayout.DefaultUi);
        Idle();
        window.PickSlot(Origin, "Origin");
        window.Press(900, 655);

        Assert.Equal(new QuickslotSlot(0, 5), Assert.Single(window.Setup.Skills).Slot);
        window.Close();
    });

    [Fact]
    public void The_choice_opens_it_with_the_bar_of_the_video() => StaThread.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var none = new CalibrationProfileStore(Path.Combine(Path.GetTempPath(), "MapleOverlayTests", "none"));
        var window = new ReadVideoWindow([("one", "One")], "one",
            path => new FightVideoJob(path, _ => new DrawnVideo(4), none, new CalibrationSettings(), null, TimeSpan.FromSeconds(15), TimeSpan.Zero),
            _ => FightVideoSetup.DamageOnly, _ => Task.CompletedTask);
        OwnVideoSetup? given = null;
        window.SetUp = setup =>
        {
            given = setup.Setup;
            setup.Close();
            return given with { Skills = [new VideoSkill(Origin, "Origin", new QuickslotSlot(0, 5), new TemplateImage(1, 1, new byte[4]))] };
        };
        Finish(window.UseAsync("a.mp4"));
        Finish(window.SetUpAsync());

        Assert.Equal(Bar, given?.Bar);
        Assert.Equal("Looks for 1 skill.", window.OwnSummary);
        Render(window, "0-read-a-video", new Size(934, 0));
        window.Close();
    });

    [Fact]
    public void A_fight_is_read_with_it_and_the_next_video_begins_with_it() => StaThread.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var folder = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
        var kept = new List<SavedFight>();
        var window = new ReadVideoWindow([("one", "One")], "one",
            path => new FightVideoJob(path, _ => new DrawnVideo(4).WithDamage(), new CalibrationProfileStore(Path.Combine(folder, "calibration")), new CalibrationSettings(), null, TimeSpan.FromSeconds(15), TimeSpan.Zero),
            _ => FightVideoSetup.DamageOnly, fights =>
            {
                kept.AddRange(fights);
                return Task.CompletedTask;
            }, new OwnVideoSetupStore(Path.Combine(folder, "video-setups")));
        OwnVideoSetup? given = null;
        window.SetUp = setup =>
        {
            Finish(setup.Showing);
            given = setup.Setup;
            setup.PickSlot(Origin, "Origin");
            setup.Press(900, 655);
            setup.Close();
            return setup.Setup;
        };
        Finish(window.UseAsync("a.mp4"));
        window.OwnChoice.IsChecked = true;
        Assert.False(window.Start.IsEnabled); // nothing set up
        Finish(window.SetUpAsync());
        Assert.Empty(given!.Skills);
        Assert.True(window.Start.IsEnabled);

        Finish(window.ReadAsync());

        Assert.NotEmpty(Assert.Single(kept).Damage);
        Assert.Equal("1 fight saved.", window.Status);
        Assert.False(Directory.Exists(Path.Combine(folder, "calibration")));

        Finish(window.UseAsync("b.mp4"));
        Assert.False(window.Start.IsEnabled); // to be looked over for this one first
        Finish(window.SetUpAsync());
        Assert.Equal(Origin, Assert.Single(given.Skills).Id);
        window.Close();
        Directory.Delete(folder, recursive: true);
    });

    [Fact]
    public void It_plays_and_goes_on_picture_by_picture() => StaThread.Run(() =>
    {
        var window = Window(Bar);
        Assert.Equal(130, window.At.TotalSeconds, 2);
        Assert.Equal((128.5, 131.5), (window.Fine.Minimum, window.Fine.Maximum));

        window.StepPicture(1);
        Finish(window.Showing);
        Assert.InRange(window.At.TotalSeconds, 130.001, 130.02);
        window.Fine.Value = 130.5;
        Finish(window.Showing);
        Assert.Equal((130.5, 128.5), (window.At.TotalSeconds, window.Fine.Minimum)); // it stays under the mouse

        window.TogglePlay();
        Finish(Until(() => window.At.TotalSeconds > 130.8));
        Assert.True(window.IsPlaying);
        window.PickSlot(Origin, "Origin");
        window.Press(900, 655); // stops it, and is done once the picture is there
        Finish(Until(() => window.Setup.Skills.Count > 0));
        Assert.False(window.IsPlaying);
        window.Close();

        static async Task Until(Func<bool> isSo)
        {
            while (!isSo())
            {
                await Task.Delay(10);
            }
        }
    });

    [Fact]
    public void For_the_main_skills_alone_it_has_nothing_else_and_begins_with_the_one_asked_for() => StaThread.Run(() =>
    {
        var window = Window(Bar, pick: DamageGraphModule.BurstSkillId);
        Assert.Equal("Click the Slot of \"Burst\" Below", window.Prompt);
        Render(window, "6-three-slots");
        window.Press(900, 655);

        Assert.Equal("", window.Prompt);
        Assert.Equal(DamageGraphModule.BurstSkillId, Assert.Single(window.Setup.Skills).Id);

        window.PickSlot(RecordedSkill.AscentId, "Ascent");
        window.Press(970, 655);
        Assert.Equal(RecordedSkill.AscentId, Assert.Single(window.Setup.ToReading().Charges).Id);

        window.DrawArea(new PixelRect(708, 556, 138, 72));
        window.BoxRing();
        Assert.Equal("Click the Icon of \"Ring of Restraint\"", window.Prompt);
        window.Press(1241, 93);
        window.UseIcon();
        Assert.StartsWith("\"Ring of Restraint\" is outside the areas", window.Hint);
        window.DrawArea(new PixelRect(840, 0, 440, 180));
        Render(window, "7-ring");
        Assert.Equal((OwnVideoSetup.RingId, "Ring of Restraint"), (window.Setup.Buffs[0].Id, window.Setup.Buffs[0].Name));
        Assert.Equal(OwnVideoSetup.RingId, Assert.Single(window.Setup.ToReading().Buffs).Id);
        window.Close();
    });

    private static VideoSetupWindow Window(QuickslotBarSetup? bar, string? pick = null)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var window = new VideoSetupWindow(
            new OwnVideoSetup { UiScale = UiLayout.DefaultUi, Bar = bar }, TimeSpan.FromSeconds(600), TimeSpan.FromSeconds(130),
            new VideoPictures(() => new DrawnVideo(600), VideoSection.Whole, UiLayout.DefaultUi), pick: pick);
        Finish(window.Showing);
        return window;
    }

    private static void Idle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Finish(Task task)
    {
        var limit = DateTime.UtcNow.AddSeconds(60);
        while (!task.IsCompleted)
        {
            Assert.True(DateTime.UtcNow < limit, "It took too long.");
            Idle();
            Thread.Sleep(5);
        }
        task.GetAwaiter().GetResult();
    }

    private static void Render(Window window, string name, Size? to = null)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        if (window.TryFindResource("Theme.Bg") is null)
        {
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
            window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        }
        var root = (FrameworkElement)window.Content;
        var size = to ?? new Size(1164, 701);
        root.Measure(size.Height > 0 ? size : new Size(size.Width, double.PositiveInfinity));
        Idle();
        root.Measure(size.Height > 0 ? size : new Size(size.Width, double.PositiveInfinity));
        size = size.Height > 0 ? size : new Size(size.Width, root.DesiredSize.Height + 40);
        for (var pass = 0; pass < 2; pass++) // the picture is fitted to the room it was given
        {
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            Idle();
        }
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("Theme.Bg"), null, new Rect(size));
        }
        picture.Render(back);
        picture.Render(root);
        Directory.CreateDirectory(folder);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
