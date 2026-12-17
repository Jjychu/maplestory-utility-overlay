using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests.Wizard;

/// <summary>An icon another calibration provides, scaled, isn't missing in the wizard and isn't asked for in turn.</summary>
public class ScaledIconSessionTests
{
    private static CalibrationSession NewSession(CalibrationProfile? existing = null, params string[] scaled) =>
        new(Images.Gradient(200, 100), "default", CalibrationSessionTests.Fatal, existing, scaled);

    [Fact]
    public void A_scaled_icon_is_not_missing_and_not_asked_for()
    {
        var s = NewSession(scaled: "fatal");
        var icon = s.Steps.ToList().FindIndex(step => step.Id == "fatal");

        Assert.True(s.IsScaled(icon));
        Assert.DoesNotContain(s.FindMissing(), step => step.Id == "fatal");
        Assert.Contains(s.FindMissing(), step => step.Id == KnownRegions.BuffBar); // the regions still are
    }

    [Fact]
    public void Going_through_the_steps_skips_a_scaled_icon_and_lands_on_the_review()
    {
        var s = NewSession(scaled: "fatal");
        s.SetBox(new PixelRect(10, 10, 100, 50)); // buff bar
        Assert.True(s.Next());
        Assert.True(s.Next()); // buff favorites is optional: skip

        Assert.True(s.IsReview);
        Assert.Empty(s.FindMissing());
    }

    [Fact]
    public void Drawing_the_icon_replaces_the_scaled_one()
    {
        var s = NewSession(scaled: "fatal");
        var icon = s.Steps.ToList().FindIndex(step => step.Id == "fatal");
        s.GoTo(icon);
        Assert.True(s.CanAdvance); // a scaled icon needs no box

        s.SetBox(new PixelRect(20, 20, s.IconSize.Width, s.IconSize.Height));

        Assert.False(s.IsScaled(icon));
        s.ClearBox();
        Assert.True(s.IsScaled(icon)); // cleared again: back to the scaled one
    }

    [Fact]
    public void An_icon_with_a_saved_box_is_not_scaled()
    {
        var saved = new CalibrationProfile(new ProfileKey(new PixelSize(200, 100), "default"), new PixelSize(20, 20),
            new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(10, 10, 150, 40) },
            [new IconTemplate("fatal", "Fatal", [KnownRegions.BuffBar], new PixelRect(12, 12, 20, 20), Images.Gradient(20, 20))]);

        var s = NewSession(saved, "fatal");

        Assert.False(s.IsScaled(s.Steps.ToList().FindIndex(step => step.Id == "fatal")));
    }

    [Fact]
    public void Without_scaled_icons_nothing_changes()
    {
        var s = NewSession();

        Assert.Contains(s.FindMissing(), step => step.Id == "fatal");
    }

    [Fact]
    public void An_icon_of_a_feature_that_is_off_is_optional_and_is_saved_without_the_label()
    {
        var needs = new CalibrationRequirements(
            [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
            [new IconRequirement(
                "summon-1", "Janus icon" + CalibrationSession.FeatureOffLabel, [KnownRegions.BuffBar], IsOptional: true)]);
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", needs, null);
        s.SetBox(new PixelRect(10, 10, 100, 50));
        Assert.True(s.Next());
        s.SetBox(new PixelRect(20, 20, s.IconSize.Width, s.IconSize.Height));

        Assert.DoesNotContain(s.FindMissing(), step => step.Id == "summon-1");
        Assert.Equal("Janus icon", s.BuildProfile().FindTemplate("summon-1")!.Name);
    }
}
