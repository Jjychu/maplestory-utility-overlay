using System.Text.Json;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

public class BannerColorTests
{
    [Fact]
    public void Each_banner_keeps_a_colour_of_its_own_and_none_is_saved_until_picked()
    {
        var settings = new AlertSettings();
        Assert.DoesNotContain("color", JsonSerializer.Serialize(new BannerSourceSettings()), StringComparison.OrdinalIgnoreCase);

        settings.BannerColor = "#FF0000";
        settings.FightBanner = new BannerSourceSettings { Color = "#00FF00" };
        var read = JsonSerializer.Deserialize<AlertSettings>(JsonSerializer.Serialize(settings))!;

        Assert.Equal(("#FF0000", "#00FF00", null), (read.BannerColor, read.FightBanner.Color, read.BossBindBanner.Color));
        Assert.Equal("#00FF00", read.FightBanner.Copy().Color);
    }
}
