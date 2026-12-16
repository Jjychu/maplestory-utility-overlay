namespace MapleOverlay.Calibration;

/// <summary>
/// Guesses the quickslot bar's alignment, column count and UI size from a screenshot, by looking for the cells'
/// dark outlines where the layout rules put them. The player confirms or corrects the guess.
/// </summary>
public static class QuickslotDetection
{
    // Outline contrast (grey levels) above which a cell is there; real cells score well above, background below.
    private const double CellThreshold = 45;

    // Empty slots have faint outlines, so a few weak columns don't end the bar.
    private const int MaxGap = 2;

    public static (string UiScale, QuickslotBarSetup Bar)? Detect(TemplateImage screenshot, string preferredUiScale)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        return Detect(screenshot, new PixelRect(0, 0, screenshot.Width, screenshot.Height), screenshot.Size, preferredUiScale);
    }

    /// <summary>
    /// The same guess from a part of the screenshot: <paramref name="area"/> is where <paramref name="crop"/> sits in the
    /// client area of <paramref name="client"/>. The crop must hold every pixel the cells of any bar the layout rules allow
    /// can need (<see cref="UiLayout.QuickslotSearchArea"/>); what lies outside it reads as it does beyond the screen's edge.
    /// </summary>
    public static (string UiScale, QuickslotBarSetup Bar)? Detect(
        TemplateImage crop, PixelRect area, PixelSize client, string preferredUiScale)
    {
        ArgumentNullException.ThrowIfNull(crop);
        var screenshot = new View(crop, area.X, area.Y);
        var size = client;
        (double Quality, string UiScale, QuickslotBarSetup Bar)? best = null;
        var tried = new HashSet<double>();
        foreach (var uiScale in new[] { preferredUiScale, UiLayout.DefaultUi, UiLayout.IdealUi })
        {
            // Labels that give the same scale give the same pixels; keep the preferred one.
            if (UiLayout.Scale(size, uiScale) is not { } scale || !tried.Add(scale))
            {
                continue;
            }
            foreach (var alignment in new[] { QuickslotAlignment.Right, QuickslotAlignment.Left })
            {
                var (columns, quality) = Measure(screenshot, size, uiScale, alignment);
                if (columns > 0 && (best is null || quality > best.Value.Quality))
                {
                    best = (quality, uiScale, new QuickslotBarSetup(alignment, columns));
                }
            }
        }
        return best is { } found ? (found.UiScale, found.Bar) : null;
    }

    // Walks the columns away from the edge the bar is anchored to.
    private static (int Columns, double Quality) Measure(View image, PixelSize size, string uiScale, QuickslotAlignment alignment)
    {
        var columns = 0;
        var quality = 0.0;
        var gap = 0;
        for (var i = 0; i < UiLayout.MaxQuickslotColumns && gap <= MaxGap; i++)
        {
            // The i-th column from the anchored edge is the last or first column of a bar i + 1 wide.
            var grid = UiLayout.Quickslots(size, uiScale, new(alignment, i + 1));
            if (grid is null)
            {
                break;
            }
            var column = alignment == QuickslotAlignment.Right ? 0 : i;
            var score = Math.Max(Score(image, grid.Cell(0, column), grid.Scale), Score(image, grid.Cell(1, column), grid.Scale));
            if (score >= CellThreshold)
            {
                columns = i + 1;
                quality += score - CellThreshold;
                gap = 0;
            }
            else
            {
                gap++;
            }
        }
        return (columns, quality);
    }

    /// <summary>How much darker the outermost ring of a cell is than the pixels just inside it.</summary>
    private static double Score(View image, PixelRect cell, double scale)
    {
        var total = 0.0;
        var count = 0;
        var outer = 0.5 * scale - 0.5;
        var inner = 2.5 * scale - 0.5;
        for (var t = 4.0; t < 29; t += 1.5)
        {
            var d = t * scale;
            Add(Grey(image, cell.X + inner, cell.Y + d) - Grey(image, cell.X + outer, cell.Y + d));
            Add(Grey(image, cell.Right - 1 - inner, cell.Y + d) - Grey(image, cell.Right - 1 - outer, cell.Y + d));
            Add(Grey(image, cell.X + d, cell.Y + inner) - Grey(image, cell.X + d, cell.Y + outer));
            Add(Grey(image, cell.X + d, cell.Bottom - 1 - inner) - Grey(image, cell.X + d, cell.Bottom - 1 - outer));
        }
        return total / count;

        void Add(double contrast)
        {
            total += Math.Clamp(contrast, -60, 120);
            count++;
        }
    }

    // Grey level at a fractional position (bilinear); 128 outside the image.
    private static double Grey(View view, double x, double y)
    {
        var image = view.Image;
        x -= view.X;
        y -= view.Y;
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        if (ix < 0 || iy < 0 || ix + 1 >= image.Width || iy + 1 >= image.Height)
        {
            return 128;
        }
        var pixels = image.Pixels.Span;
        double fx = x - ix, fy = y - iy;
        return (At(pixels, image.Width, ix, iy) * (1 - fx) + At(pixels, image.Width, ix + 1, iy) * fx) * (1 - fy)
            + (At(pixels, image.Width, ix, iy + 1) * (1 - fx) + At(pixels, image.Width, ix + 1, iy + 1) * fx) * fy;
    }

    /// <summary>An image and where its top-left pixel is in the client area (0, 0 for a whole screenshot).</summary>
    private readonly record struct View(TemplateImage Image, int X, int Y);

    private static double At(ReadOnlySpan<byte> bgra, int width, int x, int y)
    {
        var i = (y * width + x) * TemplateImage.BytesPerPixel;
        return 0.114 * bgra[i] + 0.587 * bgra[i + 1] + 0.299 * bgra[i + 2];
    }
}
