using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Core.Tests;

public class CalibrationRequirementsTests
{
    private static readonly RegionRequirement BuffBar = new(KnownRegions.BuffBar, "Buff bar");
    private static readonly RegionRequirement Favorites = new(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true);

    [Fact]
    public void None_requires_nothing()
    {
        Assert.Empty(CalibrationRequirements.None.Regions);
        Assert.Empty(CalibrationRequirements.None.Icons);
    }

    [Fact]
    public void Keeps_regions_and_icons_in_declaration_order()
    {
        var fatal = new IconRequirement("fatal", "Fatal", [KnownRegions.BuffBar, KnownRegions.BuffFavorites]);

        var requirements = new CalibrationRequirements([BuffBar, Favorites], [fatal]);

        Assert.Equal(new[] { BuffBar, Favorites }, requirements.Regions);
        Assert.Same(fatal, Assert.Single(requirements.Icons));
        Assert.True(requirements.Regions[1].IsOptional);
        Assert.False(requirements.Regions[0].IsOptional);
    }

    [Fact]
    public void Icon_must_be_searched_in_a_declared_region()
    {
        var icon = new IconRequirement("fatal", "Fatal", [KnownRegions.BuffFavorites]);

        var ex = Assert.Throws<ArgumentException>(() => new CalibrationRequirements([BuffBar], [icon]));
        Assert.Contains(KnownRegions.BuffFavorites, ex.Message);
    }

    [Fact]
    public void Icon_needs_at_least_one_search_region()
    {
        var icon = new IconRequirement("fatal", "Fatal", []);

        Assert.Throws<ArgumentException>(() => new CalibrationRequirements([BuffBar], [icon]));
    }

    [Fact]
    public void Duplicate_ids_are_rejected()
    {
        var icon = new IconRequirement("fatal", "Fatal", [KnownRegions.BuffBar]);

        Assert.Throws<ArgumentException>(() => new CalibrationRequirements([BuffBar, BuffBar], []));
        Assert.Throws<ArgumentException>(() => new CalibrationRequirements([BuffBar], [icon, icon]));
    }

    [Fact]
    public void Empty_ids_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => new CalibrationRequirements([new RegionRequirement(" ", "Blank")], []));
        Assert.Throws<ArgumentException>(() =>
            new CalibrationRequirements([BuffBar], [new IconRequirement("", "Blank", [KnownRegions.BuffBar])]));
    }
}
