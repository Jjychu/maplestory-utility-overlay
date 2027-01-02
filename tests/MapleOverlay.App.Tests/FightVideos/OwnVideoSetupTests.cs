using System.IO;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.FightVideos;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.Tests.FightVideos;

/// <summary>What was set up on a video's own pictures is read and remembered, apart from the calibration.</summary>
public sealed class OwnVideoSetupTests : IDisposable
{
    private static readonly QuickslotBarSetup Bar = new(QuickslotAlignment.Left, 15), Other = new(QuickslotAlignment.Right, 12);
    private static readonly PixelRect BuffBox = new(1225, 77, 32, 32), BindBox = new(277, 22, 32, 32), Area = new(840, 0, 440, 180);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_buff_and_the_bind_boxed_in_the_video_are_found_without_a_calibration(bool enlarged)
    {
        var job = Job(_ => Comes(enlarged)); // one each, as the pictures go on being got ready while it is read
        var layout = await job.LayoutAsync(VideoSection.Whole);
        using var pictures = job.Pictures(VideoSection.Whole, layout.UiScale);
        var picture = (await pictures.FrameAsync(TimeSpan.FromSeconds(2)))?.Image;
        // The scene is drawn in the middle of the bigger game.
        var aside = enlarged ? (1366 - 1280) / 2 : 0;
        Assert.Equal(enlarged ? new PixelSize(1366, 768) : new PixelSize(1280, 720), picture?.Size);
        PixelRect At(PixelRect box) => box with { X = box.X + aside };
        var setup = new OwnVideoSetup
        {
            UiScale = layout.UiScale, Bar = layout.Bar, Size = picture!.Size, BuffArea = At(Area),
            Buffs = [new("damage-graph-buff-video-1", "My Buff", At(BuffBox), picture.Crop(At(BuffBox)))],
            Bind = new(KnownIcons.BossBind, "Bind", At(BindBox), picture.Crop(At(BindBox))),
        };

        var result = await job.ReadAsync(VideoSection.Whole, setup.ToReading(), new(setup.UiScale, setup.Bar), new Progress<double?>(), default);

        var fight = Assert.Single(result.Fights);
        Assert.False(result.NoIcons);
        Assert.Equal("My Buff", fight.Names["damage-graph-buff-video-1"]);
        Assert.Equal(setup.Buffs[0].Picture!.Pixels.ToArray(), fight.Pictures!["damage-graph-buff-video-1"].Bgra);
        Assert.Equal([KnownIcons.BossBind, "damage-graph-buff-video-1"], fight.Pictures.Keys.Order(StringComparer.Ordinal)); // drawn in the graph
        Assert.InRange(InVideo(FightMarkTypes.BuffAppeared), 1, 2);
        Assert.InRange(InVideo(FightMarkTypes.BuffDisappeared), 3.5, 5);
        Assert.InRange(InVideo(FightMarkTypes.BindAppeared), 1, 2);
        Assert.False(Directory.Exists(_folder)); // nothing was calibrated by it

        double InVideo(string type) => fight.RecordingStart!.Value + Assert.Single(fight.Marks, m => m.Type == type).Seconds;
    }

