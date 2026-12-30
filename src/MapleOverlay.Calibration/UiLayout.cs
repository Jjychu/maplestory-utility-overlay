namespace MapleOverlay.Calibration;

/// <summary>Which edge the in-game quickslot bar is aligned to (the game has no middle option).</summary>
public enum QuickslotAlignment
{
    Left,
    Right,
}

/// <summary>How the player set up the in-game quickslot bar: its alignment and how many columns it shows.</summary>
public sealed record QuickslotBarSetup(QuickslotAlignment Alignment, int Columns);

/// <summary>
/// Where the quickslot cells are, in client-area pixels. Columns are counted from the bar's left end, rows from
/// the top. Cells are computed from unrounded positions, so rounding errors don't add up along the bar.
/// </summary>
public sealed record QuickslotGrid(double Scale, double OriginX, double OriginY, int Columns)
{
    /// <summary>The box of one cell, including its dark outline.</summary>
    public PixelRect Cell(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, UiLayout.QuickslotRows);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns);
        var size = Round(UiLayout.CellSize * Scale);
        return new PixelRect(
            Round(OriginX + column * UiLayout.CellPitch * Scale),
            Round(OriginY + row * UiLayout.CellPitch * Scale),
            size,
            size);
    }

    /// <summary>
    /// The grid inside a tight box around all cells (both rows), e.g. one the player drew. Null when the box can't be
    /// a quickslot bar (too small, or wider than 16 columns).
    /// </summary>
    public static QuickslotGrid? FromBounds(PixelRect bounds)
    {
        var scale = bounds.Height / (double)(UiLayout.CellPitch + UiLayout.CellSize);
        if (scale < 0.75)
        {
            return null;
        }
        var columns = Round((bounds.Width / scale - UiLayout.CellSize) / UiLayout.CellPitch) + 1;
        return columns is < 1 or > UiLayout.MaxQuickslotColumns
            ? null
            // The width spans more pixels than the height, so it gives the more exact scale.
            : new QuickslotGrid(
                bounds.Width / (double)((columns - 1) * UiLayout.CellPitch + UiLayout.CellSize), bounds.X, bounds.Y, columns);
    }

    /// <summary>The box around all cells.</summary>
    public PixelRect Bounds
    {
        get
        {
            var first = Cell(0, 0);
            var last = Cell(UiLayout.QuickslotRows - 1, Columns - 1);
            return new PixelRect(first.X, first.Y, last.Right - first.X, last.Bottom - first.Y);
        }
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}

/// <summary>
/// The game's HUD layout rules, measured on the golden screenshots. The HUD is laid out in 1x pixels and then
/// enlarged by the UI scale, so every distance here is a 1x value times <see cref="Scale"/>.
/// </summary>
public static class UiLayout
{
    public const string DefaultUi = "default";
    public const string DefaultFilteredUi = "default-filtered";
    public const string IdealUi = "ideal";

    public const int QuickslotRows = 2;
    public const int MaxQuickslotColumns = 16;

    /// <summary>1x size of a quickslot cell.</summary>
    public const int CellSize = 32;

    /// <summary>1x distance from one cell to the next, in both directions.</summary>
    public const int CellPitch = 35;

    // 1x distances.
    private const double TopRowAboveBottom = 80;        // top edge of the upper row, from the client's bottom
    private const double RightGap = 3;                  // right-aligned: last cell to the client's right edge
    private const double LeftStartFromCentre = 112;     // left-aligned: first cell, from the horizontal centre
    // The same on a 1280x720 canvas, where the HUD sits further left. Drawn 1:1 it lands a 1x pixel short of where
    // the enlarged one does (709 px at 1280x720, 1420 at 2560x1440 Ideal).
    private const double LeftStartFromCentre720 = 69;
    private const double LeftStartFromCentre720Enlarged = 70;
    // And on the 1228x768 canvas of 1920x1200 at the Default size. On this one, 1280 and 1366 wide the bar starts 571 before
    // the canvas's right edge.
    private const double LeftStartFromCentre1228 = 43;

