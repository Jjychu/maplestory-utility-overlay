using MapleOverlay.Core;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>The screen areas the quickslot detectors read, for <see cref="MapleOverlay.Core.Detection.IDetector.RegionsOfInterest"/>.</summary>
internal static class QuickslotRegions
{
    /// <summary>
    /// Every watched cell and every cell of the bar (the cover guard looks at those, a pixel either way). A watched cell
    /// grows sideways by <paramref name="sideReach"/> of it, for a detector that reads past the cell's edges; only the
    /// cells <paramref name="reaches"/> picks, if given.
    /// </summary>
    public static IReadOnlyList<ClientRect> Of(
        QuickslotWatchConfig config, Func<QuickslotBox, int>? sideReach = null, Func<WatchedQuickslotCell, bool>? reaches = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        var rects = new List<ClientRect>(config.Cells.Count + config.BarCells.Count);
        foreach (var cell in config.Cells)
        {
            var side = reaches is null || reaches(cell) ? sideReach?.Invoke(cell.Box) ?? 0 : 0;
            rects.Add(new ClientRect(cell.Box.X - side, cell.Box.Y, cell.Box.Width + 2 * side, cell.Box.Height));
        }
        foreach (var box in config.BarCells)
        {
            rects.Add(new ClientRect(box.X, box.Y, box.Width, box.Height));
        }
        return rects;
    }
}
