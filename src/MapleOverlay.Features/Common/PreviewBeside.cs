using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Some rows (the first child) with a preview (the second) centred in the space left of them to the right, both ways.
/// The preview goes under the rows only where that space is narrower than it is.
/// </summary>
public sealed class PreviewBeside : Panel
{
    private const double Gap = 12;
    private bool _beside;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count < 2)
        {
            return default;
        }
        var (rows, preview) = (InternalChildren[0], InternalChildren[1]);
        preview.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        rows.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        var (r, p) = (rows.DesiredSize, preview.DesiredSize);
        _beside = r.Width + Gap + p.Width <= availableSize.Width;
        return _beside
            ? new Size(r.Width + Gap + p.Width, Math.Max(r.Height, p.Height))
            : new Size(Math.Max(r.Width, p.Width), r.Height + p.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (InternalChildren.Count < 2)
        {
            return finalSize;
        }
        var (rows, preview) = (InternalChildren[0], InternalChildren[1]);
        var (r, p) = (rows.DesiredSize, preview.DesiredSize);
        if (_beside)
        {
            rows.Arrange(new Rect(0, 0, r.Width, finalSize.Height));
            var left = r.Width + Math.Max(0, (finalSize.Width - r.Width - p.Width) / 2);
            preview.Arrange(new Rect(left, Math.Max(0, (finalSize.Height - p.Height) / 2), p.Width, p.Height));
        }
        else
        {
            rows.Arrange(new Rect(0, 0, finalSize.Width, r.Height));
            preview.Arrange(new Rect(Math.Max(0, (finalSize.Width - p.Width) / 2), r.Height, p.Width, p.Height));
        }
        return finalSize;
    }
}
