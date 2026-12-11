using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Alerts;

public class AlertSettingsTests
{
    [Fact]
    public void Defaults_are_in_range()
    {
        var s = new AlertSettings();
        Assert.Equal(BannerPlacement.TopCenter, s.BannerPlacement);
        Assert.InRange(s.Volume, 0, 1);
        Assert.Null(s.CustomSoundPath);
        Assert.Equal(3000, s.FlashMilliseconds);
    }

    [Theory]
    [InlineData(450, 450)] // an older saved default keeps its value
    [InlineData(2000, 2000)]
    [InlineData(10000, 10000)]
    [InlineData(50000, 10000)]
    [InlineData(20, 100)]
    public void Glow_length_is_kept_within_100_ms_and_10_s(int saved, int expected)
    {
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new { flashMilliseconds = saved });
        Assert.Equal(expected, section.Get<AlertSettings>().FlashMilliseconds);
    }

    [Fact]
    public void Values_are_clamped()
    {
        var s = new AlertSettings { BannerSeconds = 500, FlashMilliseconds = -3, FlashIntensity = 9, Volume = -1 };
        Assert.Equal(15, s.BannerSeconds);
        Assert.Equal(100, s.FlashMilliseconds);
        Assert.Equal(1, s.FlashIntensity);
        Assert.Equal(0, s.Volume);
        s.Volume = double.NaN;
        Assert.Equal(0.7, s.Volume);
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
        alerts.Flash.Flash(new ClientRect(1, 2, 3, 4), AlertColor.DefaultGlow);
        alerts.Sound.Play();
        Assert.Equal(["hi"], fake.Banners);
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
