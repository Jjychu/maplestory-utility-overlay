using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Alerts;

public class BannerCombineSettingsTests
{
    [Fact]
    public void Defaults_to_stacked_and_round_trips_by_name()
    {
        Assert.Equal(BannerCombine.Stacked, new AlertSettings().BannerCombine);

        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new AlertSettings { BannerCombine = BannerCombine.Overlap, BannerPlacement = BannerPlacement.Custom });
        var loaded = section.Get<AlertSettings>();

        Assert.Equal(BannerCombine.Overlap, loaded.BannerCombine);
        Assert.Equal(BannerPlacement.Custom, loaded.BannerPlacement);
        Assert.Contains("\"bannerCombine\": \"Overlap\"", System.Text.Json.JsonSerializer.Serialize(
            new AlertSettings { BannerCombine = BannerCombine.Overlap }, MapleOverlay.Core.Settings.SettingsJson.Options));
    }

    [Theory]
    [InlineData("onTop", BannerCombine.OnTop)]
    [InlineData("overlap", BannerCombine.Overlap)]
    [InlineData(2, BannerCombine.OnTop)]
    [InlineData("sideways", BannerCombine.Stacked)]
    [InlineData("7", BannerCombine.Stacked)]
    [InlineData(42, BannerCombine.Stacked)]
    [InlineData(true, BannerCombine.Stacked)]
    [InlineData(null, BannerCombine.Stacked)]
    public void Reads_leniently_and_keeps_the_other_settings(object? stored, BannerCombine expected)
    {
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new Dictionary<string, object?> { ["bannerCombine"] = stored, ["volume"] = 0.25 });

        var loaded = section.Get<AlertSettings>();

        Assert.Equal(expected, loaded.BannerCombine);
        Assert.Equal(0.25, loaded.Volume);
    }

    [Fact]
    public void Custom_placement_is_added_last_so_saved_numbers_keep_their_meaning()
    {
        Assert.Equal(8, (int)BannerPlacement.BottomRight);
        Assert.Equal(9, (int)BannerPlacement.Custom);
        Assert.Equal(BannerCombine.Stacked, new AlertSettings { BannerCombine = (BannerCombine)99 }.BannerCombine);
    }
}
