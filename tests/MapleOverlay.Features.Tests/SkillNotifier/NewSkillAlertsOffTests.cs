using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>A skill the player adds starts with all four alerts off; everything else still follows the defaults.</summary>
public class NewSkillAlertsOffTests
{
    private static void AssertAllOff(WatchedSkill skill)
    {
        Assert.False(skill.ShowBanner);
        Assert.False(skill.PlaySound);
        Assert.False(skill.Glow);
        Assert.False(skill.BorderGlow);
        Assert.True(skill.Enabled); // the skill itself is watched; only its alerts are off
    }

    [Fact]
    public void A_new_skill_starts_with_banner_sound_glow_and_screen_glow_off_but_takes_the_other_defaults()
    {
        var settings = new SkillNotifierSettings { GlowColor = "#FF0000", ScreenGlowColor = "#00FF00", ScreenGlowMilliseconds = 2500 };

        var skill = settings.AddSkill(null, startOff: true)!;

        AssertAllOff(skill);
        Assert.Equal("#FF0000", skill.GlowColor);
        Assert.Equal("#00FF00", skill.BorderColor);
        Assert.Equal(2500, skill.BorderMilliseconds);
    }

    [Fact]
    public void Turning_one_alert_on_leaves_the_others_off()
    {
        var skill = new SkillNotifierSettings().AddSkill(null, startOff: true)!;
        skill.PlaySound = true;
        Assert.True(skill.PlaySound);
        Assert.False(skill.ShowBanner);
        Assert.False(skill.Glow);
        Assert.False(skill.BorderGlow);
    }

    [Fact]
    public void Existing_skills_and_the_fixed_burst_entries_are_unchanged()
    {
        var settings = new SkillNotifierSettings();
        var old = settings.AddSkill("Old")!;
        settings.AddSkill(null, startOff: true);

        Assert.True(old.ShowBanner && old.PlaySound && old.Glow);
        Assert.Equal(2, settings.ReadyChecks.Count);
        Assert.All(settings.ReadyChecks, s => Assert.True(s.ShowBanner && s.PlaySound));
    }

    [Fact]
    public void A_preset_copy_keeps_each_skills_switches_and_new_skills_in_it_start_off()
    {
        var settings = new SkillNotifierSettings();
        var old = settings.AddSkill("Old")!;
        var added = settings.AddSkill(null, startOff: true)!;

        Assert.True(settings.AddPreset());
        Assert.True(settings.Skills.Single(s => s.Id == old.Id).ShowBanner);
        AssertAllOff(settings.Skills.Single(s => s.Id == added.Id));

        var fresh = settings.AddSkill(null, startOff: true)!;
        AssertAllOff(fresh);
        settings.SelectPreset(0);
        Assert.True(settings.Skills.Single(s => s.Id == old.Id).ShowBanner);
    }
}
