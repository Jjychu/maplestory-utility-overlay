using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests.Wizard;

public class TemplateScalingTests
{
    private static readonly PixelSize P720 = new(1280, 720);
    private static readonly PixelSize P768 = new(1366, 768);
    private static readonly PixelSize P1080 = new(1920, 1080);
    private static readonly PixelSize P1440 = new(2560, 1440);

    private static TemplateImage Solid(int size, byte blue) =>
        new(size, size, Enumerable.Range(0, size * size).SelectMany(_ => new byte[] { blue, 0, 0, 255 }).ToArray());

    private static IconTemplate Icon(string id, int size, byte blue = 100, params string[] regions) =>
        new(id, id, regions.Length == 0 ? [KnownRegions.BuffBar, KnownRegions.BuffFavorites] : regions,
            new PixelRect(20, 20, size, size), Solid(size, blue));

    private static CalibrationProfile Profile(PixelSize size, string uiScale, int iconSize, params IconTemplate[] templates) =>
        new(new ProfileKey(size, uiScale), new PixelSize(iconSize, iconSize),
            new Dictionary<string, PixelRect>
            {
                [KnownRegions.BuffBar] = new(size.Width - 400, 0, 400, 150),
                [KnownRegions.BuffFavorites] = new(size.Width - 700, size.Height - 200, 200, 100),
                [KnownRegions.Quickslots] = new(size.Width - 600, size.Height - 100, 500, 90),
            },
            templates);

    [Fact]
    public void A_whole_number_ratio_repeats_pixels_like_the_game_does_at_twice_the_size()
    {
        var image = new TemplateImage(2, 1, [1, 1, 1, 255, 9, 9, 9, 255]);

        var doubled = TemplateScaling.Scale(image, 2);

        Assert.Equal((4, 2), (doubled.Width, doubled.Height));
        for (var row = 0; row < 2; row++)
        {
            Assert.Equal(new byte[] { 1, 1, 1, 255, 1, 1, 1, 255, 9, 9, 9, 255, 9, 9, 9, 255 }, doubled.Pixels.Span.Slice(row * 16, 16).ToArray());
        }
    }

    [Fact]
    public void A_ratio_of_one_is_the_same_image()
    {
        var image = Solid(32, 50);

        Assert.Same(image, TemplateScaling.Scale(image, 1));
    }

    [Theory]
    [InlineData(32, 1.40625, 45)] // 1080p Default
    [InlineData(32, 1.5625, 50)] // 1200p Default
    [InlineData(32, 1.875, 60)] // 1440p Default
    [InlineData(64, 0.5, 32)]
    [InlineData(45, 2.0 / 1.40625, 64)]
    public void Sides_round_to_the_size_the_game_draws(int side, double ratio, int expected)
    {
        var scaled = TemplateScaling.Scale(Solid(side, 10), ratio);

        Assert.Equal((expected, expected), (scaled.Width, scaled.Height));
    }

    [Fact]
    public void A_buff_icon_the_target_lacks_is_scaled_from_the_other_calibration()
    {
        var target = Profile(P1440, "ideal", 64);
        var source = Profile(P720, "default", 32, Icon("fatal", 32));

        var completed = TemplateScaling.Complete(target, [source]);

        var fatal = Assert.IsType<IconTemplate>(completed.Profile.FindTemplate("fatal"));
        Assert.Equal((64, 64), (fatal.Image.Width, fatal.Image.Height));
        Assert.Equal(new ScaledIcon("fatal", source.Key, 2), Assert.Single(completed.Scaled));
        Assert.True(fatal.SourceRect.FitsInside(P1440));
        Assert.Null(target.FindTemplate("fatal")); // the profile it was given is untouched
    }

    [Fact]
    public void A_template_the_target_has_is_kept()
    {
        var target = Profile(P1440, "ideal", 64, Icon("fatal", 64, blue: 7));
        var source = Profile(P720, "default", 32, Icon("fatal", 32, blue: 200));

        var completed = TemplateScaling.Complete(target, [source]);

        Assert.Empty(completed.Scaled);
        Assert.Same(target, completed.Profile);
    }

