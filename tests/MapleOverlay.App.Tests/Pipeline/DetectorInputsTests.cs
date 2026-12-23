using MapleOverlay.App.Pipeline;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>What makes the detectors be rebuilt, and what must not.</summary>
public class DetectorInputsTests
{
    private string _bar = "bar";
    private string[] _countdowns = ["a", "b"];
    private QuickslotWatch _watch = new("skill", new QuickslotSlot(0, 3), Icon(2, 2, 10));
    private readonly DetectorInputs _inputs;

    public DetectorInputsTests() => _inputs = new DetectorInputs(() => _bar, () => [_watch], () => _countdowns);

    private static TemplateImageData Icon(int width, int height, byte shade) =>
        new(width, height, Enumerable.Repeat(shade, width * height * 4).ToArray());

    private static QuickslotWatchLook Look(string id, byte shade) => new(id, Icon(2, 2, shade));

    // Changed exactly once: the check remembers what it was told.
    private void AssertChanged()
    {
        Assert.True(_inputs.Changed());
        Assert.False(_inputs.Changed());
    }

    [Fact]
    public void Nothing_changed_is_no_rebuild()
    {
        Assert.False(_inputs.Changed());

        // Modules build new records on every read; equal ones, on new arrays too, change nothing.
        _watch = _watch with { Icon = Icon(2, 2, 10) };
        Assert.False(_inputs.Changed());
    }

    [Fact]
    public void The_skill_the_slot_and_the_way_it_is_watched_each_rebuild()
    {
        _watch = _watch with { SkillId = "other" };
        AssertChanged();
        _watch = _watch with { Slot = new QuickslotSlot(1, 3) };
        AssertChanged();
        _watch = _watch with { Slot = null };
        AssertChanged();
        _watch = _watch with { NoFlash = true };
        AssertChanged();
        _watch = _watch with { ReadsCooldown = true };
        AssertChanged();
        _watch = _watch with { ReadsCooldown = false };
        AssertChanged();
    }

    [Fact]
    public void A_picture_rebuilds_by_its_size_and_its_pixels()
    {
        _watch = _watch with { Icon = Icon(2, 2, 11) }; // picked again at the same size
        AssertChanged();
        _watch = _watch with { Icon = Icon(2, 4, 11) };
        AssertChanged();
        _watch = _watch with { Icon = new TemplateImageData(4, 2, _watch.Icon!.Bgra) }; // the same pixels, another shape
        AssertChanged();
        _watch = _watch with { Icon = null };
        AssertChanged();
    }

    [Fact]
    public void Each_of_the_two_looks_rebuilds_by_its_id_and_picture()
    {
        _watch = _watch with { Looks = [Look("skill", 10), Look("look", 20)] };
        AssertChanged();
        _watch = _watch with { Looks = [Look("skill", 11), Look("look", 20)] };
        AssertChanged();
        _watch = _watch with { Looks = [Look("skill", 11), Look("look", 21)] };
        AssertChanged();
        _watch = _watch with { Looks = [Look("skill", 11), Look("other", 21)] };
        AssertChanged();
        _watch = _watch with { Looks = [Look("skill", 11), new QuickslotWatchLook("other", null)] };
        AssertChanged();
        _watch = _watch with { Looks = null };
        AssertChanged();
    }

    [Fact]
    public void The_bar_and_the_countdown_icons_rebuild()
    {
        _bar = "another bar";
        AssertChanged();
        _countdowns = ["a", "c"];
        AssertChanged();
        _countdowns = ["c", "a"]; // the order is no change
        Assert.False(_inputs.Changed());
    }

    [Fact]
    public void A_rename_or_a_colour_is_no_rebuild_but_a_mid_cooldown_reset_or_a_new_picture_is()
    {
        var module = new SkillNotifierModule();
        var skill = module.Settings.AddSkill("Skill")!;
        skill.Slot = new QuickslotSlot(0, 3);
        skill.Icon = SkillIcon.From(Icon(2, 2, 10));
        var inputs = new DetectorInputs(() => "bar", () => module.QuickslotWatches, () => []);

        skill.Name = "Renamed";
        skill.GlowColor = "#102030";
        skill.BorderColor = "#405060";
        Assert.False(inputs.Changed());

        skill.ResetsMidCooldown = true;
        Assert.True(inputs.Changed());

        skill.Icon = SkillIcon.From(Icon(2, 2, 11));
        Assert.True(inputs.Changed());
    }
}
