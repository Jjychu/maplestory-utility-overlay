using System.Text.Json;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Alerts;

/// <summary>Summons and Burst / Mini burst have their own banner settings, starting from what every banner used to share.</summary>
public class BannerSourceSettingsTests
{
    [Fact]
    public void An_old_file_gives_each_source_the_shared_values()
    {
        var old = JsonSerializer.Deserialize<AlertSettings>(
            """{"bannerSeconds":3.2,"bannerCombine":"Overlap","burstBannerCombine":"Stacked","bannerPlacement":"TopLeft"}""",
            SettingsJson.Options)!;

        Assert.Equal(3.2, old.SummonBanner.Seconds);
        Assert.Equal(BannerCombine.Stacked, old.SummonBanner.Combine); // summons were always stacked
        Assert.Equal(3.2, old.BurstBanner.Seconds);
        Assert.Equal(BannerCombine.Stacked, old.BurstBanner.Combine); // from the burst choice, not the skill one
        Assert.Null(old.SummonBanner.Placement);
        Assert.Equal(BannerCombine.Overlap, old.BannerCombine); // the skill banner keeps its own
    }

    [Fact]
    public void Splitting_saves_the_starting_values_once_and_later_skill_changes_do_not_move_them()
    {
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new AlertSettings { BannerSeconds = 2.5 });
        var settings = section.Get<AlertSettings>();

        Assert.True(settings.SplitBannerSources());
        Assert.False(settings.SplitBannerSources());
        settings.BannerSeconds = 4;
        section.Set(settings);
        var back = section.Get<AlertSettings>();

        Assert.Equal(4, back.BannerSeconds);
        Assert.Equal(2.5, back.SummonBanner.Seconds);
        Assert.Equal(2.5, back.BurstBanner.Seconds);
    }

    [Fact]
    public void Source_values_are_clamped_and_unknown_values_load_leniently()
    {
        var loaded = JsonSerializer.Deserialize<AlertSettings>(
            """{"summonBanner":{"seconds":900,"combine":"nonsense","placement":"nonsense"},"burstBanner":{"seconds":0,"placement":"BottomRight"}}""",
            SettingsJson.Options)!;

        Assert.Equal(AlertSettings.MaxBannerSeconds, loaded.SummonBanner.Seconds);
        Assert.Equal(BannerCombine.Stacked, loaded.SummonBanner.Combine);
        Assert.Null(loaded.SummonBanner.Placement);
        Assert.Equal(AlertSettings.MinBannerSeconds, loaded.BurstBanner.Seconds);
        Assert.Equal(BannerPlacement.BottomRight, loaded.BurstBanner.Placement);
    }

    [Fact]
    public void Boss_bind_banner_defaults_to_1_5_s_on_top_and_saves_only_once_changed()
    {
        var fresh = new AlertSettings();
        Assert.Equal(1.5, fresh.BossBindBanner.Seconds);
        Assert.Equal(BannerCombine.OnTop, fresh.BossBindBanner.Combine);
        Assert.Null(fresh.BossBindBanner.Placement);
        Assert.DoesNotContain("bossBindBanner", JsonSerializer.Serialize(fresh, SettingsJson.Options));

        var old = JsonSerializer.Deserialize<AlertSettings>("""{"bannerSeconds":4}""", SettingsJson.Options)!;
        Assert.Equal(1.5, old.BossBindBanner.Seconds); // not the skill banner's time

        var edited = new AlertSettings();
        var source = edited.BossBindBanner;
        source.Seconds = 2.5;
        edited.BossBindBanner = source;
        var back = JsonSerializer.Deserialize<AlertSettings>(JsonSerializer.Serialize(edited, SettingsJson.Options), SettingsJson.Options)!;
        Assert.Equal(2.5, back.BossBindBanner.Seconds);
    }
}
