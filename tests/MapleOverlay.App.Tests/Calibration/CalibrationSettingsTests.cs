using MapleOverlay.App.Calibration;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Tests.Calibration;

public class CalibrationSettingsTests
{
    [Fact]
    public void The_ui_size_is_remembered_for_each_resolution()
    {
        var settings = new CalibrationSettings();
        var small = new PixelSize(1920, 1080);
        var large = new PixelSize(2560, 1440);

        settings.Remember(large, "default");
        settings.Remember(small, "ideal");

        Assert.Equal(("default", "ideal"), (settings.UiScaleFor(large), settings.UiScaleFor(small)));
        Assert.Null(settings.KnownUiScaleFor(new PixelSize(1024, 768)));
        Assert.Equal("ideal", settings.UiScaleFor(new PixelSize(1024, 768))); // nothing known: the last choice
    }
}
