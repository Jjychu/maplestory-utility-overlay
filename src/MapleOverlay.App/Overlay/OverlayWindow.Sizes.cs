using System.Windows;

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
