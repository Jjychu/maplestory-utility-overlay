using MapleOverlay.Core.Calibration;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BossBar;

/// <summary>
/// A debuff icon boxed under the boss bar at 720p, scaled by <see cref="TemplateScaling"/>, is found under the bar in the
/// maintainer's frames at other sizes. The row of debuff icons is the game's 32 px art times the UI scale (32 px at 1080p
/// Ideal, whose scale is 1; 64 px at 1440p Ideal), so the scaling used for buff icons fits. The 720p frames show the
/// bind (a different icon from the 1440p and 1080p frames' debuffs), so the icon used here is the row's fifth one, the
/// green one, which the 1080p and 1440p frames also show; its number differs between the frames, which costs some score.
/// </summary>
public class ScaledBossBindTests
{
    private const int Size = 32;

    private static IconTemplate GreenIconAt720() => Icon("37_720p_boss-bind_12.png", 279 + 4 * Size, 20);

    private static IconTemplate Icon(string file, int x, int y)
    {
        var frame = GoldenFrames.Load(file);
        var pixels = new byte[Size * Size * 4];
        for (var row = 0; row < Size; row++)
        {
            frame.Pixels.Span.Slice((y + row) * frame.Stride + x * 4, Size * 4).CopyTo(pixels.AsSpan(row * Size * 4));
        }
        return new IconTemplate(KnownIcons.BossBind, "Bind icon", [], new PixelRect(x, y, Size, Size), new TemplateImage(Size, Size, pixels));
    }

    private static float BestScore(string file, int width, int height, string uiScale, double scale)
    {
        var source = new CalibrationProfile(
            new ProfileKey(new PixelSize(1280, 720), "default"), new PixelSize(Size, Size), new Dictionary<string, PixelRect>(), [GreenIconAt720()]);
        var target = new CalibrationProfile(
            new ProfileKey(new PixelSize(width, height), uiScale), new PixelSize(Size, Size), new Dictionary<string, PixelRect>(), []);
        var scaled = TemplateScaling.Complete(target, [source]).Profile.FindTemplate(KnownIcons.BossBind)!;

        var boss = new BossHpBarDetector(width, height, scale);
        var bind = new BossBindDetector(boss, width, height, scale, scaled.Image.Width, scaled.Image.Height, scaled.Image.Pixels.Span);
        var events = new RecordingPublisher();
        var best = 0f;
        for (var i = 0; i < 4; i++)
        {
            var frame = GoldenFrames.Load(file, TimeSpan.FromSeconds(i / 15.0));
            boss.Process(frame, events);
            bind.Process(frame, events);
            best = Math.Max(best, bind.LastMatches.Max(m => m.Score));
        }
        Assert.NotNull(boss.LastSighting);
        return best;
    }

    [Theory]
    [InlineData("09_1440p_boss-bar_buff-timers.png", 2560, 1440, "ideal", 2.0)]
    [InlineData("30_1080p-ideal_boss-bar-red-99pct.png", 1920, 1080, "ideal", 1.0)]
    public void The_scaled_debuff_icon_is_found_under_the_boss_bar(string file, int width, int height, string uiScale, double scale)
    {
        var score = BestScore(file, width, height, uiScale, scale);

        Assert.True(score >= 0.9f, $"Score {score:F3} (measured 0.98 or more; the detector accepts 0.75).");
    }
}
