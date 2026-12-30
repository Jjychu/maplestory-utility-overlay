using System.IO;
using MapleOverlay.App.FightVideos;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.Tests.FightVideos;

public class FightVideoReaderTests
{
    private static readonly CalibrationProfileStore NoProfiles = new(Path.Combine(Path.GetTempPath(), "MapleOverlayTests", "none"));
    private static readonly DateTimeOffset Began = new(2026, 3, 10, 14, 0, 0, TimeSpan.Zero);
    private static readonly FightVideoLayout Layout = new(UiLayout.DefaultUi, new QuickslotBarSetup(QuickslotAlignment.Left, 15));

    // Upper row, sixth and seventh column of the screenshot's bar.
    private static readonly QuickslotSlot Burst = new(0, 5), Mini = new(0, 6);
    private const int BurstX = 884, MiniX = 919, UpperY = 640;

    private static FightVideoReader Reader(double shortest = 0) => new(NoProfiles, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(shortest));

    [Fact]
    public void Reads_the_damage_and_the_bosss_hp_with_nothing_set_up()
    {
        var result = Reader().Read(new DrawnVideo(10).WithDamage(), FightVideoSetup.DamageOnly, Layout, Began);

        Assert.True(result is { SawBossBar: true, SawDamage: true });
        var fight = Assert.Single(result.Fights);
        Assert.Equal(FightKind.Boss, fight.Kind);
        Assert.Equal(
            [0, 23304721729000, 117380169864000, 267340829291000, 1022385145053000, 1411009278167000, 2016727414845000, 2510726231098000, 2765405755057000],
            fight.Damage.Select(d => d.Damage).Distinct());
        Assert.All(fight.BossHp, h => Assert.Equal(99.7, h.Percent, 1));
        Assert.Empty(fight.Marks);
        Assert.Null(fight.Character);
        Assert.InRange((fight.StartedUtc - Began).TotalSeconds, 0, 1);
        Assert.InRange(fight.Seconds, 8.5, 10);
    }

    [Fact]
    public void Records_the_uses_of_the_picked_slots()
    {
        var video = new DrawnVideo(9).WithDamage()
            .Put(0, BurstX, UpperY, "burst-slots/r1-burst-0024.png").Put(0, MiniX, UpperY, "burst-slots/r1-mini-0024.png")
            .Put(2, BurstX, UpperY, "burst-slots/r1-burst-0060.png")
            .Put(5, BurstX, UpperY, "burst-slots/r1-burst-0341.png").Put(6, BurstX, UpperY, "burst-slots/r1-burst-0346.png");

        var fight = Assert.Single(Reader().Read(video, FightVideoSetup.Slots(Burst, Mini, null), Layout, Began).Fights);

        var used = Assert.Single(fight.Marks, m => m.Type == FightMarkTypes.SkillUsed);
        Assert.Equal(DamageGraphModule.BurstSkillId, used.Id);
        Assert.InRange(used.Seconds, 1.5, 2.6);
        Assert.Contains(fight.Marks, m => m.Type == FightMarkTypes.SkillReady && m.Id == DamageGraphModule.BurstSkillId && m.Seconds is > 5.3 and < 6.6);
        Assert.Equal("Burst", fight.Names[DamageGraphModule.BurstSkillId]);
    }

    [Fact]
    public void A_picked_origin_is_recorded_under_its_name()
    {
        var setup = FightVideoSetup.Slots(null, null, new QuickslotSlot(1, 2));

        var watch = Assert.Single(setup.Quickslots);
        Assert.Equal((FightVideoSetup.OriginId, false), (watch.SkillId, watch.NoFlash));
        Assert.Equal("Origin", Assert.Single(Assert.Single(setup.Features).Items).Name);
    }

    [Fact]
    public void Finds_the_quickslots_past_a_part_without_them()
    {
        var layout = FightVideoReader.Detect(new DrawnVideo(10), UiLayout.DefaultUi, out var picture);

        Assert.Equal(new QuickslotBarSetup(QuickslotAlignment.Left, 15), layout?.Bar);
        Assert.Equal(1280, picture?.Width);
        Assert.Null(FightVideoReader.Detect(new DrawnVideo(10, DrawnVideo.NoUi), UiLayout.DefaultUi, out _));
    }

    [Fact]
    public void A_video_without_a_fight_gives_none_and_a_short_one_is_left_out()
    {
        var nothing = Reader().Read(new DrawnVideo(3, DrawnVideo.NoUi), FightVideoSetup.DamageOnly, new(UiLayout.IdealUi, null), Began);
        Assert.Equal((0, false, false), (nothing.Fights.Count, nothing.SawBossBar, nothing.SawDamage));

        var brief = Reader(shortest: 60).Read(new DrawnVideo(3).WithDamage(), FightVideoSetup.DamageOnly, Layout, Began);
        Assert.Equal((0, true, true), (brief.Fights.Count, brief.SawBossBar, brief.SawDamage));
    }

    [Fact]
    public void Tells_how_far_it_is_and_stops_when_cancelled()
    {
        using var stop = new CancellationTokenSource();
        var told = new Told();
        var video = new DrawnVideo(60).WithDamage();
        video.Shown = at =>
        {
            if (at > TimeSpan.FromSeconds(3.5))
            {
                stop.Cancel();
            }
        };

        Assert.Throws<OperationCanceledException>(() => Reader().Read(video, FightVideoSetup.DamageOnly, Layout, Began, told, stop.Token));

        Assert.Equal(4, told.Times.Count);
    }

    [Theory]
    [InlineData(1280, 720, UiLayout.DefaultUi, true)]
    [InlineData(2560, 1440, UiLayout.IdealUi, true)]
    [InlineData(1920, 1080, UiLayout.DefaultUi, false)]
    public void Only_whole_scales_can_be_read(int width, int height, string uiScale, bool expected) =>
        Assert.Equal(expected, FightVideoReader.CanRead(new PixelSize(width, height), uiScale));

    private sealed class Told : IProgress<TimeSpan>
    {
        public List<TimeSpan> Times { get; } = [];

        public void Report(TimeSpan value) => Times.Add(value);
    }
}
