using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// A cell that holds two skills: when it becomes ready, the one whose picture the cell showed at rest just before alerts.
/// Played on golden screenshots (a "look" is another cell's picture: the game has no frames of one skill in two looks).
/// </summary>
public class QuickslotTwoLooksTests
{
    private const string Flash720R = "01_720p_quickslot-white-flash-R_no-boss-bar.png";
    private const string Flash720F = "02_720p_quickslot-white-flash-F_no-boss-bar.png";

    private static QuickslotLook Look(string id, QuickslotBox pictureOf)
    {
        var rest = GoldenFrames.Load(QuickslotLookMatcherTests.Rest720);
        return new QuickslotLook(id, QuickslotLookMatcherTests.Crop(rest, pictureOf), QuickslotBrightness.MeanValue(rest, pictureOf));
    }

    private static List<IOverlayEvent> Run(IReadOnlyList<QuickslotLook>? looks, params string[] files)
    {
        var rest = GoldenFrames.Load(QuickslotLookMatcherTests.Rest720);
        var cell = new WatchedQuickslotCell(
            "main", GoldenCells.R720, ReadyLevel: QuickslotBrightness.MeanValue(rest, GoldenCells.R720), Looks: looks);
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig([cell])));
        var publisher = new RecordingPublisher();
        foreach (var frame in GoldenFrames.Sequence(files))
        {
            detector.Process(frame, publisher);
        }
        return publisher.Events;
    }

    private static readonly string[] RestThenFlash =
        [QuickslotLookMatcherTests.Rest720, QuickslotLookMatcherTests.Rest720, QuickslotLookMatcherTests.Rest720, Flash720R];

    [Fact]
    public void The_alternative_look_alerts_when_the_cell_showed_its_picture()
    {
        // The main skill looks like cell E, the alternative like R, which is what the cell shows.
        var events = Run([Look("main", GoldenCells.E720), Look("alt", GoldenCells.R720)], RestThenFlash);

        Assert.Equal("alt", events.OfType<SkillReady>().Single().SkillId);
    }

    [Fact]
    public void The_main_skill_alerts_when_the_cell_showed_its_picture()
    {
        var events = Run([Look("main", GoldenCells.R720), Look("alt", GoldenCells.E720)], RestThenFlash);

        Assert.Equal("main", events.OfType<SkillReady>().Single().SkillId);
    }

    [Fact]
    public void With_no_clear_match_the_main_skill_alerts()
    {
        // Pictures of two other cells: the cell is neither.
        var events = Run([Look("main", GoldenCells.E720), Look("alt", GoldenCells.F720)], RestThenFlash);

        Assert.Equal("main", events.OfType<SkillReady>().Single().SkillId);
    }

    [Fact]
    public void A_look_with_no_saved_picture_leaves_the_main_skill()
    {
        var events = Run([new QuickslotLook("main", null), new QuickslotLook("alt", null)], RestThenFlash);

        Assert.Equal("main", events.OfType<SkillReady>().Single().SkillId);
    }

    [Fact]
    public void The_use_that_ends_the_glow_names_the_look_that_alerted()
    {
        // The flash, then the cooldown overlay (R on cooldown in the next screenshot) for a few frames.
        var events = Run(
            [Look("main", GoldenCells.E720), Look("alt", GoldenCells.R720)],
            [.. RestThenFlash, Flash720F, Flash720F, Flash720F]);

        Assert.Equal(["alt"], events.OfType<SkillReady>().Select(e => e.SkillId));
        Assert.Equal(["alt"], events.OfType<SkillUsed>().Select(e => e.SkillId));
    }

    [Fact]
    public void A_cell_with_one_skill_alerts_as_before()
    {
        var events = Run(null, RestThenFlash);

        Assert.Equal("main", events.OfType<SkillReady>().Single().SkillId);
    }

    [Fact]
    public void The_alternative_look_must_be_a_different_skill_and_the_first_one_the_main()
    {
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("main", GoldenCells.R720, Looks: [new QuickslotLook("main", null), new QuickslotLook("main", null)])]));
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("main", GoldenCells.R720, Looks: [new QuickslotLook("alt", null), new QuickslotLook("main", null)])]));
    }
}
