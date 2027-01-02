using System.IO;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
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

        Assert.Equal(5, looks.Picture("a", Fight)!.Width);
        Assert.Equal(3, looks.Picture("b", Fight)!.Width);
        Assert.Null(looks.Picture("c", Fight));
    }

    [Fact]
    public void The_fights_own_picture_comes_first()
    {
        var images = new FakeTemplateImages();
        images.Set("a", new TemplateImageData(3, 3, new byte[36]));
        var looks = new SkillLooks(images);
        static RecordedPicture Red(int size) => new() { Width = size, Height = size, Bgra = [.. Enumerable.Repeat<byte[]>([0, 0, 255, 255], size * size).SelectMany(p => p)] };
        var own = Fight with { Pictures = new Dictionary<string, RecordedPicture> { ["a"] = Red(16), [KnownIcons.BossBind] = Red(7), ["broken"] = new() { Width = 9, Height = 9 } } };

        Assert.Equal(16, looks.Picture("a", own)!.Width);
        Assert.Same(looks.Picture("a", own), looks.Picture("a", own));
        Assert.Equal(7, looks.Picture(null, own)!.Width);
        Assert.Null(looks.Picture("broken", own));
        Assert.Equal(3, looks.Picture("a", Fight)!.Width); // another fight's stays as set up now
        Assert.NotNull(looks.Color("a", own, ownOnly: true));
        Assert.Null(looks.Color("a", Fight, ownOnly: true));
    }

    [Fact]
    public void A_fights_own_pictures_are_saved_and_kept_when_fights_are_combined()
    {
        var folder = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FightFileStore(folder);
            store.Save(Fight with { Pictures = new Dictionary<string, RecordedPicture> { ["a"] = new() { Width = 1, Height = 1, Bgra = [1, 2, 3, 4] } } });
            var read = store.LoadLast()!;

            Assert.Equal([1, 2, 3, 4], read.Pictures!["a"].Bgra);
            Assert.Same(read.Pictures["a"], FightCombiner.Combine([Fight, read with { StartedUtc = Fight.StartedUtc.AddMinutes(1) }]).Pictures!["a"]);
            Assert.Null(FightCombiner.Combine([Fight, Fight]).Pictures);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
