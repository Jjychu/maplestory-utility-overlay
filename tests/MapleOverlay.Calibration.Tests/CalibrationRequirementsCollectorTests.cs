using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests;

public class CalibrationRequirementsCollectorTests
{
    private static readonly RegionRequirement BuffBar = new(KnownRegions.BuffBar, "Buff bar");
    private static readonly RegionRequirement Favorites = new(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true);
    private static readonly RegionRequirement Quickslots = new(KnownRegions.Quickslots, "Quickslots");

    [Fact]
    public void Collect_merges_enabled_modules()
    {
        var fatal = new FakeModule("fatal", new CalibrationRequirements(
            [BuffBar, Favorites],
            [new IconRequirement("fatal", "Fatal", [KnownRegions.BuffBar, KnownRegions.BuffFavorites])]));
        var skills = new FakeModule("skills", new CalibrationRequirements(
            [Quickslots],
            [new IconRequirement("skill-r", "Skill R", [KnownRegions.Quickslots])]));
        var none = new FakeModule("sample", CalibrationRequirements.None);

        var merged = CalibrationRequirementsCollector.Collect([fatal, none, skills]);

        Assert.Equal([KnownRegions.BuffBar, KnownRegions.BuffFavorites, KnownRegions.Quickslots], merged.Regions.Select(r => r.RegionId));
        Assert.Equal(["fatal", "skill-r"], merged.Icons.Select(i => i.IconId));
    }

    [Fact]
    public void Collect_of_no_modules_needs_nothing()
    {
        var merged = CalibrationRequirementsCollector.Collect([]);

        Assert.Empty(merged.Regions);
        Assert.Empty(merged.Icons);
    }

    [Fact]
    public void Shared_region_is_required_if_any_module_requires_it()
    {
        var optionalFirst = new CalibrationRequirements([Favorites], []);
        var requiredLater = new CalibrationRequirements([Favorites with { IsOptional = false, DisplayName = "Other name" }], []);

        var merged = CalibrationRequirementsCollector.Merge([optionalFirst, requiredLater]);

        var region = Assert.Single(merged.Regions);
        Assert.False(region.IsOptional);
        Assert.Equal("Buff favorites", region.DisplayName);
    }

    [Fact]
    public void Shared_region_stays_optional_if_all_say_optional()
    {
        var merged = CalibrationRequirementsCollector.Merge(
            [new CalibrationRequirements([Favorites], []), new CalibrationRequirements([Favorites], [])]);

        Assert.True(Assert.Single(merged.Regions).IsOptional);
    }

    [Fact]
    public void Shared_icon_is_required_if_any_set_requires_it()
    {
        var optional = new IconRequirement("pic", "Picture", [], Anywhere: true, IsOptional: true);

        Assert.True(Assert.Single(CalibrationRequirementsCollector.Merge(
            [new CalibrationRequirements([], [optional]), new CalibrationRequirements([], [optional])]).Icons).IsOptional);
        Assert.False(Assert.Single(CalibrationRequirementsCollector.Merge(
            [new CalibrationRequirements([], [optional]), new CalibrationRequirements([], [optional with { IsOptional = false }])]).Icons).IsOptional);
    }

    [Fact]
    public void Shared_icon_is_searched_in_the_union_of_regions()
    {
        var a = new CalibrationRequirements([BuffBar], [new IconRequirement("fatal", "Fatal", [KnownRegions.BuffBar])]);
        var b = new CalibrationRequirements(
            [BuffBar, Favorites],
            [new IconRequirement("fatal", "Fatal (b)", [KnownRegions.BuffFavorites, KnownRegions.BuffBar])]);

        var merged = CalibrationRequirementsCollector.Merge([a, b]);

        var icon = Assert.Single(merged.Icons);
        Assert.Equal("Fatal", icon.DisplayName);
        Assert.Equal([KnownRegions.BuffBar, KnownRegions.BuffFavorites], icon.SearchRegionIds);
    }

    private sealed class FakeModule(string id, CalibrationRequirements requirements) : IFeatureModule
    {
        public string Id => id;

        public string DisplayName => id;

        public CalibrationRequirements CalibrationRequirements => requirements;

        public void Initialize(IModuleContext context)
        {
        }

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public object? CreateWidget() => null;

        public object? CreateSettingsView() => null;
    }
}