    [Fact]
    public void The_boss_bind_icon_has_no_region_and_is_scaled_like_a_buff_icon()
    {
        var target = Profile(P1440, "ideal", 64);
        var source = Profile(P720, "default", 32, new IconTemplate(
            KnownIcons.BossBind, "Bind icon", [], new PixelRect(279, 20, 32, 32), Solid(32, 80)));

        var completed = TemplateScaling.Complete(target, [source]);

        var bind = Assert.IsType<IconTemplate>(completed.Profile.FindTemplate(KnownIcons.BossBind));
        Assert.Equal((64, 64), (bind.Image.Width, bind.Image.Height));
        Assert.Empty(bind.SearchRegionIds);
        Assert.Equal(new ScaledIcon(KnownIcons.BossBind, source.Key, 2), Assert.Single(completed.Scaled));
        Assert.Equal(KnownIcons.BossBind, Assert.Single(TemplateScaling.Available(target.Key, [source])).IconId);
        Assert.Equal((64, 64), (TemplateScaling.ScaleTo(target.Key, KnownIcons.BossBind, [source])!.Image.Width, 64));
    }

    [Fact]
    public void The_boss_bind_icon_is_scaled_at_a_size_with_no_buff_regions_too()
    {
        var target = new CalibrationProfile(new ProfileKey(P1440, "ideal"), new PixelSize(64, 64), new Dictionary<string, PixelRect>(), []);
        var source = Profile(P720, "default", 32, new IconTemplate(
            KnownIcons.BossBind, "Bind icon", [], new PixelRect(279, 20, 32, 32), Solid(32, 80)));

        Assert.NotNull(TemplateScaling.Complete(target, [source]).Profile.FindTemplate(KnownIcons.BossBind));
    }

    [Fact]
    public void An_icon_with_no_region_that_is_not_the_bind_icon_is_not_scaled()
    {
        var target = Profile(P1440, "ideal", 64);
        var source = Profile(P720, "default", 32, new IconTemplate("anything", "Anything", [], new PixelRect(0, 0, 32, 32), Solid(32, 5)));

        Assert.Empty(TemplateScaling.Complete(target, [source]).Scaled);
    }

    [Fact]
    public void Quickslot_icons_are_not_scaled()
    {
        var target = Profile(P1440, "ideal", 64);
        var source = Profile(P720, "default", 32, Icon("skill-notifier-1", 32, regions: KnownRegions.Quickslots));

        Assert.Empty(TemplateScaling.Complete(target, [source]).Scaled);
    }

    [Fact]
    public void An_icon_whose_search_regions_the_target_lacks_is_skipped()
    {
        var bar = new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(2100, 0, 400, 150) };
        var target = new CalibrationProfile(new ProfileKey(P1440, "ideal"), new PixelSize(64, 64), bar, []);
        var source = Profile(P720, "default", 32, Icon("summon", 32, regions: KnownRegions.BuffFavorites));

