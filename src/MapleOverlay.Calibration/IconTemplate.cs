namespace MapleOverlay.Calibration;

/// <summary>
/// A reference image of one buff or skill icon, captured from the player's own screen during calibration.
/// </summary>
public sealed class IconTemplate
{
    /// <param name="id">Matches <c>IconRequirement.IconId</c>, e.g. <c>fatal</c>; also the buff/skill id in events.</param>
    /// <param name="name">Shown to the player.</param>
    /// <param name="searchRegionIds">Profile regions the icon is searched in, e.g. buff bar and buff favorites.</param>
    /// <param name="sourceRect">Where the icon was captured, relative to the client area. This may be outside the
    /// <paramref name="searchRegionIds"/> (an icon boxed from, say, the Skills tab); those say where to look, this says where it came from.</param>
    /// <param name="image">The template pixels. Usually the crop of <paramref name="sourceRect"/>, but it may be that crop
    /// resampled to the calibrated icon size, so its size need not match <paramref name="sourceRect"/>.</param>
    public IconTemplate(string id, string name, IEnumerable<string> searchRegionIds, PixelRect sourceRect, TemplateImage image)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Template id must not be empty.", nameof(id));
        }
        ArgumentNullException.ThrowIfNull(searchRegionIds);
        ArgumentNullException.ThrowIfNull(image);
        if (!sourceRect.IsPositive)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceRect), sourceRect, $"Template '{id}' source rectangle must have a positive size.");
        }

        Id = id;
        Name = string.IsNullOrWhiteSpace(name) ? id : name;
        SearchRegionIds = [.. searchRegionIds.Distinct(StringComparer.Ordinal)];
        if (SearchRegionIds.Count == 0)
        {
            throw new ArgumentException($"Template '{id}' must name at least one search region.", nameof(searchRegionIds));
        }
        SourceRect = sourceRect;
        Image = image;
    }

    public string Id { get; }

    public string Name { get; }

    public IReadOnlyList<string> SearchRegionIds { get; }

    public PixelRect SourceRect { get; }

    public TemplateImage Image { get; }
}
