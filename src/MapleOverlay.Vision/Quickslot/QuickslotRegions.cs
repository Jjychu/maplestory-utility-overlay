using MapleOverlay.Core;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>The screen areas the quickslot detectors read, for <see cref="MapleOverlay.Core.Detection.IDetector.RegionsOfInterest"/>.</summary>
internal static class QuickslotRegions
{
    /// <summary>Every watched cell and every cell of the bar (the cover guard looks at those, a pixel either way).</summary>
    public static IReadOnlyList<ClientRect> Of(QuickslotWatchConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var rects = new List<ClientRect>(config.Cells.Count + config.BarCells.Count);
        foreach (var cell in config.Cells)
        {
            rects.Add(new ClientRect(cell.Box.X, cell.Box.Y, cell.Box.Width, cell.Box.Height));
        }
        foreach (var box in config.BarCells)
        {
            rects.Add(new ClientRect(box.X, box.Y, box.Width, box.Height));
        }
        return rects;
    }
}
