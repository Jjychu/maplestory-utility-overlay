using System.Text.Json;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Core.Tests.Alerts;

public class PlainGlowTests
{
    [Fact]
    public void Size_and_sides_are_kept_in_range_and_saved()
    {
        var glow = new ScreenGlowOptions { SizePercent = 999, Sides = 0 };
        Assert.Equal((ScreenGlowLimits.MaxSizePercent, (int)ScreenSides.All), (glow.SizePercent, glow.Sides));

        glow.SizePercent = 1;
        glow.Sides = (int)(ScreenSides.Top | ScreenSides.Bottom);
        var loaded = JsonSerializer.Deserialize<ScreenGlowOptions>(JsonSerializer.Serialize(glow))!;

        Assert.Equal((ScreenGlowLimits.MinSizePercent, 5), (loaded.SizePercent, loaded.Sides));
        Assert.True(loaded.SameAs(glow));
        Assert.Equal(glow.Signature(), glow.Clone().Signature());
    }

    [Fact]
    public void Where_the_particles_are_is_unset_by_default_saved_and_part_of_the_look()
    {
        var old = JsonSerializer.Deserialize<ScreenGlowOptions>("""{"Pattern":"Rain"}""")!;
        Assert.Equal(ScreenGlowArea.Own, old.Area);
        Assert.Equal(ScreenGlowArea.WholeScreen, ScreenGlowLimits.AreaOf(ScreenGlowPattern.Rain, old.Area));
        Assert.Equal(ScreenGlowArea.Edges, ScreenGlowLimits.AreaOf(ScreenGlowPattern.Fireflies, old.Area));
        Assert.Equal(ScreenGlowArea.Own, ScreenGlowLimits.AreaFor(ScreenGlowPattern.Rain, ScreenGlowArea.WholeScreen));

        var picked = new ScreenGlowOptions { Pattern = ScreenGlowPattern.Rain, Area = ScreenGlowArea.Edges };
        var loaded = JsonSerializer.Deserialize<ScreenGlowOptions>(JsonSerializer.Serialize(picked))!;
        Assert.Equal(ScreenGlowArea.Edges, loaded.Area);
        Assert.True(loaded.SameAs(picked));
        Assert.False(old.SameAs(picked));
        Assert.Equal(ScreenGlowArea.Edges, ScreenGlowLimits.LookOf(loaded).Area);
    }

    [Fact]
    public void Choppy_is_off_by_default_saved_and_part_of_the_look_only_where_the_pattern_can_be()
    {
        var old = JsonSerializer.Deserialize<ScreenGlowOptions>("""{"Pattern":"Rain"}""")!;
        Assert.False(ScreenGlowLimits.LookOf(old).Choppy);

        var picked = new ScreenGlowOptions { Pattern = ScreenGlowPattern.Rain, Choppy = true };
        var loaded = JsonSerializer.Deserialize<ScreenGlowOptions>(JsonSerializer.Serialize(picked))!;
        Assert.True(loaded.SameAs(picked));
        Assert.False(old.SameAs(picked));
        Assert.NotEqual(old.Signature(), picked.Signature());
        Assert.True(ScreenGlowLimits.LookOf(loaded).Choppy);
        loaded.Pattern = ScreenGlowPattern.Edges;
        Assert.False(ScreenGlowLimits.LookOf(loaded).Choppy);
    }

    [Fact]
    public void A_look_carries_the_size_only_where_the_pattern_has_one()
    {
        var glow = new ScreenGlowOptions { Pattern = ScreenGlowPattern.SolidFrame, SizePercent = 150, Sides = (int)ScreenSides.Top };
        var look = ScreenGlowLimits.LookOf(glow);
        Assert.Equal((150, (int)ScreenSides.Top), (look.SizePercent, look.Sides));

        glow.Pattern = ScreenGlowPattern.Rain;
        Assert.Null(ScreenGlowLimits.LookOf(glow).SizePercent);
    }

    [Theory]
    [InlineData(ScreenGlowPattern.SolidFrame)]
    [InlineData(ScreenGlowPattern.NeonFrame)]
    [InlineData(ScreenGlowPattern.CornerMarks)]
    public void The_new_frames_are_plain_glows_with_a_size(ScreenGlowPattern pattern)
    {
        Assert.True(ScreenGlowLimits.IsBasic(pattern));
        Assert.True(ScreenGlowLimits.IsFrame(pattern));
        Assert.True(ScreenGlowLimits.HasSize(pattern));
        Assert.False(ScreenGlowLimits.Moves(pattern));
    }
}
