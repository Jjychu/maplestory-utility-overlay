using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MapleOverlay.App.Overlay;

/// <summary>Making several items the same size in edit-layout mode.</summary>
internal partial class OverlayWindow
{
    private static bool CanResize(WidgetHost host) => host.HasWidget && host.Resizable && host.BaseWidth > 0 && host.BaseHeight > 0;

    /// <summary>
    /// The scale that makes <paramref name="host"/> the size of <paramref name="like"/>, within the allowed range. Two
    /// banners: the same percentage, as their widths follow their text. Otherwise the same height on screen.
    /// </summary>
    private static double ScaleLike(WidgetHost like, WidgetHost host) => WidgetLayout.ClampScale(WantedScale(like, host));

    private static double WantedScale(WidgetHost like, WidgetHost host) =>
        like.Combinable && host.Combinable ? like.Scale : like.BaseHeight * like.DrawnScale / host.BaseHeight / host.SizeFactor;

    /// <summary>
    /// The scale that gives the dragged item the size of one it is near, and the items that have that size; null and none
    /// when it is near none. Same size means what it does for <see cref="ScaleLike"/>.
    /// </summary>
    private (double? Scale, IReadOnlyList<WidgetHost> Same) SnapSize(WidgetHost host, double width)
    {
        var others = _hosts.Values.Where(h => !ReferenceEquals(h, host) && !h.IsSelected && CanResize(h) && h.ActualWidth > 0 && h.ActualHeight > 0).ToList();
        var (scale, matches) = LayoutSnap.SnapScale(
            width / host.BaseWidth / host.SizeFactor, [.. others.Select(o => WantedScale(o, host))],
            Math.Max(host.BaseWidth, host.BaseHeight) * host.SizeFactor, RoomScale(host));
        return matches.Count > 0 ? (scale, [.. matches.Select(i => others[i])]) : (null, []);
    }

    /// <summary>
    /// Marks the items the dragged one is the same size as, and itself, with a bar as high as each in the style of the
    /// alignment lines. Banners match by percentage and can differ in height, so their bars say the percentage.
    /// </summary>
    private void DrawSameSize(WidgetHost host, IReadOnlyList<WidgetHost> same)
    {
        GuideLines.Children.Clear();
        if (same.Count == 0)
        {
            return;
        }
        var byPercentage = host.Combinable && same.Any(h => h.Combinable);
        foreach (var h in same.Prepend(host))
        {
            DrawSizeBar(h, byPercentage && h.Combinable ? $"{h.Scale * 100:0}%" : null);
        }
    }

    private void DrawSizeBar(WidgetHost host, string? text)
    {
        const double gap = 9, tick = 4;
        // From the scale: the dragged item isn't laid out at its new size yet.
        double left = Canvas.GetLeft(host), top = Canvas.GetTop(host), bottom = top + host.BaseHeight * host.DrawnScale;
        // On the left, away from the corner being dragged, unless the item is at the edge of the screen.
        var onLeft = left >= gap + tick + 1;
        var x = onLeft ? left - gap : left + host.BaseWidth * host.DrawnScale + gap;
        foreach (var (brush, thickness) in new[] { (GuideShade, 4d), (GuideLine, 2d) })
        {
            var past = (thickness - 2) / 2; // the shade shows round the ends too
            AddLine(GuideLines, x, top, x, bottom, brush, thickness);
            AddLine(GuideLines, x - tick - past, top, x + tick + past, top, brush, thickness);
            AddLine(GuideLines, x - tick - past, bottom, x + tick + past, bottom, brush, thickness);
        }
        if (text is null)
        {
            return;
        }
        var label = new TextBlock { Text = text, Foreground = GuideLine, Background = GuideShade, FontSize = 11, Padding = new Thickness(3, 0, 3, 1) };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var beside = onLeft ? x - tick - 3 - label.DesiredSize.Width : x + tick + 3;
        Canvas.SetLeft(label, Math.Clamp(beside, 0, Math.Max(0, Root.ActualWidth - label.DesiredSize.Width)));
        Canvas.SetTop(label, (top + bottom - label.DesiredSize.Height) / 2);
        GuideLines.Children.Add(label);
    }

    /// <summary>Makes the rest of the selection the size of this one.</summary>
    internal void MatchSizes(WidgetHost like)
    {
        var others = SelectedHosts.Where(h => !ReferenceEquals(h, like) && CanResize(h)).ToList();
        if (!CanResize(like) || others.Count == 0)
        {
            return;
        }
        others.ForEach(h => h.Scale = ScaleLike(like, h));
        SaveSizes(others);
        ShowNote(NoteFor(like, others));
    }

    /// <summary>Saves the items' sizes as they are now, each kept on screen.</summary>
    private void SaveSizes(IReadOnlyList<WidgetHost> hosts)
    {
        // Read first: saving a banner's size hosts all banners anew, from what is saved.
        var sizes = hosts.Select(h => (h.ModuleId, h.Scale)).ToList();
        foreach (var host in hosts)
        {
            host.UpdateLayout();
            Place(host);
            CommitPosition(host);
        }
        foreach (var (id, scale) in sizes)
        {
            WidgetResized?.Invoke(this, new WidgetResizedEventArgs(id, scale));
        }
    }

    /// <summary>What to tell the player when the size limits kept some items from matching; null when all do.</summary>
    private static string? NoteFor(WidgetHost like, IReadOnlyList<WidgetHost> others)
    {
        string Names(IEnumerable<WidgetHost> hosts) => string.Join(", ", hosts.Select(h => h.DisplayName));
        var small = others.Where(h => WantedScale(like, h) > WidgetLayout.MaxScale + 0.005).ToList();
        var big = others.Where(h => WantedScale(like, h) < WidgetLayout.MinScale - 0.005).ToList();
        var parts = new List<string>();
        if (small.Count > 0)
        {
            parts.Add($"{Names(small)} stopped at {WidgetLayout.MaxScale:0%}, the largest size.");
        }
        if (big.Count > 0)
        {
            parts.Add($"{Names(big)} stopped at {WidgetLayout.MinScale:0%}, the smallest size.");
        }
        return parts.Count > 0 ? string.Join(" ", parts) : null;
    }

    /// <summary>A line in the bar about what was just done, until the next thing is.</summary>
    private void ShowNote(string? note)
    {
        EditNote.Text = note ?? "";
        EditNote.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
