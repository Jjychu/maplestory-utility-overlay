using MapleOverlay.Calibration;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>Paths to files checked into the repo (golden screenshots, dev profile definitions).</summary>
internal static class RepoFiles
{
    private static readonly Lazy<string> Root = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return dir.FullName;
            }
        }
        throw new InvalidOperationException("Can't find the repo root (MapleOverlay.sln) above the test output folder.");
    });

    public static string Screenshot(string fileName) => Path.Combine(Root.Value, "tests", "fixtures", "screenshots", fileName);

    public static string Fixture(string folder, string fileName) => Path.Combine(Root.Value, "tests", "fixtures", folder, fileName);

    public static string DevProfile(string fileName) => Path.Combine(Root.Value, "dev", "calibration-profiles", fileName);
}

/// <summary>Golden screenshots and dev profiles, loaded once per test run.</summary>
internal static class Golden
{
    public const string Profile720 = "720p-default.json";
    public const string Profile1440 = "1440p-ideal.json";

    private static readonly Dictionary<string, TemplateImage> Screenshots = [];
    private static readonly Dictionary<string, CalibrationProfile> Profiles = [];

    public static TemplateImage Screenshot(string fileName)
    {
        lock (Screenshots)
        {
            if (!Screenshots.TryGetValue(fileName, out var image))
            {
                image = TemplateImage.LoadPng(RepoFiles.Screenshot(fileName));
                Screenshots[fileName] = image;
            }
            return image;
        }
    }

    /// <summary>The dev profile, built the same way as the dev profile tool does (screenshot named in the definition).</summary>
    public static CalibrationProfile Profile(string definition)
    {
        lock (Profiles)
        {
            if (!Profiles.TryGetValue(definition, out var profile))
            {
                var source = definition == Profile720
                    ? "03_720p_boss-bar_buff-timers.png"
                    : "08_1440p_no-boss-bar_cooldowns_buff-timers.png";
                profile = CalibrationProfileFiles.LoadDefinition(RepoFiles.DevProfile(definition), Screenshot(source));
                Profiles[definition] = profile;
            }
            return profile;
        }
    }

    /// <summary>
    /// What the App (T9) is expected to do: turn a calibration profile into a buff bar detector.
    /// </summary>
    public static BuffBarDetector Detector(CalibrationProfile profile, bool withFavorites = true, BuffBarDetectorOptions? options = null)
    {
        profile.TryGetRegion(KnownRegions.BuffBar, out var bar);
        BuffSearchRegion? favorites = withFavorites && profile.TryGetRegion(KnownRegions.BuffFavorites, out var fav)
            ? ToRegion(fav)
            : null;
        var templates = profile.Templates.Select(t =>
            BuffIconTemplate.FromBgra(t.Id, t.SearchRegionIds, t.Image.Width, t.Image.Height, t.Image.Pixels.Span));
        return new BuffBarDetector(
            profile.Key.ClientSize.Width, profile.Key.ClientSize.Height, ToRegion(bar), favorites, templates, options);
    }

    public static CapturedFrame Frame(TemplateImage image, double seconds = 0) =>
        new(image.Width, image.Height, image.Width * 4, image.Pixels, TimeSpan.FromSeconds(seconds));

    /// <summary>A copy of <paramref name="image"/> with a solid rectangle painted over it (e.g. a tooltip covering an icon).</summary>
    public static TemplateImage Cover(TemplateImage image, PixelRect rect, byte gray = 40)
    {
        var pixels = image.Pixels.ToArray();
        for (var y = rect.Y; y < rect.Bottom; y++)
        {
            for (var x = rect.X; x < rect.Right; x++)
            {
                var i = (y * image.Width + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = gray;
            }
        }
        return new TemplateImage(image.Width, image.Height, pixels);
    }

    private static BuffSearchRegion ToRegion(PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}

/// <summary>Collects published events in order.</summary>
internal sealed class RecordingPublisher : IEventPublisher
{
    public List<IOverlayEvent> Events { get; } = [];

    public void Publish(IOverlayEvent evt) => Events.Add(evt);
}
