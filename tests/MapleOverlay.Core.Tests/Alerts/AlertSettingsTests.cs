using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Alerts;

public class AlertSettingsTests
{
    [Fact]
    public void Defaults_are_in_range()
    {
        var s = new AlertSettings();
        Assert.Equal(BannerPlacement.AboveCenter, s.BannerPlacement);
        Assert.InRange(s.Volume, 0, 1);
        Assert.Null(s.CustomSoundPath);
        Assert.Equal(2000, s.FlashMilliseconds);
    }

    [Fact]
    public void Glow_style_defaults_to_soft_glow_and_round_trips()
    {
        Assert.Equal(GlowStyle.SoftGlow, new AlertSettings().GlowStyle);
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new AlertSettings { GlowStyle = GlowStyle.Radiate, Volume = 0.2 });
        Assert.Equal(GlowStyle.Radiate, section.Get<AlertSettings>().GlowStyle);
        section.Set(new AlertSettings { GlowStyle = GlowStyle.OrbitTwin });
        Assert.Equal(GlowStyle.OrbitTwin, section.Get<AlertSettings>().GlowStyle);
        section.Set(new Dictionary<string, object?> { ["glowStyle"] = "orbit" }); // files saved before OrbitTwin existed
        Assert.Equal(GlowStyle.Orbit, section.Get<AlertSettings>().GlowStyle);
        Assert.Contains("\"glowStyle\": \"orbit\"", System.Text.Json.JsonSerializer.Serialize(
            new AlertSettings { GlowStyle = GlowStyle.Orbit }, MapleOverlay.Core.Settings.SettingsJson.Options));
    }

    [Theory]
    [InlineData("sparkle")]
    [InlineData("")]
    [InlineData(42)]
    [InlineData(true)]
    [InlineData(null)]
    public void Unknown_or_missing_glow_styles_load_as_soft_glow_and_keep_the_other_settings(object? stored)
    {
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new Dictionary<string, object?> { ["glowStyle"] = stored, ["volume"] = 0.25 });

        var loaded = section.Get<AlertSettings>();

        Assert.Equal(GlowStyle.SoftGlow, loaded.GlowStyle);
        Assert.Equal(0.25, loaded.Volume);
        Assert.Equal(GlowStyle.SoftGlow, section.Get<AlertSettings>().GlowStyle);
    }

    [Theory]
    [InlineData("radiate", GlowStyle.Radiate)]
    [InlineData(" ORBIT ", GlowStyle.Orbit)]
    [InlineData("orbitTwin", GlowStyle.OrbitTwin)]
    [InlineData("radiatePulse", GlowStyle.RadiatePulse)]
    [InlineData("SoftGlow", GlowStyle.SoftGlow)]
    [InlineData("nope", null)]
    [InlineData("7", null)]
    public void Glow_style_names_parse_leniently(string text, GlowStyle? expected)
    {
        Assert.Equal(expected, GlowStyles.TryParse(text));
    }

    [Fact]
    public void Every_glow_style_has_a_label()
    {
        Assert.Equal(Enum.GetValues<GlowStyle>().OrderBy(s => s), GlowStyles.All.Select(s => s.Style).OrderBy(s => s));
        Assert.All(GlowStyles.All, s => Assert.False(string.IsNullOrWhiteSpace(s.Label)));
        Assert.Equal(GlowStyles.All.Count, GlowStyles.All.Select(s => s.Label).Distinct().Count());
    }

    [Fact]
    public void Radiate_pulses_only_is_added_last_and_listed_next_to_radiate()
    {
        // Added at the end, so the numbers of the older styles in saved files keep their meaning.
        Assert.Equal(4, (int)GlowStyle.RadiatePulse);
        Assert.Equal(1, (int)GlowStyle.Radiate);
        var order = GlowStyles.All.Select(s => s.Style).ToList();
        Assert.Equal(order.IndexOf(GlowStyle.Radiate) + 1, order.IndexOf(GlowStyle.RadiatePulse));
        Assert.Contains("pulses only", GlowStyles.Label(GlowStyle.RadiatePulse));
        Assert.Contains("border", GlowStyles.Label(GlowStyle.Radiate));
    }

    [Fact]
    public void Radiate_square_pulses_is_added_last_listed_after_pulses_only_and_round_trips()
    {
        Assert.Equal(5, (int)GlowStyle.RadiateSquarePulse);
        Assert.Equal(4, (int)GlowStyle.RadiatePulse);
        var order = GlowStyles.All.Select(s => s.Style).ToList();
        Assert.Equal(order.IndexOf(GlowStyle.RadiatePulse) + 1, order.IndexOf(GlowStyle.RadiateSquarePulse));
        Assert.Equal("Radiate (square pulses, from the centre)", GlowStyles.Label(GlowStyle.RadiateSquarePulse));
        Assert.Equal("Radiate (pulses only, from the centre)", GlowStyles.Label(GlowStyle.RadiatePulse));

        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new AlertSettings { GlowStyle = GlowStyle.RadiateSquarePulse });
        Assert.Equal(GlowStyle.RadiateSquarePulse, section.Get<AlertSettings>().GlowStyle);
        Assert.Contains("\"glowStyle\": \"radiateSquarePulse\"", System.Text.Json.JsonSerializer.Serialize(
            new AlertSettings { GlowStyle = GlowStyle.RadiateSquarePulse }, MapleOverlay.Core.Settings.SettingsJson.Options));
        section.Set(new Dictionary<string, object?> { ["glowStyle"] = 5 });
        Assert.Equal(GlowStyle.RadiateSquarePulse, section.Get<AlertSettings>().GlowStyle);
    }

    [Fact]
    public void Radiate_pulses_only_round_trips_and_older_values_keep_their_meaning()
    {
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new AlertSettings { GlowStyle = GlowStyle.RadiatePulse });
        Assert.Equal(GlowStyle.RadiatePulse, section.Get<AlertSettings>().GlowStyle);
        Assert.Contains("\"glowStyle\": \"radiatePulse\"", System.Text.Json.JsonSerializer.Serialize(
            new AlertSettings { GlowStyle = GlowStyle.RadiatePulse }, MapleOverlay.Core.Settings.SettingsJson.Options));

        section.Set(new Dictionary<string, object?> { ["glowStyle"] = 1 }); // a number saved as Radiate
        Assert.Equal(GlowStyle.Radiate, section.Get<AlertSettings>().GlowStyle);
        section.Set(new Dictionary<string, object?> { ["glowStyle"] = 4 });
        Assert.Equal(GlowStyle.RadiatePulse, section.Get<AlertSettings>().GlowStyle);
        section.Set(new Dictionary<string, object?> { ["glowStyle"] = "radiatePulses" }); // unknown: back to the default
        Assert.Equal(GlowStyle.SoftGlow, section.Get<AlertSettings>().GlowStyle);
    }

    [Theory]
    [InlineData(450, 450)] // an older saved default keeps its value
    [InlineData(2000, 2000)]
    [InlineData(10000, 10000)]
    [InlineData(50000, 30000)]
    [InlineData(20, 100)]
    public void Glow_length_is_kept_within_100_ms_and_30_s(int saved, int expected)
    {
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new { flashMilliseconds = saved });
        Assert.Equal(expected, section.Get<AlertSettings>().FlashMilliseconds);
    }

    [Fact]
    public void Values_are_clamped()
    {
        var s = new AlertSettings { BannerSeconds = 500, FlashMilliseconds = -3, FlashIntensity = 9, Volume = -1 };
        Assert.Equal(5, s.BannerSeconds);
        s.BannerSeconds = 0;
        Assert.Equal(0.1, s.BannerSeconds);
        s.BannerSeconds = 0.30000000000000004;
        Assert.Equal(0.3, s.BannerSeconds);
        Assert.Equal(100, s.FlashMilliseconds);
        Assert.Equal(1, s.FlashIntensity);
        Assert.Equal(0, s.Volume);
        s.Volume = double.NaN;
        Assert.Equal(SoundDefaults.Volume, s.Volume);
    }

    [Fact]
    public void Round_trips_through_a_section_and_ignores_bad_numbers()
    {
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new AlertSettings { BannerPlacement = BannerPlacement.BottomRight, Volume = 0.25, CustomSoundPath = "a.wav" });
        var back = section.Get<AlertSettings>();
        Assert.Equal(BannerPlacement.BottomRight, back.BannerPlacement);
        Assert.Equal(0.25, back.Volume);
        Assert.Equal("a.wav", back.CustomSoundPath);
    }

    [Fact]
    public void Fake_alert_services_record_calls()
    {
        var fake = new FakeAlertServices();
        IAlertServices alerts = fake;
        alerts.Banner.Show("hi");
        alerts.Flash.Flash(new ClientRect(1, 2, 3, 4), AlertColor.DefaultGlow, GlowStyle.Orbit);
        Assert.Equal(GlowStyle.Orbit, Assert.Single(fake.GlowStyles));
        alerts.Sound.Play();
        Assert.Equal(["hi"], fake.Banners);
        Assert.Null(Assert.Single(fake.BannerIcons)); // a text-only banner is untagged
        Assert.Null(Assert.Single(fake.BannerKeys));
        var icon = new TemplateImageData(1, 1, new byte[4]);
        alerts.Banner.Show("Available", icon, "skill-notifier-1");
        Assert.Same(icon, fake.BannerIcons[1]);
        Assert.Equal("skill-notifier-1", fake.BannerKeys[1]);
        Assert.Equal(1, fake.Flashes);
        Assert.Equal((new ClientRect(1, 2, 3, 4), AlertColor.DefaultGlow), Assert.Single(fake.Glows));
        Assert.Equal(1, fake.Sounds);
    }

    [Theory]
    [InlineData("#FFD54A", 0xFF, 0xD5, 0x4A)]
    [InlineData("  00ff80 ", 0x00, 0xFF, 0x80)]
    [InlineData("#abcdef", 0xAB, 0xCD, 0xEF)]
    public void Alert_colors_parse_hex(string text, byte r, byte g, byte b)
    {
        Assert.True(AlertColor.TryParse(text, out var color));
        Assert.Equal(new AlertColor(r, g, b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#FFF")]
    [InlineData("#GGGGGG")]
    [InlineData("#FFD54A00")]
    public void Bad_alert_colors_fall_back(string? text)
    {
        Assert.False(AlertColor.TryParse(text, out _));
        Assert.Equal(AlertColor.DefaultGlow, AlertColor.ParseOr(text, AlertColor.DefaultGlow));
    }

    [Fact]
    public void Alert_colors_round_trip_as_hex()
    {
        Assert.Equal("#FFD54A", AlertColor.DefaultGlow.ToHex());
        Assert.Equal(AlertColor.DefaultGlow, AlertColor.ParseOr(AlertColor.DefaultGlow.ToHex(), default));
    }

    [Fact]
    public void Client_rects_report_empty_and_edges()
    {
        Assert.True(new ClientRect(5, 5, 0, 3).IsEmpty);
        var rect = new ClientRect(10, 20, 30, 40);
        Assert.False(rect.IsEmpty);
        Assert.Equal((40, 60), (rect.Right, rect.Bottom));
    }
}
