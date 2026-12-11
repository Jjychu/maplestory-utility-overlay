using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests;

/// <summary>
/// Checks the hand-written dev profiles in dev/calibration-profiles against the golden screenshots, so
/// a wrong coordinate fails CI instead of confusing detector work later.
/// </summary>
public class DevProfileTests
{
    public static TheoryData<string, string, int, int, string> Definitions => new()
    {
        { "720p-default.json", "03_720p_boss-bar_buff-timers.png", 1280, 720, "1280x720_default" },
        { "1440p-ideal.json", "08_1440p_no-boss-bar_cooldowns_buff-timers.png", 2560, 1440, "2560x1440_ideal" },
    };

    [Theory]
    [MemberData(nameof(Definitions))]
    public void Dev_profile_builds_from_its_screenshot(string definition, string screenshot, int width, int height, string key)
    {
        var profile = Build(definition, screenshot);

        Assert.Equal(new PixelSize(width, height), profile.Key.ClientSize);
        Assert.Equal(key, profile.Key.FileName);
        foreach (var region in new[] { KnownRegions.BuffBar, KnownRegions.BuffFavorites, KnownRegions.Quickslots, KnownRegions.BossHpBar })
        {
            Assert.True(profile.TryGetRegion(region, out _), $"Dev profile lacks region '{region}'.");
        }

        var fatal = profile.FindTemplate("fatal");
        Assert.NotNull(fatal);
        Assert.Equal(profile.IconSize, fatal.SourceRect.Size);
        Assert.Contains(fatal.SearchRegionIds, id => profile.Regions[id].Contains(fatal.SourceRect));
    }

    [Theory]
    [MemberData(nameof(Definitions))]
    public void Dev_profile_saves_and_loads_through_the_store(string definition, string screenshot, int width, int height, string key)
    {
        _ = (width, height);
        using var temp = new TempDirectory();
        var store = new CalibrationProfileStore(temp.Path);
        var profile = Build(definition, screenshot);

        store.Save(profile);
        var loaded = store.Load(profile.Key);

        Assert.NotNull(loaded);
        Assert.Equal(key, loaded.Key.FileName);
        Assert.True(profile.FindTemplate("fatal")!.Image.PixelsEqual(loaded.FindTemplate("fatal")!.Image));
    }

    // Sanity check of the dev coordinates: the Fatal template cropped from one screenshot is found in
    // another at the same scale. Measured best mean grey difference: 720p favorites ~6; 1440p main buff
    // bar ~30, because the icon there looks faded next to the favorites copy (see decisions.md, Known
    // issues); with Fatal absent ~77-82. The real detector (T7) must cope with the faded case.
    [Theory]
    [InlineData("720p-default.json", "03_720p_boss-bar_buff-timers.png", "02_720p_quickslot-white-flash-F_no-boss-bar.png", KnownRegions.BuffFavorites)]
    [InlineData("1440p-ideal.json", "08_1440p_no-boss-bar_cooldowns_buff-timers.png", "09_1440p_boss-bar_buff-timers.png", KnownRegions.BuffBar)]
    public void Fatal_template_is_found_in_another_screenshot(string definition, string source, string other, string regionId)
    {
        var profile = Build(definition, source);
        var screenshot = TemplateImage.LoadPng(RepoFiles.Screenshot(other));

        var best = BestMeanAbsoluteDifference(screenshot, profile.Regions[regionId], profile.FindTemplate("fatal")!.Image);

        Assert.True(best < 40, $"Best mean difference {best:F1} in {other}.");
    }

    [Theory]
    [InlineData("720p-default.json", "03_720p_boss-bar_buff-timers.png", "10_720p_quickslots-at-rest_favorites-no-fatal.png")]
    [InlineData("1440p-ideal.json", "08_1440p_no-boss-bar_cooldowns_buff-timers.png", "14_1440p_quickslots-at-rest_favorites-no-fatal.png")]
    public void Fatal_template_is_not_found_where_fatal_is_absent(string definition, string source, string other)
    {
        var profile = Build(definition, source);
        var screenshot = TemplateImage.LoadPng(RepoFiles.Screenshot(other));

        var best = BestMeanAbsoluteDifference(screenshot, profile.Regions[KnownRegions.BuffFavorites], profile.FindTemplate("fatal")!.Image);

        Assert.True(best > 60, $"Best mean difference {best:F1} in {other}.");
    }

    private static CalibrationProfile Build(string definition, string screenshot) =>
        CalibrationProfileFiles.LoadDefinition(
            RepoFiles.DevProfile(definition), TemplateImage.LoadPng(RepoFiles.Screenshot(screenshot)));

    // Brute-force grey-level search; fine for a test, not how the real detector (T7) should work.
    private static double BestMeanAbsoluteDifference(TemplateImage image, PixelRect region, TemplateImage template)
    {
        var grey = Grey(image);
        var t = Grey(template);
        var best = double.MaxValue;
        for (var y = region.Y; y + template.Height <= region.Bottom; y++)
        {
            for (var x = region.X; x + template.Width <= region.Right; x++)
            {
                long sum = 0;
                // Stop early once this position can't beat the best so far.
                var limit = best == double.MaxValue ? long.MaxValue : (long)(best * t.Length);
                for (var ty = 0; ty < template.Height && sum < limit; ty++)
                {
                    var row = (y + ty) * image.Width + x;
                    var trow = ty * template.Width;
                    for (var tx = 0; tx < template.Width; tx++)
                    {
                        sum += Math.Abs(grey[row + tx] - t[trow + tx]);
                    }
                }
                best = Math.Min(best, (double)sum / t.Length);
            }
        }
        return best;
    }

    private static int[] Grey(TemplateImage image)
    {
        var px = image.Pixels.Span;
        var grey = new int[image.Width * image.Height];
        for (var i = 0; i < grey.Length; i++)
        {
            grey[i] = (px[i * 4] + px[i * 4 + 1] + px[i * 4 + 2]) / 3;
        }
        return grey;
    }
}
