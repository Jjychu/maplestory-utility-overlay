using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Wizard;

/// <summary>An icon template that was not calibrated at this size but scaled from the calibration at another one.</summary>
/// <param name="IconId">The template id.</param>
/// <param name="From">The calibration it was taken from.</param>
/// <param name="Ratio">Target UI scale divided by the source's.</param>
public sealed record ScaledIcon(string IconId, ProfileKey From, double Ratio);

/// <summary>A profile plus the icon templates scaled from other calibrations to fill what it lacks.</summary>
/// <param name="Profile">The saved profile with the scaled templates added after its own. Never saved: the wizard works on the saved profile.</param>
/// <param name="Scaled">Which of its templates were scaled; empty when nothing was added.</param>
public sealed record CompletedProfile(CalibrationProfile Profile, IReadOnlyList<ScaledIcon> Scaled);

/// <summary>
/// Fills the icons a profile lacks from the calibrations the player made at other sizes. The game draws every icon
/// from one set of art scaled by the UI scale (<see cref="UiLayout.Scale"/>: Ideal at 2560x1440 is exactly the 1280x720
/// art doubled), at <c>round(32 x scale)</c> pixels square, so an icon boxed at one size predicts how it looks at
/// another. Measured on screenshots at 1024x768 to 2560x1440 (both UI sizes), a scaled buff-bar icon matches the real
/// one at 0.8-1.0 (the matcher accepts 0.75). Only icons searched in the buff bar or the buff favorites are scaled, and the boss bind icon
/// (<see cref="KnownIcons.BossBind"/>; the debuff icons under the boss HP bar are the same 32 px art times the UI scale: 32 px
/// at 720p and at 1080p Ideal, 64 px at 1440p Ideal in the maintainer's frames, 60 px at 1440p Default); the
/// regions themselves are never guessed, so a size still needs its own calibration for those.
/// </summary>
public static class TemplateScaling
{
    /// <summary>Below this score a scaled icon counts as barely recognised (the matcher's appear score is 0.75).</summary>
    public const float WeakScore = 0.85f;

    private static readonly string[] BuffRegions = [KnownRegions.BuffBar, KnownRegions.BuffFavorites];

    /// <summary>
    /// <paramref name="target"/> with every buff icon (and the boss bind icon) it lacks that <paramref name="sources"/> have, scaled to
    /// <paramref name="target"/>'s UI scale. Where several sources have an icon, the closest scale wins: the same
    /// scale (copied), then exactly double or half (a pixel doubling), then the nearest by ratio. A size whose UI scale
    /// isn't known gets nothing.
    /// </summary>
    public static CompletedProfile Complete(CalibrationProfile target, IEnumerable<CalibrationProfile> sources)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(sources);
        if (UiLayout.Scale(target.Key.ClientSize, target.Key.UiScale) is not { } targetScale)
        {
            return new CompletedProfile(target, []);
        }

