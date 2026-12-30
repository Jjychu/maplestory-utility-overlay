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
        var result = Reader().Read(new DrawnVideo(10).WithDamage(), VideoSection.Whole, FightVideoSetup.DamageOnly, Layout, Began);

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
    public void Reads_a_game_that_the_recorder_enlarged()
    {
        var video = new DrawnVideo(4) { EnlargedByRecorder = true }.WithDamage();

        var result = Reader().Read(video, VideoSection.Whole, FightVideoSetup.DamageOnly, new(UiLayout.DefaultUi, null), Began);

        var fight = Assert.Single(result.Fights);
        Assert.Equal([0, 23304721729000, 117380169864000, 267340829291000], fight.Damage.Select(d => d.Damage).Distinct());
        Assert.NotEmpty(fight.BossHp);
        Assert.All(fight.BossHp, h => Assert.Equal(99.7, h.Percent, 1));
    }

    [Fact]
    public void Records_the_uses_of_the_picked_slots()
    {
        var video = new DrawnVideo(9).WithDamage()
            .Put(0, BurstX, UpperY, "burst-slots/r1-burst-0024.png").Put(0, MiniX, UpperY, "burst-slots/r1-mini-0024.png")
            .Put(2, BurstX, UpperY, "burst-slots/r1-burst-0060.png")
            .Put(5, BurstX, UpperY, "burst-slots/r1-burst-0341.png").Put(6, BurstX, UpperY, "burst-slots/r1-burst-0346.png");

        var fight = Assert.Single(Reader().Read(video, VideoSection.Whole, FightVideoSetup.Slots(Burst, Mini, null), Layout, Began).Fights);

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
        var layout = FightVideoReader.Detect(new DrawnVideo(10), VideoSection.Whole, UiLayout.DefaultUi, out var picture);

        Assert.Equal(new QuickslotBarSetup(QuickslotAlignment.Left, 15), layout?.Bar);
        Assert.Equal(1280, picture?.Width);
        Assert.Null(FightVideoReader.Detect(new DrawnVideo(10, DrawnVideo.NoUi), VideoSection.Whole, UiLayout.DefaultUi, out _));
    }

    [Fact]
    public void A_video_without_a_fight_gives_none_and_a_short_one_is_left_out()
    {
        var nothing = Reader().Read(new DrawnVideo(3, DrawnVideo.NoUi), VideoSection.Whole, FightVideoSetup.DamageOnly, new(UiLayout.IdealUi, null), Began);
        Assert.Equal((0, false, false), (nothing.Fights.Count, nothing.SawBossBar, nothing.SawDamage));

        var brief = Reader(shortest: 60).Read(new DrawnVideo(3).WithDamage(), VideoSection.Whole, FightVideoSetup.DamageOnly, Layout, Began);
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

        Assert.Throws<OperationCanceledException>(() => Reader().Read(video, VideoSection.Whole, FightVideoSetup.DamageOnly, Layout, Began, told, stop.Token));

        Assert.Equal(4, told.Times.Count);
    }

    private static VideoSection Part(double from, double? to) => new(TimeSpan.FromSeconds(from), to is { } end ? TimeSpan.FromSeconds(end) : null);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_section_is_read_and_counted(bool canJump)
    {
        var shown = new List<double>();
        var told = new Told();
        var video = new DrawnVideo(20) { CanJump = canJump, JumpsShort = 1.5, Shown = at => shown.Add(at.TotalSeconds) }.WithDamage();

        var result = Reader().Read(video, Part(3, 6), FightVideoSetup.DamageOnly, Layout, Began, told);

        var fight = Assert.Single(result.Fights);
        Assert.Equal([0, 1022385145053000 - 267340829291000, 1411009278167000 - 267340829291000], fight.Damage.Select(d => d.Damage).Distinct());
        var start = (fight.StartedUtc - Began).TotalSeconds;
        Assert.InRange(start, 3, 4);
        Assert.InRange(start + fight.Seconds, 5, 6);
        Assert.Equal(canJump ? 1.5 : 0, shown[0]);
        Assert.InRange(shown[^1], 6, 6.1); // the rest isn't gone through
        Assert.All(told.Times, t => Assert.InRange(t.TotalSeconds, 3, 6));
        Assert.True(result is { CutAtStart: true, CutAtEnd: true });
    }

    [Fact]
    public void A_whole_video_never_says_that_a_fight_is_cut()
    {
        var result = Reader().Read(new DrawnVideo(5).WithDamage(), VideoSection.Whole, FightVideoSetup.DamageOnly, Layout, Began);

        Assert.Single(result.Fights);
        Assert.True(result is { CutAtStart: false, CutAtEnd: false });
    }

    [Fact]
    public void A_fight_that_begins_inside_the_section_isnt_cut_at_its_start()
    {
        var video = new DrawnVideo(12, DrawnVideo.NoBossBar).Put(6, 0, 0, DrawnVideo.BossBar);

        var result = Reader().Read(video, Part(2, 11), FightVideoSetup.DamageOnly, Layout, Began);

        Assert.InRange((Assert.Single(result.Fights).StartedUtc - Began).TotalSeconds, 6, 7);
        Assert.True(result is { CutAtStart: false, CutAtEnd: true });
    }

    [Fact]
    public void The_quickslots_are_looked_for_in_the_section_only()
    {
        var video = new DrawnVideo(20).Put(10, 0, 0, DrawnVideo.BossBar);
        var shown = new List<double>();
        video.Shown = at => shown.Add(at.TotalSeconds);

        Assert.NotNull(FightVideoReader.Detect(video, Part(12, 16), UiLayout.DefaultUi, out _));

        Assert.Equal([14.0], shown);
    }

    private sealed class Told : IProgress<TimeSpan>
    {
        public List<TimeSpan> Times { get; } = [];

        public void Report(TimeSpan value) => Times.Add(value);
    }
}
