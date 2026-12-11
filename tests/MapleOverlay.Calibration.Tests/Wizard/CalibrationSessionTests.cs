using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests.Wizard;

public class CalibrationSessionTests
{
    internal static readonly CalibrationRequirements Fatal = new(
        [
            new RegionRequirement(KnownRegions.BuffBar, "Buff bar"),
            new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true),
        ],
        [new IconRequirement("fatal", "Fatal icon", [KnownRegions.BuffBar, KnownRegions.BuffFavorites])]);

    private static readonly CalibrationRequirements FatalAndSkills = CalibrationRequirementsCollector.Merge(
    [
        Fatal,
        new CalibrationRequirements(
            [new RegionRequirement(KnownRegions.Quickslots, "Quickslots")],
            [new IconRequirement("skill-r", "Skill R", [KnownRegions.Quickslots])]),
    ]);

    private static CalibrationSession NewSession(CalibrationRequirements? requirements = null, CalibrationProfile? existing = null, bool onlyMissing = false) =>
        new(Images.Gradient(200, 100), "default", requirements ?? Fatal, existing, onlyMissing);

    private static void Complete(CalibrationSession s, bool skipFavorites = true)
    {
        Assert.Null(s.SetBox(new PixelRect(10, 10, 100, 20))); // buff bar
        Assert.True(s.Next());
        if (skipFavorites)
        {
            Assert.True(s.Next()); // skip optional
        }
        else
        {
            Assert.Null(s.SetBox(new PixelRect(120, 10, 50, 20)));
            Assert.True(s.Next());
        }
        Assert.Null(s.SetBox(new PixelRect(5, 5, 12, 12))); // icon size
        Assert.True(s.Next());
        Assert.Null(s.SetBox(new PixelRect(20, 12, 10, 10))); // fatal icon inside buff bar
        Assert.True(s.Next());
    }

    [Fact]
    public void Steps_are_regions_then_icon_size_then_icons()
    {
        var steps = CalibrationSteps.Build(FatalAndSkills);

        Assert.Equal(
            [("buff-bar", CalibrationStepKind.Region), ("buff-favorites", CalibrationStepKind.Region), ("quickslots", CalibrationStepKind.Region),
             ("icon-size", CalibrationStepKind.IconSize), ("fatal", CalibrationStepKind.Icon), ("skill-r", CalibrationStepKind.Icon)],
            steps.Select(s => (s.Id, s.Kind)));
        Assert.True(steps[1].IsOptional);
        Assert.False(steps[0].IsOptional);
    }

    [Fact]
    public void Nothing_required_means_no_steps_not_even_icon_size()
    {
        Assert.Empty(CalibrationSteps.Build(CalibrationRequirements.None));
    }

    [Fact]
    public void Icon_steps_tell_the_player_to_use_a_fresh_undarkened_icon()
    {
        var step = CalibrationSteps.Build(Fatal).Single(s => s.Kind == CalibrationStepKind.Icon);

        Assert.Contains("undarkened", step.Instructions);
        Assert.Contains("Buff bar or Buff favorites", step.Instructions);
    }

    [Fact]
    public void A_full_run_builds_a_profile_with_regions_icon_size_and_a_cropped_template()
    {
        var s = NewSession();
        Complete(s);

        Assert.True(s.IsReview);
        Assert.Empty(s.FindProblems());
        var profile = s.BuildProfile();

        Assert.Equal(new ProfileKey(new PixelSize(200, 100), "default"), profile.Key);
        Assert.Equal(new PixelSize(12, 12), profile.IconSize);
        Assert.Equal(new PixelRect(10, 10, 100, 20), profile.Regions[KnownRegions.BuffBar]);
        Assert.False(profile.Regions.ContainsKey(KnownRegions.BuffFavorites));
        var template = profile.FindTemplate("fatal")!;
        Assert.Equal(["buff-bar"], template.SearchRegionIds);
        Assert.Equal(new PixelRect(20, 12, 10, 10), template.SourceRect);
        Assert.True(template.Image.PixelsEqual(s.Screenshot.Crop(template.SourceRect)));
        Assert.True(profile.FindGaps(Fatal).IsComplete);
    }

    [Fact]
    public void Template_searches_every_boxed_region_it_was_declared_for()
    {
        var s = NewSession();
        Complete(s, skipFavorites: false);

        Assert.Equal(["buff-bar", "buff-favorites"], s.BuildProfile().FindTemplate("fatal")!.SearchRegionIds);
    }

    [Fact]
    public void Required_steps_cannot_be_skipped_but_optional_ones_can()
    {
        var s = NewSession();

        Assert.False(s.CanAdvance);
        Assert.False(s.Next());
        s.SetBox(new PixelRect(10, 10, 100, 20));
        s.Next();
        Assert.True(s.CanAdvance); // favorites, optional
        s.Next();
        Assert.True(s.IsSkipped(1));
        Assert.Equal(2, s.CurrentIndex);
    }

    [Theory]
    [InlineData(0, 0, 3, 50)]      // too narrow
    [InlineData(0, 0, 50, 3)]      // too short
    [InlineData(150, 0, 100, 20)]  // sticks out right
    [InlineData(-1, 0, 20, 20)]    // negative
    public void Rejects_boxes_that_are_tiny_or_outside_the_screenshot(int x, int y, int w, int h)
    {
        var s = NewSession();

        Assert.NotNull(s.SetBox(new PixelRect(x, y, w, h)));
        Assert.Null(s.CurrentBox);
    }

    [Fact]
    public void An_icon_must_lie_inside_a_boxed_search_region()
    {
        var s = NewSession();
        s.SetBox(new PixelRect(10, 10, 100, 20));
        s.Next();
        s.Next();
        s.SetBox(new PixelRect(5, 5, 12, 12));
        s.Next();

        var error = s.SetBox(new PixelRect(150, 60, 10, 10)); // outside the buff bar

        Assert.Contains("inside Buff bar", error);
    }

    [Fact]
    public void An_icon_needs_its_region_boxed_first()
    {
        var s = NewSession(new CalibrationRequirements(
            [new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true)],
            [new IconRequirement("x", "X", [KnownRegions.BuffFavorites])]));
        s.Next(); // skip favorites
        s.SetBox(new PixelRect(5, 5, 12, 12));
        s.Next();

        Assert.Contains("Box the region", s.SetBox(new PixelRect(20, 12, 10, 10)));
    }

    [Fact]
    public void Redrawing_a_region_so_it_no_longer_holds_the_icon_is_a_problem_and_blocks_saving()
    {
        var s = NewSession();
        Complete(s);
        s.Back();
        s.Back();
        s.Back();
        s.Back(); // buff bar again
        Assert.Equal(0, s.CurrentIndex);
        s.SetBox(new PixelRect(100, 50, 50, 20));
        while (!s.IsReview)
        {
            s.Next();
        }

        Assert.Contains(s.FindProblems(), p => p.StartsWith("Fatal icon"));
        Assert.Throws<InvalidOperationException>(s.BuildProfile);
    }

    [Fact]
    public void Back_and_clear_work_and_stop_at_the_ends()
    {
        var s = NewSession();
        Assert.False(s.Back());
        s.SetBox(new PixelRect(10, 10, 100, 20));
        s.Next();
        Assert.True(s.Back());
        Assert.NotNull(s.CurrentBox);
        s.ClearBox();
        Assert.Null(s.CurrentBox);
        Assert.False(s.CanAdvance);
    }

    [Fact]
    public void Only_missing_asks_for_what_the_existing_profile_lacks_and_keeps_the_rest()
    {
        var first = NewSession();
        Complete(first);
        var existing = first.BuildProfile();

        var second = new CalibrationSession(Images.Gradient(200, 100), "default", FatalAndSkills, existing, onlyMissing: true);

        Assert.Equal(["quickslots", "skill-r"], second.Steps.Select(s => s.Id));
        second.SetBox(new PixelRect(100, 60, 80, 30));
        second.Next();
        second.SetBox(new PixelRect(110, 70, 10, 10));
        second.Next();
        var merged = second.BuildProfile();

        Assert.Equal(new PixelSize(12, 12), merged.IconSize);
        Assert.Equal(new PixelRect(10, 10, 100, 20), merged.Regions[KnownRegions.BuffBar]);
        Assert.NotNull(merged.FindTemplate("fatal"));
        Assert.NotNull(merged.FindTemplate("skill-r"));
        Assert.True(merged.FindGaps(FatalAndSkills).IsComplete);
    }

    [Fact]
    public void A_full_run_over_an_existing_profile_replaces_its_templates_but_keeps_unrelated_ones()
    {
        var withSkills = new CalibrationSession(Images.Gradient(200, 100), "default", FatalAndSkills);
        withSkills.SetBox(new PixelRect(10, 10, 100, 20)); withSkills.Next();
        withSkills.Next();
        withSkills.SetBox(new PixelRect(100, 60, 80, 30)); withSkills.Next();
        withSkills.SetBox(new PixelRect(5, 5, 12, 12)); withSkills.Next();
        withSkills.SetBox(new PixelRect(20, 12, 10, 10)); withSkills.Next();
        withSkills.SetBox(new PixelRect(110, 70, 10, 10)); withSkills.Next();
        var existing = withSkills.BuildProfile();

        var fatalOnly = new CalibrationSession(Images.Gradient(200, 100), "default", Fatal, existing);
        Complete(fatalOnly);
        var result = fatalOnly.BuildProfile();

        Assert.NotNull(result.FindTemplate("skill-r"));
        Assert.True(result.Regions.ContainsKey(KnownRegions.Quickslots));
    }

    [Fact]
    public void An_existing_profile_for_another_resolution_is_ignored()
    {
        var other = new CalibrationProfile(
            new ProfileKey(new PixelSize(300, 200), "default"), new PixelSize(10, 10),
            new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(0, 0, 50, 20) }, []);

        var s = NewSession(existing: other, onlyMissing: true);

        Assert.Equal(4, s.Steps.Count);
    }

    [Fact]
    public void Rejects_an_invalid_ui_scale()
    {
        Assert.Throws<ArgumentException>(() => new CalibrationSession(Images.Gradient(20, 20), "Big!", Fatal));
    }
}
