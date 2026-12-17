using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests;

public class CalibrationProfileTests
{
    internal static readonly ProfileKey Key720 = new(new PixelSize(1280, 720), "default");

    internal static IconTemplate Fatal(PixelRect? source = null, params string[] regions)
    {
        var rect = source ?? new PixelRect(713, 592, 32, 32);
        return new IconTemplate(
            "fatal", "Fatal",
            regions.Length == 0 ? [KnownRegions.BuffBar, KnownRegions.BuffFavorites] : regions,
            rect,
            Images.Gradient(rect.Width, rect.Height));
    }

    internal static Dictionary<string, PixelRect> Regions720() => new()
    {
        [KnownRegions.BuffBar] = new PixelRect(840, 0, 440, 180),
        [KnownRegions.BuffFavorites] = new PixelRect(710, 560, 135, 65),
        [KnownRegions.Quickslots] = new PixelRect(708, 638, 527, 70),
    };

    internal static CalibrationProfile Sample() => new(Key720, new PixelSize(32, 32), Regions720(), [Fatal()]);

    [Fact]
    public void Valid_profile_exposes_regions_and_templates()
    {
        var profile = Sample();

        Assert.True(profile.TryGetRegion(KnownRegions.BuffBar, out var bar));
        Assert.Equal(new PixelRect(840, 0, 440, 180), bar);
        Assert.False(profile.TryGetRegion(KnownRegions.BossHpBar, out _));
        Assert.Equal("Fatal", profile.FindTemplate("fatal")!.Name);
        Assert.Null(profile.FindTemplate("other"));
    }

    [Fact]
    public void Region_outside_client_area_is_rejected()
    {
        var regions = Regions720();
        regions[KnownRegions.BossHpBar] = new PixelRect(240, 0, 1100, 50);

        var ex = Assert.Throws<CalibrationProfileException>(() => new CalibrationProfile(Key720, new PixelSize(32, 32), regions, []));
        Assert.Contains("boss-hp-bar", ex.Message);
    }

    [Fact]
    public void Template_searched_in_unknown_region_is_rejected()
    {
        var ex = Assert.Throws<CalibrationProfileException>(() =>
            new CalibrationProfile(Key720, new PixelSize(32, 32), Regions720(), [Fatal(null, KnownRegions.BossHpBar)]));
        Assert.Contains("boss-hp-bar", ex.Message);
    }

    [Fact]
    public void Duplicate_template_ids_are_rejected()
    {
        Assert.Throws<CalibrationProfileException>(() =>
            new CalibrationProfile(Key720, new PixelSize(32, 32), Regions720(), [Fatal(), Fatal()]));
    }

    [Fact]
    public void Template_source_outside_client_area_is_rejected()
    {
        Assert.Throws<CalibrationProfileException>(() =>
            new CalibrationProfile(Key720, new PixelSize(32, 32), Regions720(), [Fatal(new PixelRect(1270, 700, 32, 32))]));
    }

    [Fact]
    public void Icon_size_must_be_positive()
    {
        Assert.Throws<CalibrationProfileException>(() =>
            new CalibrationProfile(Key720, new PixelSize(0, 32), Regions720(), []));
    }

    [Fact]
    public void Template_image_may_differ_from_source_size_when_resampled()
    {
        var template = new IconTemplate("fatal", "Fatal", [KnownRegions.BuffBar], new PixelRect(0, 0, 32, 32), Images.Gradient(31, 32));

        Assert.Equal(new PixelSize(31, 32), template.Image.Size);
        Assert.Equal(new PixelSize(32, 32), template.SourceRect.Size);
    }

    [Fact]
    public void FindGaps_reports_missing_required_regions_and_icons_only()
    {
        var profile = new CalibrationProfile(
            Key720,
            new PixelSize(32, 32),
            new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(840, 0, 440, 180) },
            [Fatal(null, KnownRegions.BuffBar)]);
        var requirements = new CalibrationRequirements(
            [
                new RegionRequirement(KnownRegions.BuffBar, "Buff bar"),
                new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true),
                new RegionRequirement(KnownRegions.Quickslots, "Quickslots"),
            ],
            [
                new IconRequirement("fatal", "Fatal", [KnownRegions.BuffBar, KnownRegions.BuffFavorites]),
                new IconRequirement("other", "Other", [KnownRegions.Quickslots]),
            ]);

        var gaps = profile.FindGaps(requirements);

        Assert.False(gaps.IsComplete);
        Assert.Equal([KnownRegions.Quickslots], gaps.MissingRegions.Select(r => r.RegionId));
        Assert.Equal(["other"], gaps.MissingIcons.Select(i => i.IconId));
        Assert.True(profile.FindGaps(CalibrationRequirements.None).IsComplete);
    }

    [Fact]
    public void A_missing_optional_icon_is_not_a_gap()
    {
        var profile = new CalibrationProfile(Key720, new PixelSize(32, 32), new Dictionary<string, PixelRect>(), []);
        var requirements = new CalibrationRequirements(
            [], [new IconRequirement("burst-picture", "Burst banner icon", [], Anywhere: true, IsOptional: true)]);

        Assert.True(profile.FindGaps(requirements).IsComplete);
    }
}
