using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.DamageGraph;

public class SkillLooksTests
{
    private static readonly SavedFight Fight = new()
    {
        Kind = FightKind.Boss, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = 10, Names = new Dictionary<string, string> { ["skill-notifier-1"] = "Orbit" },
    };

    [Theory]
    [InlineData("skill-notifier-mini-burst", "Mini burst", "Mini Burst")]
    [InlineData("damage-graph-mini-burst", "Mini burst", "Mini Burst")]
    [InlineData("skill-notifier-1", "My old name", "My old name")]
    public void Fixed_names_saved_in_older_fights_read_as_they_do_today(string id, string saved, string shown) =>
        Assert.Equal(shown, new SkillLooks(null).Name(id, Fight with { Names = new Dictionary<string, string> { [id] = saved } }));

    [Fact]
    public void The_fights_own_name_comes_first_then_the_name_now_then_the_id()
    {
        var looks = new SkillLooks(null, id => id is "skill-notifier-1" or "skill-notifier-2" ? new WatchedItem(id, "Name now") : null);

        Assert.Equal("Orbit", looks.Name("skill-notifier-1", Fight));
        Assert.Equal("Name now", looks.Name("skill-notifier-2", Fight));
        Assert.Equal("Skill 3", looks.Name("skill-notifier-3", Fight));
        Assert.Equal("Bind", looks.Name(null, Fight));
    }

    [Fact]
    public void A_picture_kept_by_a_feature_comes_before_a_calibrated_icon()
    {
        var images = new FakeTemplateImages();
        images.Set("a", new TemplateImageData(3, 3, new byte[36]));
        images.Set("b", new TemplateImageData(3, 3, new byte[36]));
        var looks = new SkillLooks(images, id => id == "a" ? new WatchedItem(id, "A", Picture: new TemplateImageData(5, 5, new byte[100])) : null);

        Assert.Equal(5, looks.Picture("a")!.Width);
        Assert.Equal(3, looks.Picture("b")!.Width);
        Assert.Null(looks.Picture("c"));
    }
}
