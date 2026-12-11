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
        alerts.Flash.Flash();
        alerts.Sound.Play();
        Assert.Equal(["hi"], fake.Banners);
        Assert.Equal(1, fake.Flashes);
        Assert.Equal(1, fake.Sounds);
    }
}