        var added = new List<IconTemplate>();
        var scaled = new List<ScaledIcon>();
        foreach (var (profile, template, ratio) in Candidates(target.Key, targetScale, sources))
        {
            if (target.FindTemplate(template.Id) is not null || added.Any(a => a.Id == template.Id)
                || Scale(template, profile.Key.ClientSize, target, ratio) is not { } made)
            {
                continue;
            }
            added.Add(made);
            scaled.Add(new ScaledIcon(template.Id, profile.Key, ratio));
        }
        return added.Count == 0
            ? new CompletedProfile(target, [])
            : new CompletedProfile(new CalibrationProfile(target.Key, target.IconSize, target.Regions, target.Templates.Concat(added)), scaled);
    }

    /// <summary>
    /// The buff icons that could be scaled to <paramref name="target"/> from <paramref name="sources"/>, one per icon id
    /// from its best source, whether or not the size has a profile yet. The calibration wizard uses it to treat those
    /// icons as provided: once the regions are saved, <see cref="Complete"/> fills them in.
    /// </summary>
    public static IReadOnlyList<ScaledIcon> Available(ProfileKey target, IEnumerable<CalibrationProfile> sources)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(sources);
        if (UiLayout.Scale(target.ClientSize, target.UiScale) is not { } targetScale)
        {
            return [];
        }
        var found = new Dictionary<string, ScaledIcon>(StringComparer.Ordinal);
        foreach (var (profile, template, ratio) in Candidates(target, targetScale, sources))
        {
            found.TryAdd(template.Id, new ScaledIcon(template.Id, profile.Key, ratio));
        }
        return [.. found.Values];
    }

    // Every buff icon of every other calibration, best source first (see Rank).
    private static IEnumerable<(CalibrationProfile Profile, IconTemplate Template, double Ratio)> Candidates(
        ProfileKey target, double targetScale, IEnumerable<CalibrationProfile> sources) =>
        sources
            .Where(s => s.Key.FileName != target.FileName && UiLayout.Scale(s.Key.ClientSize, s.Key.UiScale) is not null)
            .Select(s => (Profile: s, Ratio: targetScale / UiLayout.Scale(s.Key.ClientSize, s.Key.UiScale)!.Value))
            .OrderBy(c => Rank(c.Ratio))
            .ThenBy(c => c.Profile.Key.FileName, StringComparer.Ordinal)
            .SelectMany(c => c.Profile.Templates.Where(IsBuffIcon).Select(t => (c.Profile, t, c.Ratio)));

    /// <summary>
    /// <paramref name="image"/> scaled by <paramref name="ratio"/>, each side rounded to whole pixels. A whole-number
    /// ratio of 2 or more repeats pixels, which is how the game draws Ideal at twice the 720p size (every other
    /// ratio is area-averaged down or interpolated up, as <see cref="TemplateImage.Resize"/> does). A ratio of 1 returns it unchanged.
    /// </summary>
    public static TemplateImage Scale(TemplateImage image, double ratio)
    {
        ArgumentNullException.ThrowIfNull(image);
        var width = Math.Max(1, (int)Math.Round(image.Width * ratio, MidpointRounding.AwayFromZero));
        var height = Math.Max(1, (int)Math.Round(image.Height * ratio, MidpointRounding.AwayFromZero));
        if (width == image.Width && height == image.Height)
        {
            return image;
        }
        var whole = (int)Math.Round(ratio);
        return whole >= 2 && Math.Abs(ratio - whole) < 1e-6 ? Repeat(image, whole) : image.Resize(width, height);
    }

    /// <summary>
    /// One icon scaled to <paramref name="target"/> from <paramref name="sources"/> (the best source, see <see cref="Complete"/>),
    /// whether or not that size has a profile yet; null when no source has it. It keeps the regions the icon is searched in,
    /// which a profile at this size may not have, so use it to show or read the picture, not to build detectors.
    /// </summary>
    public static IconTemplate? ScaleTo(ProfileKey target, string iconId, IEnumerable<CalibrationProfile> sources)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(iconId);
        ArgumentNullException.ThrowIfNull(sources);
        if (UiLayout.Scale(target.ClientSize, target.UiScale) is not { } targetScale)
        {
            return null;
        }
        foreach (var (profile, template, ratio) in Candidates(target, targetScale, sources).Where(c => c.Template.Id == iconId))
        {
            if (Scale(template, profile.Key.ClientSize, target.ClientSize, template.SearchRegionIds, ratio) is { } made)
            {
                return made;
            }
        }
        return null;
    }

    private static IconTemplate? Scale(IconTemplate template, PixelSize sourceClient, CalibrationProfile target, double ratio) =>
        Scale(template, sourceClient, target.Key.ClientSize, template.SearchRegionIds.Where(r => target.Regions.ContainsKey(r)).ToArray(), ratio);

    private static IconTemplate? Scale(
        IconTemplate template, PixelSize sourceClient, PixelSize clientSize, IReadOnlyList<string> regions, double ratio)
    {
        if (regions.Count == 0 && !IsBossBind(template))
        {
            return null;
        }
        var image = Scale(template.Image, ratio);
        if (image.Width > clientSize.Width || image.Height > clientSize.Height)
        {
            return null;
        }
        // Where it was boxed matters only to the old per-skill glow (never a buff icon); keep a sensible spot inside the client.
        var widthRatio = clientSize.Width / (double)sourceClient.Width;
        var heightRatio = clientSize.Height / (double)sourceClient.Height;
        var rect = new PixelRect(
            Math.Clamp((int)Math.Round(template.SourceRect.X * widthRatio), 0, clientSize.Width - image.Width),
            Math.Clamp((int)Math.Round(template.SourceRect.Y * heightRatio), 0, clientSize.Height - image.Height),
            image.Width, image.Height);
        return new IconTemplate(template.Id, template.Name, regions, rect, image);
    }

    // Its box under the boss bar is worked out by its detector, so it has no region of its own to keep.
    private static bool IsBossBind(IconTemplate template) => template.Id == KnownIcons.BossBind;

    private static bool IsBuffIcon(IconTemplate template) =>
        IsBossBind(template) || template.SearchRegionIds.Any(BuffRegions.Contains) && !template.SearchRegionIds.Contains(KnownRegions.Quickslots);

    /// <summary>Lower is a better source: the same scale, then a pixel doubling either way, then the closest ratio.</summary>
    private static double Rank(double ratio)
    {
        if (Math.Abs(ratio - 1) < 1e-6)
        {
            return 0;
        }
        if (Math.Abs(ratio - 2) < 1e-6 || Math.Abs(ratio - 0.5) < 1e-6)
        {
            return 1;
        }
        return 2 + Math.Abs(Math.Log(ratio));
    }

    private static TemplateImage Repeat(TemplateImage image, int factor)
    {
        const int bytesPerPixel = 4;
        var source = image.Pixels.Span;
        var width = image.Width * factor;
        var result = new byte[width * image.Height * factor * bytesPerPixel];
        for (var y = 0; y < image.Height * factor; y++)
        {
            for (var x = 0; x < width; x++)
            {
                source.Slice(((y / factor) * image.Width + x / factor) * bytesPerPixel, bytesPerPixel)
                    .CopyTo(result.AsSpan((y * width + x) * bytesPerPixel, bytesPerPixel));
            }
        }
        return new TemplateImage(width, image.Height * factor, result);
    }
}
