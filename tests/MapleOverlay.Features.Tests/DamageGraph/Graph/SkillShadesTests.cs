using System.Text.Json;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.Tests.DamageGraph.Graph;

public class SkillShadesTests
{
    private static readonly AlertColor Orange = new(255, 122, 69), Purple = new(180, 77, 255), White = new(255, 255, 255);

    private static AlertColor Of(GraphOptions options, string id, string character = "me")
    {
        AlertColor.TryParse(new GraphColors(options, dark: true, character).Hex(GraphKeys.Skill(id)), out var color);
        return color;
    }

    private static double Nearest(IEnumerable<AlertColor> colors) =>
        colors.SelectMany((one, i) => colors.Skip(i + 1).Select(other => SkillShades.Distance(one, other))).Min();

    [Fact]
    public void Skills_have_the_colours_of_their_icons()
    {
        var options = new GraphOptions();
        options.GiveColors(["a", "b"], "me", id => id == "a" ? Orange : Purple);

        Assert.Equal((Orange, Purple), (Of(options, "a"), Of(options, "b")));
    }

    [Fact]
    public void Icons_of_nearly_the_same_colour_get_shades_that_are_told_apart_in_every_fight()
    {
        AlertColor? Icon(string id) => id switch { "a" => Orange, "b" => new(255, 126, 66), "c" => new(255, 118, 72), "d" => new(255, 130, 60), _ => Purple };
        var options = new GraphOptions();
        options.GiveColors(["a", "b", "c", "d"], "me", Icon);
        var given = new[] { "a", "b", "c", "d" }.Select(id => Of(options, id)).ToList();

        Assert.Equal(Orange, given[0]);
        Assert.True(Nearest(given.Take(3)) >= SkillShades.Apart);
        Assert.True(Nearest(given) >= 0.08, $"{Nearest(given)}"); // a fourth gets the best that is left
        Assert.Equal(4, given.Distinct().Count());
        // Another fight, with some of them and in another order, and a new one with it.
        Assert.False(options.GiveColors(["d", "b"], "me", Icon));
        Assert.True(options.GiveColors(["e", "d", "c", "b", "a"], "me", Icon));
        Assert.Equal(given, new[] { "a", "b", "c", "d" }.Select(id => Of(options, id)));
    }

    [Fact]
    public void Skills_of_another_character_are_not_in_the_way()
    {
        var options = new GraphOptions();
        options.GiveColors(["origin"], "me", _ => Orange);
        options.GiveColors(["origin", "b"], "other", id => id == "b" ? Orange : Purple);
        options.GiveColors(["c"], "me", _ => Orange);

        Assert.Equal((Orange, Purple, Orange), (Of(options, "origin"), Of(options, "origin", "other"), Of(options, "b", "other")));
        Assert.NotEqual(Orange, Of(options, "c"));
    }

    [Fact]
    public void Without_an_icon_or_with_a_grey_one_a_skill_gets_a_fixed_colour_that_is_not_taken()
    {
        AlertColor.TryParse(SkillShades.Fixed[0], out var pink);
        var options = new GraphOptions();
        options.GiveColors(["none", "grey", "a"], "me", id => id switch { "a" => pink, "grey" => White, _ => null });

        Assert.Equal(pink, Of(options, "a"));
        Assert.Equal((SkillShades.Fixed[1], SkillShades.Fixed[2]), (Of(options, "none").ToHex(), Of(options, "grey").ToHex()));
    }

    [Fact]
    public void A_new_icon_brings_its_colour_and_a_missing_one_changes_nothing()
    {
        var options = new GraphOptions();
        options.GiveColors(["a", "b"], "me", id => id == "a" ? null : Orange);
        Assert.True(options.GiveColors(["a", "b"], "me", id => id == "a" ? Purple : Orange));
        Assert.Equal((Purple, Orange), (Of(options, "a"), Of(options, "b")));
        Assert.False(options.GiveColors(["a", "b"], "me", _ => null));
        Assert.Equal((Purple, Orange), (Of(options, "a"), Of(options, "b")));
    }

    [Fact]
    public void A_picked_colour_wins_and_the_given_ones_are_saved()
    {
        var options = new GraphOptions { Colors = { [GraphKeys.Skill("a")] = "#112233" } };
        options.GiveColors(["a", "b"], "me", _ => Orange);
        Assert.Equal("#112233", Of(options, "a").ToHex());

        var read = JsonSerializer.Deserialize<GraphOptions>(JsonSerializer.Serialize(options))!;
        Assert.Equal((Of(options, "a"), Of(options, "b")), (Of(read, "a"), Of(read, "b")));
        Assert.False(read.GiveColors(["a", "b"], "me", _ => Orange));
        read.Colors.Clear(); // "Reset colours"
        Assert.Equal(Orange, Of(read, "a"));
    }
}
