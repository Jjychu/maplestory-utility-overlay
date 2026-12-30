using StbImageSharp;

namespace MapleOverlay.Calibration.Tests;

/// <summary>
/// Checks the computed quickslot grid against the pixels of the golden screenshots: for each half of the bar, the
/// position where the cells' dark outlines fit best must be within 1 px of the computed one.
/// </summary>
public class UiLayoutFixtureTests
{
    private const int Search = 3;

    // Below this the outlines aren't really there; a correct fit scores above 70, a misplaced grid under 40.
    private const double MinScore = 55;

    [Theory]
    [InlineData("01_720p_quickslot-white-flash-R_no-boss-bar.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("08_1440p_no-boss-bar_cooldowns_buff-timers.png", "ideal", QuickslotAlignment.Left, 15)]
    [InlineData("10_720p_quickslots-at-rest_favorites-no-fatal.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("14_1440p_quickslots-at-rest_favorites-no-fatal.png", "ideal", QuickslotAlignment.Left, 15)]
    [InlineData("16_720p_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("17_720p_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    [InlineData("18_1024x768-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("19_1024x768-default_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    [InlineData("20_1080p-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("21_1080p-default-filtered_layout_quickslots-right_15col.png", "default-filtered", QuickslotAlignment.Right, 15)]
    [InlineData("22_1080p-default_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    [InlineData("23_1080p-ideal_layout_quickslots-right_15col.png", "ideal", QuickslotAlignment.Right, 15)]
    [InlineData("24_1080p-ideal_layout_quickslots-left_8col.png", "ideal", QuickslotAlignment.Left, 8)]
    [InlineData("25_1920x1200-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("26_1440p-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("27_1440p-default-filtered_layout_quickslots-right_15col.png", "default-filtered", QuickslotAlignment.Right, 15)]
    [InlineData("28_1440p-default_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    [InlineData("47_1920x1200-default_boss-bar_battle-analysis.png", "default", QuickslotAlignment.Left, 15)]
    public void ComputedCellsLineUpWithTheScreenshot(string file, string uiScale, QuickslotAlignment alignment, int columns)
    {
        var image = Load(file);
        var grid = UiLayout.Quickslots(new PixelSize(image.Width, image.Height), uiScale, new(alignment, columns));
        Assert.NotNull(grid);

        // Exact, except where the scale puts icons across half pixels (1080p Default, 1920x1200).
        var slack = file.Contains("1080p-default") || file.Contains("1920x1200") ? 1 : 0;

        // Both halves on their own, so a wrong pitch or scale can't hide behind a good start.
        foreach (var (from, to) in new[] { (0, columns / 2), (columns / 2, columns) })
        {
            var (dx, dy, score) = BestOffset(image, grid, from, to);
            Assert.True(score >= MinScore, $"columns {from}-{to - 1}: no cells found (score {score:F1})");
            Assert.True(Math.Abs(dx) <= slack && Math.Abs(dy) <= slack, $"columns {from}-{to - 1} are off by ({dx}, {dy}) px");
        }
    }

    private static (int Dx, int Dy, double Score) BestOffset(Image image, QuickslotGrid grid, int from, int to)
    {
        var best = (Dx: 0, Dy: 0, Score: double.MinValue);
        for (var dx = -Search; dx <= Search; dx++)
        {
            for (var dy = -Search; dy <= Search; dy++)
            {
                var score = OutlineScore(image, grid, from, to, dx, dy);
                if (score > best.Score)
                {
                    best = (dx, dy, score);
                }
            }
        }
        return best;
    }

    /// <summary>How much darker the outermost ring of each cell is than the pixels just inside it.</summary>
    private static double OutlineScore(Image image, QuickslotGrid grid, int from, int to, int dx, int dy)
    {
        var total = 0.0;
        var count = 0;
        for (var row = 0; row < UiLayout.QuickslotRows; row++)
        {
            for (var column = from; column < to; column++)
            {
                var cell = grid.Cell(row, column).Offset(dx, dy);
                var outer = 0.5 * grid.Scale - 0.5;
                var inner = 2.5 * grid.Scale - 0.5;
                for (var t = 4.0; t < 29; t += 1.5)
                {
                    var d = t * grid.Scale;
                    Add(image.Grey(cell.X + inner, cell.Y + d) - image.Grey(cell.X + outer, cell.Y + d));
                    Add(image.Grey(cell.Right - 1 - inner, cell.Y + d) - image.Grey(cell.Right - 1 - outer, cell.Y + d));
                    Add(image.Grey(cell.X + d, cell.Y + inner) - image.Grey(cell.X + d, cell.Y + outer));
                    Add(image.Grey(cell.X + d, cell.Bottom - 1 - inner) - image.Grey(cell.X + d, cell.Bottom - 1 - outer));
                }
            }
        }
        return total / count;

        void Add(double contrast)
        {
            total += Math.Clamp(contrast, -60, 120);
            count++;
        }
    }

    private sealed record Image(int Width, int Height, byte[] Rgb)
    {
        /// <summary>Grey level at a fractional position (bilinear).</summary>
        public double Grey(double x, double y)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            if (ix < 0 || iy < 0 || ix + 1 >= Width || iy + 1 >= Height)
            {
                return 128;
            }
            double fx = x - ix, fy = y - iy;
            return (At(ix, iy) * (1 - fx) + At(ix + 1, iy) * fx) * (1 - fy)
                + (At(ix, iy + 1) * (1 - fx) + At(ix + 1, iy + 1) * fx) * fy;
        }

        private double At(int x, int y)
        {
            var i = (y * Width + x) * 3;
            return 0.299 * Rgb[i] + 0.587 * Rgb[i + 1] + 0.114 * Rgb[i + 2];
        }
    }

    private static Image Load(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
        {
            dir = dir.Parent ?? throw new InvalidOperationException("Can't find the repo root above the test output folder.");
        }
        using var stream = File.OpenRead(Path.Combine(dir.FullName, "tests", "fixtures", "screenshots", file));
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlue);
        return new Image(image.Width, image.Height, image.Data);
    }
}