    /// <summary>The UI scale for a client size and UI size label, or null for an unknown label.</summary>
    public static double? Scale(PixelSize client, string uiScale) => uiScale switch
    {
        DefaultUi or DefaultFilteredUi => Math.Max(1, client.Height / 768.0),
        IdealUi => Math.Max(1, client.Height / 720),
        _ => null,
    };

    /// <summary>
    /// Whether Default and Ideal draw differently at this client size. Where they don't (up to 768 lines, and at
    /// 1536) there is no ratio to choose or to name.
    /// </summary>
    public static bool UiScalesDiffer(PixelSize client) => Scale(client, DefaultUi) != Scale(client, IdealUi);

    /// <summary>
    /// The quickslot grid for a resolution, UI size and bar setup. Null when the rules don't cover it: an unknown
    /// UI size, a column count outside 1-16, or cells that would fall outside the client area.
    /// </summary>
    public static QuickslotGrid? Quickslots(PixelSize client, string uiScale, QuickslotBarSetup bar)
    {
        ArgumentNullException.ThrowIfNull(bar);
        if (bar.Columns is < 1 or > MaxQuickslotColumns || Scale(client, uiScale) is not { } s)
        {
            return null;
        }

        var x = bar.Alignment == QuickslotAlignment.Right
            ? client.Width - (RightGap + CellSize + (bar.Columns - 1) * CellPitch) * s
            : client.Width / 2.0 + LeftStart(client, s) * s;
        var grid = new QuickslotGrid(s, x, client.Height - TopRowAboveBottom * s, bar.Columns);
        return grid.Bounds.FitsInside(client) ? grid : null;
    }

    /// <summary>
    /// The part of the client area in which any quickslot bar the rules allow can lie: the longest bar that fits, at each UI
    /// size and each alignment. What <see cref="QuickslotDetection"/> looks at, with a few pixels around it. Null if none fits.
    /// </summary>
    public static PixelRect? QuickslotSearchArea(PixelSize client)
    {
        const int margin = 3;
        PixelRect? area = null;
        foreach (var uiScale in new[] { DefaultUi, IdealUi })
        {
            foreach (var alignment in new[] { QuickslotAlignment.Right, QuickslotAlignment.Left })
            {
                for (var columns = MaxQuickslotColumns; columns >= 1; columns--)
                {
                    if (Quickslots(client, uiScale, new QuickslotBarSetup(alignment, columns)) is { } grid)
                    {
                        var b = grid.Bounds;
                        var left = Math.Min(area?.X ?? b.X, b.X);
                        var top = Math.Min(area?.Y ?? b.Y, b.Y);
                        var right = Math.Max(area?.Right ?? b.Right, b.Right);
                        var bottom = Math.Max(area?.Bottom ?? b.Bottom, b.Bottom);
                        area = new PixelRect(left, top, right - left, bottom - top);
                        break;
                    }
                }
            }
        }
        if (area is not { } found)
        {
            return null;
        }
        var x0 = Math.Max(0, found.X - margin);
        var y0 = Math.Max(0, found.Y - margin);
        var x1 = Math.Min(client.Width, found.Right + margin);
        var y1 = Math.Min(client.Height, found.Bottom + margin);
        return new PixelRect(x0, y0, x1 - x0, y1 - y0);
    }

    private static double LeftStart(PixelSize client, double scale) =>
        Is1228Canvas(client, scale) ? LeftStartFromCentre1228
        : !Is720Canvas(client, scale) ? LeftStartFromCentre
        : scale > 1 ? LeftStartFromCentre720Enlarged
        : LeftStartFromCentre720;

    private static bool Is1228Canvas(PixelSize client, double scale) =>
        Math.Abs(client.Width / scale - 1228.8) < 1 && Math.Abs(client.Height / scale - 768) < 1;

    // 1280x720 at any UI size, and whole-number enlargements of it (2560x1440 Ideal).
    private static bool Is720Canvas(PixelSize client, double scale) =>
        Math.Abs(client.Width / scale - 1280) < 1 && Math.Abs(client.Height / scale - 720) < 1;
}
