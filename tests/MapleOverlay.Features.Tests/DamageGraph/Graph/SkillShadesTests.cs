using System.Text.Json;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.Tests.DamageGraph.Graph;

public class SkillShadesTests
{
    private static readonly AlertColor Green = new(60, 200, 90), Teal = new(20, 170, 190), White = new(255, 255, 255);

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
        options.GiveColors(["a", "b"], "me", id => id == "a" ? Green : Teal);

        Assert.Equal((Green, Teal), (Of(options, "a"), Of(options, "b")));
    }

    [Fact]
    public void Icons_of_nearly_the_same_colour_get_shades_that_are_told_apart_in_every_fight()
    {
        AlertColor? Icon(string id) => id switch { "a" => Green, "b" => new(64, 200, 86), "c" => new(56, 200, 94), "d" => new(66, 196, 90), _ => Teal };
        var options = new GraphOptions();
        options.GiveColors(["a", "b", "c", "d"], "me", Icon);
        var given = new[] { "a", "b", "c", "d" }.Select(id => Of(options, id)).ToList();

        Assert.Equal(Green, given[0]);
        Assert.True(Nearest(given) >= SkillShades.Apart);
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
        options.GiveColors(["origin"], "me", _ => Green);
        options.GiveColors(["origin", "b"], "other", id => id == "b" ? Green : Teal);
        options.GiveColors(["c"], "me", _ => Green);

        Assert.Equal((Green, Teal, Green), (Of(options, "origin"), Of(options, "origin", "other"), Of(options, "b", "other")));
        Assert.NotEqual(Green, Of(options, "c"));
    }

    [Fact]
    public void Without_an_icon_or_with_a_grey_one_a_skill_gets_a_fixed_colour_that_is_not_taken()
    {
        AlertColor.TryParse(SkillShades.Fixed[0], out var pink);
        var options = new GraphOptions();
        options.GiveColors(["none", "grey", "a"], "me", id => id switch { "a" => pink, "grey" => White, _ => null });

        Assert.Equal(pink, Of(options, "a"));
        Assert.Equal((SkillShades.Fixed[1], SkillShades.Fixed[4]), (Of(options, "none").ToHex(), Of(options, "grey").ToHex()));
    }

    [Fact]
    public void Skills_keep_away_from_the_colours_of_the_bursts_also_those_that_had_one_like_them()
    {
        // As real icons are: four shades of orange and a purple.
        AlertColor? Icon(string id) => id switch { "a" => new(255, 140, 50), "b" => new(255, 121, 77), "c" => new(255, 166, 77), "d" => new(255, 112, 66), _ => new(184, 77, 255) };
        string[] ids = ["a", "b", "c", "d", "e"];
        var options = new GraphOptions { SkillShades = { ["me"] = new() { ["b"] = new("#FF794D", "#FF794D"), ["blue"] = new(null, "#4DB6E8") } } };
        Assert.True(options.GiveColors(ids, "me", Icon));

        var given = ids.Append("blue").Select(id => Of(options, id)).ToList();
        Assert.Equal("#4DB6E8", given[^1].ToHex()); // it wasn't like one
        Assert.True(Nearest(given) >= SkillShades.Apart);
        foreach (var dark in new[] { true, false })
        {
            var bursts = new[] { GraphKeys.Burst, GraphKeys.Origin, GraphKeys.MiniBurst }.Select(k => AlertColor.ParseOr(new GraphColors(options, dark).Hex(k), White));
            Assert.All(bursts, b => Assert.All(given.SkipLast(1), g => Assert.True(SkillShades.Distance(b, g) >= SkillShades.ApartFromBursts)));
        }
        Assert.False(options.GiveColors(ids, "me", Icon)); // and stay

        // A colour picked for a burst is kept away from as well.
        options.Colors[GraphKeys.Burst] = Of(options, "e").ToHex();
        Assert.True(options.GiveColors(ids, "me", Icon));
        Assert.True(SkillShades.Distance(Of(options, "e"), AlertColor.ParseOr(options.Colors[GraphKeys.Burst], White)) >= SkillShades.ApartFromBursts);
        Assert.Equal(given.Take(4), ids.Take(4).Select(id => Of(options, id)));
    }

    [Fact]
    public void With_more_skills_than_there_is_room_for_each_still_has_a_colour_of_its_own_and_keeps_it()
    {
        var options = new GraphOptions();
        string[] ids = [.. Enumerable.Range(0, SkillShades.Fixed.Count).Select(i => $"{i}")];
        options.GiveColors(ids, "me", _ => null);
        Assert.Equal(ids.Length, ids.Select(id => Of(options, id)).Distinct().Count());
        Assert.False(options.GiveColors(ids, "me", _ => null));
    }

    [Fact]
    public void A_new_icon_brings_its_colour_and_a_missing_one_changes_nothing()
    {
        var options = new GraphOptions();
        options.GiveColors(["a", "b"], "me", id => id == "a" ? null : Green);
        Assert.True(options.GiveColors(["a", "b"], "me", id => id == "a" ? Teal : Green));
        Assert.Equal((Teal, Green), (Of(options, "a"), Of(options, "b")));
        Assert.False(options.GiveColors(["a", "b"], "me", _ => null));
        Assert.Equal((Teal, Green), (Of(options, "a"), Of(options, "b")));
    }

    [Fact]
    public void A_picked_colour_wins_and_the_given_ones_are_saved()
    {
        var options = new GraphOptions { Colors = { [GraphKeys.Skill("a")] = "#112233" } };
        options.GiveColors(["a", "b"], "me", _ => Green);
        Assert.Equal("#112233", Of(options, "a").ToHex());

        var read = JsonSerializer.Deserialize<GraphOptions>(JsonSerializer.Serialize(options))!;
        Assert.Equal((Of(options, "a"), Of(options, "b")), (Of(read, "a"), Of(read, "b")));
        Assert.False(read.GiveColors(["a", "b"], "me", _ => Green));
        read.Colors.Clear(); // "Reset colours"
        Assert.Equal(Green, Of(read, "a"));
    }
}
