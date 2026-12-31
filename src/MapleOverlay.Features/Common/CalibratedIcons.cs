using MapleOverlay.Core;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Whether icons are calibrated, remembered until the calibration changes: asking the store reads the profile from disk.
/// </summary>
internal sealed class CalibratedIcons
{
    private readonly Dictionary<string, bool> _known = new(StringComparer.Ordinal);
    private ITemplateImages? _images;

    public bool Has(ITemplateImages? images, string id)
    {
        if (images is null)
        {
            return false;
        }
        if (!ReferenceEquals(images, _images))
        {
            _images = images;
            _known.Clear();
            images.Changed += (_, _) => _known.Clear();
        }
        if (!_known.TryGetValue(id, out var has))
        {
            _known[id] = has = images.Get(id) is not null;
        }
        return has;
    }
}
