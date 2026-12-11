using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class BannerLayoutTests
{
    private static readonly PixelRect Area = new(100, 50, 1280, 720);

    [Theory]
    [InlineData(BannerPlacement.TopLeft, 124, 74)]
    [InlineData(BannerPlacement.TopCenter, 540, 74)]
    [InlineData(BannerPlacement.TopRight, 956, 74)]
    [InlineData(BannerPlacement.Center, 540, 360)]
    [InlineData(BannerPlacement.BottomLeft, 124, 646)]
    [InlineData(BannerPlacement.BottomRight, 956, 646)]
    public void Places_a_banner_inside_the_area(BannerPlacement placement, int x, int y)
    {
        // 400 x 100 banner at 100 % scale.
        Assert.Equal(new PixelPoint(x, y), BannerLayout.Position(Area, 400, 100, placement));
    }

    [Fact]
    public void Scales_the_margin_and_never_leaves_the_top_left()
    {
        Assert.Equal(new PixelPoint(148, 98), BannerLayout.Position(Area, 400, 100, BannerPlacement.TopLeft, 2));
        Assert.Equal(new PixelPoint(100, 50), BannerLayout.Position(new PixelRect(100, 50, 200, 50), 400, 100, BannerPlacement.BottomRight));
    }
}

public class DefaultSoundTests
{
    [Fact]
    public void Creates_a_valid_wav_scaled_by_volume()
    {
        var loud = DefaultSound.CreateWav(1);
        var quiet = DefaultSound.CreateWav(0.1);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(loud, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(loud, 8, 4));
        Assert.Equal(loud.Length - 8, BitConverter.ToInt32(loud, 4));
        Assert.Equal(loud.Length, quiet.Length);
        Assert.True(Peak(loud) > Peak(quiet) * 5);
        Assert.Equal(0, Peak(DefaultSound.CreateWav(0)));
    }

    private static int Peak(byte[] wav)
    {
        var peak = 0;
        for (var i = 44; i + 1 < wav.Length; i += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(wav, i)));
        }
        return peak;
    }
}

public class SoundServiceTests
{
    private sealed class RecordingBackend : ISoundBackend
    {
        public List<string> Calls { get; } = [];

        public bool FailFile { get; set; }

        public void PlayDefault(double volume) => Calls.Add($"default {volume}");

        public void PlayFile(string path, double volume)
        {
            if (FailFile)
            {
                throw new InvalidOperationException("bad file");
            }
            Calls.Add($"file {path} {volume}");
        }
    }

    private static (SoundService Service, InMemorySettingsSection Settings, RecordingBackend Backend) Make(bool fileExists = true)
    {
        var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
        var backend = new RecordingBackend();
        return (new SoundService(settings, backend, _ => fileExists), settings, backend);
    }

    [Fact]
    public void Plays_the_default_at_the_volume()
    {
        var (service, settings, backend) = Make();
        settings.Set(new AlertSettings { Volume = 0.4 });
        service.Play();
        Assert.Equal(["default 0.4"], backend.Calls);
    }

    [Fact]
    public void Plays_the_custom_file_when_it_exists()
    {
        var (service, settings, backend) = Make();
        settings.Set(new AlertSettings { Volume = 0.5, CustomSoundPath = "my.wav" });
        service.Play();
        Assert.Equal(["file my.wav 0.5"], backend.Calls);
    }

    [Fact]
    public void Falls_back_to_the_default_when_the_file_is_missing_or_fails()
    {
        var (missing, s1, b1) = Make(fileExists: false);
        s1.Set(new AlertSettings { CustomSoundPath = "gone.wav" });
        missing.Play();
        Assert.Single(b1.Calls);
        Assert.StartsWith("default", b1.Calls[0]);

        var (failing, s2, b2) = Make();
        b2.FailFile = true;
        s2.Set(new AlertSettings { CustomSoundPath = "bad.mp3" });
        failing.Play();
        Assert.StartsWith("default", Assert.Single(b2.Calls));
    }

    [Fact]
    public void Silent_volume_plays_nothing()
    {
        var (service, settings, backend) = Make();
        settings.Set(new AlertSettings { Volume = 0 });
        service.Play();
        Assert.Empty(backend.Calls);
    }
}

public class AlertWindowAndSettingsViewTests
{
    [Fact]
    public void Alert_windows_are_click_through_and_never_activated()
    {
        StaThread.Run(() =>
        {
            var window = new AlertWindow();
            window.EnsureHandle();
            var style = window.ExtendedStyle;
            Assert.NotEqual(0, style & NativeMethods.WS_EX_TRANSPARENT);
            Assert.NotEqual(0, style & NativeMethods.WS_EX_NOACTIVATE);
            Assert.NotEqual(0, style & NativeMethods.WS_EX_TOOLWINDOW);
            Assert.NotEqual(0, style & NativeMethods.WS_EX_LAYERED);
            Assert.Equal(0, style & NativeMethods.WS_EX_APPWINDOW);
            Assert.False(window.ShowActivated);
            window.Close();
        });
    }

    [Fact]
    public void Settings_view_saves_changes_and_test_buttons_fire_alerts()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var view = new AlertsSettingsView(settings, fake);
            Assert.Equal(0, settings.SaveCount); // loading doesn't save

            view.Placement.SelectedItem = BannerPlacement.BottomLeft;
            view.Volume.Value = 0.3;
            view.SoundPath.Text = " custom.wav ";
            var saved = settings.Get<AlertSettings>();
            Assert.Equal(BannerPlacement.BottomLeft, saved.BannerPlacement);
            Assert.Equal(0.3, saved.Volume);
            Assert.Equal("custom.wav", saved.CustomSoundPath);

            view.TestBanner.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            view.TestFlash.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            view.TestSound.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((1, 1, 1), (fake.Banners.Count, fake.Flashes, fake.Sounds));
            view.TestAll.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((2, 2, 2), (fake.Banners.Count, fake.Flashes, fake.Sounds));
        });
    }
}