    [Fact]
    public void Skills_are_recorded_under_their_own_ids()
    {
        var picture = new TemplateImage(1, 1, new byte[4]);
        var reading = new OwnVideoSetup
        {
            UiScale = UiLayout.DefaultUi,
            Skills =
            [
                new(DamageGraphModule.BurstSkillId, "Burst", new(0, 5), picture), new(RecordedSkill.OriginId, "Origin", new(0, 6), picture),
                new(RecordedSkill.AscentId, "Ascent", new(0, 7), picture, HasCharges: true), new("damage-graph-video-1", "Mine", new(1, 1), picture, HasCharges: true, MostCharges: 5),
            ],
        }.ToReading();

        Assert.Equal([(DamageGraphModule.BurstSkillId, true), (RecordedSkill.OriginId, false)], reading.Quickslots.Select(q => (q.SkillId, q.NoFlash)));
        Assert.Equal([(RecordedSkill.AscentId, 3), ("damage-graph-video-1", 5)], reading.Charges.Select(c => (c.Id, c.CountUses ?? 0)));
        Assert.Equal(["Origin", "Ascent", "Mine"], reading.Skills.Select(s => s.Name));
        Assert.Null(reading.Icons);
        // Only of what was seen.
        var fight = new SavedFight { Kind = FightKind.Boss, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = 9, Marks = [new(1, FightMarkTypes.SkillUsed, RecordedSkill.OriginId)] };
        Assert.Equal([RecordedSkill.OriginId], reading.PicturesIn(fight)!.Keys);
        Assert.Null(reading.PicturesIn(fight with { Marks = [] }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_buff_in_the_favorites_panel_is_found(bool alsoTheBar)
    {
        var video = new DrawnVideo(4);
        var favorite = new PixelRect(713, 593, 32, 32);
        video.Put(0, favorite.X, favorite.Y, Plain).Put(1, favorite.X, favorite.Y, video.Part(favorite));
        var setup = new OwnVideoSetup
        {
            UiScale = UiLayout.DefaultUi, Bar = Bar, Size = new(1280, 720), BuffArea = alsoTheBar ? Area : null, Favorites = new(710, 560, 135, 65),
            Buffs = [new("damage-graph-buff-video-1", "Mine", favorite, video.Part(favorite))],
        };

        var result = await Job(_ => video).ReadAsync(VideoSection.Whole, setup.ToReading(), new(setup.UiScale, setup.Bar), new Progress<double?>(), default);

        Assert.Single(Assert.Single(result.Fights).Marks, m => m.Type == FightMarkTypes.BuffAppeared);
    }

    [Fact]
    public void A_buff_without_its_area_is_left_out()
    {
        var setup = new OwnVideoSetup { UiScale = UiLayout.DefaultUi, Size = new(1280, 720), Buffs = [new("a", "A", BuffBox, new TemplateImage(1, 1, new byte[4]))] };

        Assert.Equal("", setup.Describe());
        Assert.Empty(setup.ToReading().Buffs);
    }

    [Fact]
    public async Task Says_when_buffs_have_no_icons_at_the_videos_size()
    {
        var setup = FightVideoSetup.DamageOnly with { UsesIcons = true, Buffs = [new RecordedBuff { Id = "a", Name = "A" }] };

        Assert.True((await Job(_ => new DrawnVideo(3)).ReadAsync(VideoSection.Whole, setup, null, new Progress<double?>(), default)).NoIcons);
        Assert.False((await Job(_ => new DrawnVideo(3)).ReadAsync(VideoSection.Whole, FightVideoSetup.DamageOnly, null, new Progress<double?>(), default)).NoIcons);
    }

    [Fact]
    public void It_is_remembered_for_its_size()
    {
        var picture = new TemplateImage(2, 1, [1, 2, 3, 255, 5, 6, 7, 255]);
        var store = new OwnVideoSetupStore(_folder);
        store.Save(new OwnVideoSetup
        {
            UiScale = UiLayout.IdealUi, Size = new(2560, 1440), Bar = Bar, Found = Other, BuffArea = Area, Favorites = BindBox,
            Skills = [new("damage-graph-video-4", "Mine", new(1, 3), picture, true, 5)], Buffs = [new("b", "B", BuffBox, picture), new("c", "C", null, null)],
            Bind = new(KnownIcons.BossBind, "Bind", BindBox, picture),
        });

        var read = store.Load(new(2560, 1440))!;
        Assert.Null(store.Load(new(1280, 720)));
        Assert.Equal(BindBox, read.Favorites);
        Assert.Equal((UiLayout.IdealUi, Bar, Other, (PixelRect?)Area), (read.UiScale, read.Bar, read.Found, read.BuffArea));
        var skill = Assert.Single(read.Skills);
        Assert.Equal(("damage-graph-video-4", "Mine", new QuickslotSlot(1, 3), true, 5), (skill.Id, skill.Name, skill.Slot, skill.HasCharges, skill.MostCharges));
        Assert.Equal(picture.Pixels.ToArray(), skill.Picture.Pixels.ToArray());
        Assert.Equal([(PixelRect?)BuffBox, null], read.Buffs.Select(b => b.Box));
        Assert.Equal((BindBox, 2), (read.Bind!.Box, read.Bind.Picture!.Width));

        File.WriteAllText(Path.Combine(_folder, "2560x1440.json"), "{ broken");
        Assert.Null(store.Load(new(2560, 1440)));
    }

    [Fact]
    public void In_a_video_with_another_bar_only_the_icons_still_hold()
    {
        var setup = new OwnVideoSetup
        {
            UiScale = UiLayout.DefaultUi, Bar = Bar, Found = Bar, Skills = [new("s", "S", new(0, 0), new TemplateImage(1, 1, new byte[4]))], Buffs = [new("b", "B", null, null)],
        };

        Assert.Same(setup, setup.For(new(UiLayout.DefaultUi, Bar)));
        Assert.Same(setup, setup.For(new(UiLayout.DefaultUi, null)));
        var corrected = setup with { Found = Other };
        Assert.Same(corrected, corrected.For(new(UiLayout.DefaultUi, Other))); // misread in the same way again
        var moved = setup.For(new(UiLayout.DefaultUi, Other));
        Assert.Equal((Other, 0, 1), (moved.Bar, moved.Skills.Count, moved.Buffs.Count));
        Assert.Empty(setup.For(new(UiLayout.IdealUi, Bar)).Buffs); // drawn at another size
    }

    [Fact]
    public void Calibrated_icons_are_offered_and_stay_as_they_are()
    {
        var store = new CalibrationProfileStore(_folder);
        var image = new DrawnVideo(1).Part(BuffBox);
        var regions = new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = Area };
        store.Save(new CalibrationProfile(new ProfileKey(new(1280, 720), UiLayout.DefaultUi), new(32, 32), regions,
            [new IconTemplate("summon-a", "A", [KnownRegions.BuffBar], BuffBox, image), new IconTemplate("skill-notifier-burst-x", "Burst", [KnownRegions.BuffBar], BuffBox, image)]));
        var file = Directory.GetFiles(_folder, "profile.json", SearchOption.AllDirectories).Single();
        var before = File.ReadAllBytes(file);
        var job = new FightVideoJob("a.mp4", _ => new DrawnVideo(1), store, new CalibrationSettings(), null, TimeSpan.FromSeconds(15), TimeSpan.Zero);

        var here = job.IconsFor(new(1280, 720), UiLayout.DefaultUi);
        var bigger = job.IconsFor(new(2560, 1440), UiLayout.IdealUi); // never calibrated: scaled, without an area

        Assert.Equal(("summon-a", (PixelRect?)Area), (Assert.Single(here.Icons).Id, here.BuffArea));
        Assert.Equal((64, null), (Assert.Single(bigger.Icons).Picture!.Width, bigger.BuffArea));
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    private static readonly TemplateImage Plain = new(32, 32, [.. Enumerable.Repeat((byte)90, 32 * 32 * 4)]);

    // The buff and the bind are covered until 1 s and from 3.5 s on.
    private static DrawnVideo Comes(bool enlarged)
    {
        var video = new DrawnVideo(6) { EnlargedByRecorder = enlarged };
        foreach (var box in new[] { BuffBox, BindBox })
        {
            video.Put(0, box.X, box.Y, Plain).Put(1, box.X, box.Y, video.Part(box)).Put(3.5, box.X, box.Y, Plain);
        }
        return video;
    }

    private FightVideoJob Job(Func<string, DrawnVideo> open) =>
        new("a.mp4", open, new CalibrationProfileStore(_folder), new CalibrationSettings(), null, TimeSpan.FromSeconds(15), TimeSpan.Zero);
}