        Assert.Empty(TemplateScaling.Complete(target, [source]).Scaled);
    }

    [Fact]
    public void Only_the_regions_the_target_has_are_searched()
    {
        var bar = new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(2100, 0, 400, 150) };
        var target = new CalibrationProfile(new ProfileKey(P1440, "ideal"), new PixelSize(64, 64), bar, []);
        var source = Profile(P720, "default", 32, Icon("fatal", 32));

        var fatal = TemplateScaling.Complete(target, [source]).Profile.FindTemplate("fatal");

        Assert.Equal([KnownRegions.BuffBar], fatal!.SearchRegionIds);
    }

    [Fact]
    public void The_closest_scale_is_the_source_the_same_scale_first_then_a_doubling()
    {
        // 1366x768 Default is 1x, like 1280x720: the picture is copied as it is.
        var target = Profile(P768, "default", 32);
        var same = Profile(P720, "default", 32, Icon("fatal", 32, blue: 11));
        var doubled = Profile(P1440, "ideal", 64, Icon("fatal", 64, blue: 222));
        var other = Profile(P1080, "default", 45, Icon("fatal", 45, blue: 99));

        var completed = TemplateScaling.Complete(target, [doubled, other, same]);

        var scaled = Assert.Single(completed.Scaled);
        Assert.Equal((same.Key, 1.0), (scaled.From, scaled.Ratio));
        Assert.Equal(11, completed.Profile.FindTemplate("fatal")!.Image.Pixels.Span[0]);

        // Without the same scale, exactly half beats a nearer but untidy ratio.
        var next = TemplateScaling.Complete(target, [other, doubled]);
        Assert.Equal(doubled.Key, Assert.Single(next.Scaled).From);
    }

    [Fact]
    public void A_target_is_never_filled_from_itself()
    {
        var target = Profile(P720, "default", 32);

        Assert.Empty(TemplateScaling.Complete(target, [Profile(P720, "default", 32, Icon("fatal", 32))]).Scaled);
    }

    [Fact]
    public void Resolve_counts_a_scaled_icon_as_calibrated_and_reports_it()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        store.Save(Profile(P720, "default", 32, Icon("fatal", 32)));
        store.Save(Profile(P1440, "ideal", 64));

        var check = ProfileResolver.Resolve(store, P1440, "ideal", CalibrationSessionTests.Fatal);

        Assert.Equal(CalibrationStatus.Ready, check.Status);
        Assert.Equal("fatal", Assert.Single(check.Scaled!).IconId);
        Assert.NotNull(check.Profile!.FindTemplate("fatal"));
        // The wizard's view is the saved profile, so a scaled icon is never saved as a calibrated one.
        Assert.Null(ProfileResolver.Find(store, new ProfileKey(P1440, "ideal"))!.FindTemplate("fatal"));
    }

    [Fact]
    public void Completed_profiles_follow_the_profiles_on_disk()
    {
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        var target = new ProfileKey(P1440, "ideal");
        store.Save(Profile(P1440, "ideal", 64));
        Assert.Empty(ProfileResolver.FindCompleted(store, target)!.Scaled);

        store.Save(Profile(P720, "default", 32, Icon("fatal", 32)));
        Assert.Single(ProfileResolver.FindCompleted(store, target)!.Scaled);

        store.Delete(new ProfileKey(P720, "default"));
        Assert.Empty(ProfileResolver.FindCompleted(store, target)!.Scaled);
        Assert.Null(ProfileResolver.FindCompleted(store, new ProfileKey(P1080, "default")));
    }

    [Fact]
    public void Available_lists_the_icons_a_size_without_a_profile_could_be_given()
    {
        var doubled = Profile(P1440, "ideal", 64, Icon("fatal", 64), Icon("skill-notifier-1", 64, regions: KnownRegions.Quickslots));
        var one = Profile(P720, "default", 32, Icon("fatal", 32), Icon("summon-janus", 32));

        var available = TemplateScaling.Available(new ProfileKey(P1080, "default"), [doubled, one]);

        Assert.Equal(["fatal", "summon-janus"], available.Select(a => a.IconId).Order());
        Assert.DoesNotContain(available, a => a.IconId == "skill-notifier-1");
        Assert.Empty(TemplateScaling.Available(new ProfileKey(P720, "default"), [one])); // never from itself
    }

    [Fact]
    public void ScaleTo_gives_one_icon_for_a_size_without_a_profile()
    {
        var source = Profile(P720, "default", 32, Icon("fatal", 32, blue: 33));

        var icon = TemplateScaling.ScaleTo(new ProfileKey(P1440, "ideal"), "fatal", [source]);

        Assert.NotNull(icon);
        Assert.Equal((64, 64), (icon.Image.Width, icon.Image.Height));
        Assert.Equal(33, icon.Image.Pixels.Span[0]);
        Assert.Null(TemplateScaling.ScaleTo(new ProfileKey(P1440, "ideal"), "summon-janus", [source]));
        Assert.Null(TemplateScaling.ScaleTo(new ProfileKey(P720, "default"), "fatal", [source])); // never from itself
    }
}
