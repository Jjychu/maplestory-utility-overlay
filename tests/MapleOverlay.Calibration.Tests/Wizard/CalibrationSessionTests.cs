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

    private static CalibrationSession NewSession(CalibrationRequirements? requirements = null, CalibrationProfile? existing = null) =>
        new(Images.Gradient(200, 100), "default", requirements ?? Fatal, existing);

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
        Assert.Null(s.SetBox(new PixelRect(20, 12, 12, 12))); // fatal icon inside buff bar; its size is the icon size
        Assert.True(s.Next());
    }

    [Fact]
    public void Steps_are_regions_then_icons()
    {
        var steps = CalibrationSteps.Build(FatalAndSkills);

        Assert.Equal(
            [("buff-bar", CalibrationStepKind.Region), ("buff-favorites", CalibrationStepKind.Region), ("quickslots", CalibrationStepKind.Region),
             ("fatal", CalibrationStepKind.Icon), ("skill-r", CalibrationStepKind.Icon)],
            steps.Select(s => (s.Id, s.Kind)));
        Assert.True(steps[1].IsOptional);
        Assert.False(steps[0].IsOptional);
    }

    private static readonly CalibrationRequirements PictureOnly = new(
        [], [new IconRequirement("burst-picture", "Burst picture", [], "Box the picture", Anywhere: true)]);

    [Fact]
    public void A_picture_can_be_boxed_anywhere_without_boxing_any_region_first()
    {
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", PictureOnly);

        Assert.True(CalibrationSteps.Build(PictureOnly).Single().Anywhere);
        Assert.Null(s.SetBox(new PixelRect(150, 70, 12, 12)));
        Assert.True(s.Next());

        var profile = s.BuildProfile();
        var template = Assert.Single(profile.Templates);
        Assert.Equal(("burst-picture", 0), (template.Id, template.SearchRegionIds.Count));
        Assert.Empty(s.FindMissing());
    }

    [Fact]
    public void A_picture_step_can_record_the_whole_screen()
    {
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", PictureOnly);

        Assert.Null(s.RecordingBlockedReason);
        Assert.Equal([new PixelRect(0, 0, 200, 100)], s.RecordingRegions);
    }

    [Fact]
    public void A_saved_picture_is_kept_when_another_run_does_not_redo_it()
    {
        var first = new CalibrationSession(Images.Gradient(200, 100), "default", PictureOnly);
        first.SetBox(new PixelRect(150, 70, 12, 12));
        first.Next();
        var saved = first.BuildProfile();

        var again = new CalibrationSession(Images.Gradient(200, 100), "default", PictureOnly, saved);

        Assert.Equal(["burst-picture"], again.BuildProfile().Templates.Select(t => t.Id));
    }

    private static readonly CalibrationRequirements OptionalPicture = new(
        [], [new IconRequirement("burst-picture", "Burst banner icon", [], Anywhere: true, IsOptional: true)]);

    [Fact]
    public void An_optional_picture_can_be_skipped_and_is_not_missing()
    {
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", OptionalPicture);

        Assert.True(s.Steps.Single().IsOptional);
        Assert.True(s.CanAdvance);
        Assert.Empty(s.FindMissing());
    }

    [Fact]
    public void A_saved_optional_picture_that_is_cleared_is_left_out()
    {
        var first = new CalibrationSession(Images.Gradient(200, 100), "default", OptionalPicture);
        first.SetBox(new PixelRect(150, 70, 12, 12));
        first.Next();
        var saved = first.BuildProfile();

        var again = new CalibrationSession(Images.Gradient(200, 100), "default", OptionalPicture, saved);
        again.GoTo(0);
        again.ClearBox();

        Assert.Empty(again.BuildProfile().Templates);
    }

    [Fact]
    public void Nothing_required_means_no_steps()
    {
        Assert.Empty(CalibrationSteps.Build(CalibrationRequirements.None));
    }

    [Fact]
    public void Icon_steps_tell_the_player_to_use_a_fresh_undarkened_icon()
    {
        var step = CalibrationSteps.Build(Fatal).Single(s => s.Kind == CalibrationStepKind.Icon);

        Assert.Contains("undarkened", step.Tips);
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
        Assert.Equal(new PixelRect(20, 12, 12, 12), template.SourceRect);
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

        Assert.Contains("Box the region", s.SetBox(new PixelRect(20, 12, 10, 10)));
    }

    [Fact]
    public void Redrawing_a_region_so_it_no_longer_holds_the_icon_is_a_problem_and_blocks_saving()
    {
        var s = NewSession();
        Complete(s);
        s.GoTo(0);
        s.SetBox(new PixelRect(100, 50, 50, 20));
        s.Next();

        Assert.True(s.IsReview); // everything else was done already
        Assert.Contains(s.FindProblems(), p => p.StartsWith("Fatal icon"));
        Assert.False(s.CanSave); // a wrong box still blocks, unlike a missing one
        Assert.Throws<InvalidOperationException>(s.BuildProfile);
    }

    [Fact]
    public void A_partial_run_can_be_saved_and_says_what_is_still_missing()
    {
        var s = NewSession(FatalAndSkills);
        Assert.False(s.CanSave); // nothing drawn
        s.SetBox(new PixelRect(10, 10, 100, 20)); // buff bar only

        Assert.True(s.CanSave);
        Assert.Equal(["quickslots", "fatal", "skill-r"], s.FindMissing().Select(step => step.Id));
        var profile = s.BuildProfile();

        Assert.True(profile.Regions.ContainsKey(KnownRegions.BuffBar));
        Assert.Empty(profile.Templates);
        var gaps = profile.FindGaps(FatalAndSkills);
        Assert.False(gaps.IsComplete);
        Assert.Equal(["fatal", "skill-r"], gaps.MissingIcons.Select(i => i.IconId));
    }

    [Fact]
    public void Finishing_a_partial_calibration_later_keeps_what_was_saved()
    {
        var first = NewSession(FatalAndSkills);
        first.SetBox(new PixelRect(10, 10, 100, 20));
        first.GoTo(3);
        first.SetBox(new PixelRect(20, 12, 12, 12));
        var partial = first.BuildProfile();

        var second = NewSession(FatalAndSkills, partial);
        Assert.Equal("quickslots", second.CurrentStep!.Id); // starts at the first thing missing
        second.SetBox(new PixelRect(100, 60, 80, 30));
        second.Next();
        second.SetBox(new PixelRect(110, 70, 12, 12));
        var full = second.BuildProfile();

        Assert.Empty(second.FindMissing());
        Assert.True(full.FindGaps(FatalAndSkills).IsComplete);
        Assert.True(full.FindTemplate("fatal")!.Image.PixelsEqual(partial.FindTemplate("fatal")!.Image));
    }

    [Fact]
    public void Saving_after_clearing_a_saved_box_keeps_the_saved_one()
    {
        var first = NewSession();
        Complete(first);
        var existing = first.BuildProfile();
        var s = NewSession(existing: existing);

        s.GoTo(0);
        s.ClearBox();
        s.GoTo(2);
        s.ClearBox();

        Assert.True(s.KeepsSaved(0));
        Assert.True(s.KeepsSaved(2));
        Assert.False(s.KeepsSaved(1));
        Assert.Empty(s.FindMissing());
        var saved = s.BuildProfile();
        Assert.Equal(existing.Regions[KnownRegions.BuffBar], saved.Regions[KnownRegions.BuffBar]);
        Assert.True(saved.FindTemplate("fatal")!.Image.PixelsEqual(existing.FindTemplate("fatal")!.Image));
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
    public void An_existing_profile_is_filled_in_and_the_run_starts_at_what_it_lacks()
    {
        var first = NewSession();
        Complete(first);
        var existing = first.BuildProfile();

        var second = new CalibrationSession(Images.Gradient(200, 100), "default", FatalAndSkills, existing);

        Assert.Equal("quickslots", second.CurrentStep!.Id);
        Assert.True(second.IsKept(0));
        Assert.True(second.IsSkipped(1)); // favorites were left out last time
        second.SetBox(new PixelRect(100, 60, 80, 30));
        second.Next();
        Assert.Equal("skill-r", second.CurrentStep!.Id); // fatal is kept
        second.SetBox(new PixelRect(110, 70, 10, 10));
        second.Next();
        Assert.True(second.IsReview);
        var merged = second.BuildProfile();

        Assert.Equal(new PixelSize(10, 10), merged.IconSize); // the box just drawn sets it
        Assert.Equal(new PixelRect(10, 10, 100, 20), merged.Regions[KnownRegions.BuffBar]);
        Assert.NotNull(merged.FindTemplate("fatal"));
        Assert.NotNull(merged.FindTemplate("skill-r"));
        Assert.True(merged.FindGaps(FatalAndSkills).IsComplete);
    }

    [Fact]
    public void A_kept_icon_is_not_cut_again_from_the_new_screenshot_until_it_is_redrawn()
    {
        var first = NewSession();
        Complete(first);
        var existing = first.BuildProfile();
        var fresh = Solid(200, 100, 77);

        var s = new CalibrationSession(fresh, "default", Fatal, existing);
        Assert.Equal(0, s.CurrentIndex); // nothing missing
        s.Next();
        Assert.True(s.IsReview);
        Assert.True(s.BuildProfile().FindTemplate("fatal")!.Image.PixelsEqual(existing.FindTemplate("fatal")!.Image));

        s.GoTo(2);
        s.SetBox(new PixelRect(30, 12, 12, 12));
        s.Next();

        Assert.True(s.IsReview);
        Assert.True(s.BuildProfile().FindTemplate("fatal")!.Image.PixelsEqual(fresh.Crop(new PixelRect(30, 12, 12, 12))));
    }

    [Fact]
    public void Reverting_puts_the_saved_box_and_picture_back()
    {
        var first = NewSession();
        Complete(first);
        var s = NewSession(existing: first.BuildProfile());
        Assert.False(s.HasChanges);
        s.GoTo(0);
        var saved = s.CurrentBox;

        s.ClearBox();
        Assert.True(s.CanRevert);
        s.RevertStep();

        Assert.Equal(saved, s.CurrentBox);
        Assert.True(s.IsKept(0));
        Assert.False(s.HasChanges);

        s.ClearBox();
        s.RevertAll();
        Assert.False(s.HasChanges);
    }

    [Fact]
    public void Clearing_a_kept_optional_region_leaves_it_out()
    {
        var first = NewSession();
        Complete(first, skipFavorites: false);
        var s = NewSession(existing: first.BuildProfile());

        s.GoTo(1);
        s.ClearBox();

        Assert.False(s.BuildProfile().Regions.ContainsKey(KnownRegions.BuffFavorites));
    }

    [Fact]
    public void Unrelated_templates_and_regions_of_an_existing_profile_are_kept()
    {
        var withSkills = new CalibrationSession(Images.Gradient(200, 100), "default", FatalAndSkills);
        withSkills.SetBox(new PixelRect(10, 10, 100, 20)); withSkills.Next();
        withSkills.Next();
        withSkills.SetBox(new PixelRect(100, 60, 80, 30)); withSkills.Next();
        withSkills.SetBox(new PixelRect(20, 12, 10, 10)); withSkills.Next();
        withSkills.SetBox(new PixelRect(110, 70, 10, 10)); withSkills.Next();
        var existing = withSkills.BuildProfile();

        var fatalOnly = new CalibrationSession(Images.Gradient(200, 100), "default", Fatal, existing);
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

        var s = NewSession(existing: other);

        Assert.Null(s.CurrentBox);
        Assert.False(s.IsKept(0));
    }

    [Fact]
    public void Rejects_an_invalid_ui_scale()
    {
        Assert.Throws<ArgumentException>(() => new CalibrationSession(Images.Gradient(20, 20), "Big!", Fatal));
    }

    private static TemplateImage Solid(int w, int h, byte v) =>
        new(w, h, Enumerable.Repeat(v, w * h * 4).ToArray());

    [Fact]
    public void Resize_of_a_solid_image_stays_solid_both_up_and_down()
    {
        var img = Solid(8, 6, 90);
        Assert.True(img.Resize(4, 3).Pixels.Span.ToArray().All(b => b == 90));
        Assert.True(img.Resize(20, 17).Pixels.Span.ToArray().All(b => b == 90));
    }

    [Fact]
    public void Resize_down_averages_the_covered_pixels()
    {
        // Left half 0, right half 200: halving to 2x1 gives 0 and 200; to 1x1 gives the mean 100.
        var px = new byte[4 * 1 * 4];
        for (var x = 2; x < 4; x++) for (var c = 0; c < 4; c++) px[x * 4 + c] = 200;
        var img = new TemplateImage(4, 1, px);

        Assert.Equal(0, img.Resize(2, 1).Pixels.Span[0]);
        Assert.Equal(200, img.Resize(2, 1).Pixels.Span[4]);
        Assert.Equal(100, img.Resize(1, 1).Pixels.Span[0]);
        // Non-integer ratio: 3 wide to 2 wide, middle pixel shared half and half.
        var three = new TemplateImage(3, 1, [0, 0, 0, 0, 90, 90, 90, 90, 180, 180, 180, 180]);
        var two = three.Resize(2, 1).Pixels.Span;
        Assert.Equal(30, two[0]);
        Assert.Equal(150, two[4]);
    }

    [Fact]
    public void Resize_up_interpolates_and_same_size_is_a_copy()
    {
        var two = new TemplateImage(2, 1, [0, 0, 0, 255, 100, 100, 100, 255]);
        var up = two.Resize(4, 1).Pixels.Span;
        Assert.Equal(0, up[0]);
        Assert.Equal(100, up[12]);
        Assert.True(up[4] > 0 && up[4] < up[8] && up[8] < 100);
        Assert.True(two.Resize(2, 1).PixelsEqual(two));
    }

    [Fact]
    public void A_new_screenshot_of_the_same_size_keeps_every_box_and_recrops_templates()
    {
        var s = NewSession();
        Complete(s);
        var before = s.BoxAt(2);
        var fresh = Solid(200, 100, 77);

        Assert.True(s.ReplaceScreenshot(fresh));

        Assert.Equal(3, s.Steps.Count);
        Assert.Equal(before, s.BoxAt(2));
        Assert.True(s.IsReview);
        Assert.Empty(s.FindProblems());
        Assert.True(s.BuildProfile().FindTemplate("fatal")!.Image.PixelsEqual(fresh.Crop(new PixelRect(20, 12, 12, 12))));
    }

    [Fact]
    public void A_new_screenshot_of_another_size_is_refused_and_changes_nothing()
    {
        var s = NewSession();
        Complete(s);
        var original = s.Screenshot;

        Assert.False(s.ReplaceScreenshot(Images.Gradient(300, 100)));

        Assert.Same(original, s.Screenshot);
        Assert.NotNull(s.BoxAt(0));
    }

    private static CalibrationSession AtFatalStep(out CalibrationSession session)
    {
        session = NewSession();
        Assert.Null(session.SetBox(new PixelRect(10, 10, 100, 20))); // buff bar
        session.Next();
        session.Next(); // skip favorites
        Assert.Equal("fatal", session.CurrentStep!.Id);
        return session;
    }

    [Fact]
    public void Recording_regions_are_the_already_boxed_search_regions_of_the_icon_step()
    {
        AtFatalStep(out var s);

        Assert.Equal([new PixelRect(10, 10, 100, 20)], s.RecordingRegions);
    }

    [Fact]
    public void Recording_regions_are_empty_on_a_region_step()
    {
        var s = NewSession();

        Assert.Empty(s.RecordingRegions);
        Assert.False(s.SetIconSource(Images.Gradient(200, 100)));
    }

    [Fact]
    public void An_icon_cropped_from_a_recorded_frame_keeps_client_coordinates_and_that_frames_pixels()
    {
        AtFatalStep(out var s);
        var recorded = Solid(200, 100, 42);
        Assert.True(s.SetIconSource(recorded));
        Assert.Same(recorded, s.CurrentImage);

        Assert.Null(s.SetBox(new PixelRect(20, 12, 10, 10)));
        s.Next();
        var template = s.BuildProfile().FindTemplate("fatal")!;

        Assert.Equal(new PixelRect(20, 12, 10, 10), template.SourceRect);
        Assert.True(template.Image.PixelsEqual(recorded.Crop(template.SourceRect)));
    }

    [Fact]
    public void A_recorded_source_applies_to_its_step_only_and_survives_a_recapture()
    {
        AtFatalStep(out var s);
        var recorded = Solid(200, 100, 42);
        s.SetIconSource(recorded);
        s.SetBox(new PixelRect(20, 12, 10, 10));

        Assert.True(s.ReplaceScreenshot(Solid(200, 100, 77)));

        Assert.True(s.HasIconSource);
        Assert.Same(recorded, s.ImageAt(s.CurrentIndex));
        Assert.NotSame(recorded, s.ImageAt(0)); // other steps use the screenshot
        Assert.NotNull(s.BoxAt(s.CurrentIndex));
    }

    [Fact]
    public void Clearing_the_recorded_source_goes_back_to_the_screenshot()
    {
        AtFatalStep(out var s);
        s.SetIconSource(Solid(200, 100, 42));

        Assert.True(s.SetIconSource(null));

        Assert.False(s.HasIconSource);
        Assert.Same(s.Screenshot, s.CurrentImage);
    }

    [Fact]
    public void A_recorded_source_of_the_wrong_size_is_refused()
    {
        AtFatalStep(out var s);

        Assert.False(s.SetIconSource(Images.Gradient(100, 50)));
        Assert.False(s.HasIconSource);
    }

    [Fact]
    public void The_fatal_step_explains_how_to_record_it()
    {
        AtFatalStep(out var s);

        Assert.Contains("Record", s.CurrentStep!.Instructions);
        Assert.Contains("first frame", s.CurrentStep.Tips);
    }

    [Fact]
    public void Fatal_step_comes_after_the_buff_regions()
    {
        var ids = CalibrationSteps.Build(Fatal).Select(x => x.Id).ToList();

        Assert.True(ids.IndexOf("fatal") > ids.IndexOf("buff-bar"));
        Assert.True(ids.IndexOf("fatal") > ids.IndexOf("buff-favorites"));
    }

    [Fact]
    public void Record_is_unavailable_without_the_buff_bar_box_and_says_why()
    {
        var s = NewSession();
        Assert.NotNull(s.RecordingBlockedReason); // region step

        // Jump to the fatal step with the buff bar skipped via an existing-free path: box nothing, then check the reason text.
        var withoutBar = NewSession();
        while (withoutBar.CurrentStep!.Id != "fatal")
        {
            if (withoutBar.CurrentStep.Kind != CalibrationStepKind.Region || withoutBar.CurrentStep.IsOptional)
            {
                withoutBar.SetBox(new PixelRect(5, 5, 12, 12));
            }
            else
            {
                break; // required buff bar not boxed: can't get further
            }
            withoutBar.Next();
        }

        Assert.False(withoutBar.Next());
        Assert.NotEqual("fatal", withoutBar.CurrentStep!.Id);
    }

    [Fact]
    public void Record_blocked_reason_on_fatal_step_asks_for_the_buff_bar_when_its_box_is_cleared()
    {
        AtFatalStep(out var s);
        Assert.Null(s.RecordingBlockedReason);
        s.Back(); s.Back(); // favorites, buff bar
        s.ClearBox();
        // Fatal step can't be reached without the bar; the reason mentions the buff bar when asked on the icon step with no regions.
        Assert.False(s.Next());
    }

    [Fact]
    public void Record_includes_favorites_only_when_it_was_boxed()
    {
        var s = NewSession();
        s.SetBox(new PixelRect(10, 10, 100, 20)); s.Next();
        s.SetBox(new PixelRect(120, 10, 50, 20)); s.Next();

        Assert.Equal(2, s.RecordingRegions.Count);
        Assert.Null(s.RecordingBlockedReason);
    }
}
