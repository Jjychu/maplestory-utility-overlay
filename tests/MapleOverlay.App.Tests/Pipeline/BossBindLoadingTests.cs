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

    [Fact]
    public void A_bind_icon_scaled_from_another_size_gives_a_detector_at_this_one()
    {
        var big = new PixelSize(2560, 1440);
        var source = Profile(Icon("boss-bind", 32));
        var target = new CalibrationProfile(new ProfileKey(big, "ideal"), new PixelSize(64, 64), new Dictionary<string, PixelRect>(), []);

        var completed = MapleOverlay.Calibration.Wizard.TemplateScaling.Complete(target, [source]);
        var boss = DetectorFactory.CreateBossBar(big, "ideal", null, new BossFightTracker());
        var bind = DetectorFactory.CreateBossBind(completed.Profile, boss, big, "ideal");

        Assert.NotNull(bind);
        Assert.Equal(64, completed.Profile.FindTemplate("boss-bind")!.Image.Width);
        Assert.Equal("boss-bind", Assert.Single(completed.Scaled).IconId);
    }
}
