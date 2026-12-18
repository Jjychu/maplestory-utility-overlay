using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Vision.BossBar;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>The bind detector is built from the profile's <c>boss-bind</c> icon, and only from it.</summary>
public class BossBindLoadingTests
{
    private static readonly PixelSize Client = new(1280, 720);

    private static CalibrationProfile Profile(params IconTemplate[] templates) =>
        new(new ProfileKey(Client, "default"), new PixelSize(32, 32), new Dictionary<string, PixelRect>(), templates);

    private static IconTemplate Icon(string id, int size) => new(
        id, id, [], new PixelRect(0, 0, size, size),
        new TemplateImage(size, size, Enumerable.Range(0, size * size * 4).Select(i => (byte)(i * 7 % 251)).ToArray()));

    private static BossHpBarDetector Boss() => DetectorFactory.CreateBossBar(Client, "default", null, new BossFightTracker());

    [Fact]
    public void A_profile_with_the_bind_icon_gives_a_detector_searching_under_the_bar()
    {
        var bind = DetectorFactory.CreateBossBind(Profile(Icon("boss-bind", 32)), Boss(), Client, "default");

        Assert.NotNull(bind);
        Assert.Equal(BossBindDetector.DetectorId, bind.Id);
        Assert.NotEmpty(bind.RegionsOfInterest!);
        Assert.True(bind.Box.Width >= 32 && bind.Box.Height >= 32);
    }

    [Fact]
    public void Without_the_icon_or_with_one_too_big_for_the_box_there_is_none()
    {
        Assert.Null(DetectorFactory.CreateBossBind(Profile(Icon("fatal", 32)), Boss(), Client, "default"));
        Assert.Null(DetectorFactory.CreateBossBind(Profile(), Boss(), Client, "default"));
        Assert.Null(DetectorFactory.CreateBossBind(Profile(Icon("boss-bind", 600)), Boss(), Client, "default"));
    }
}
