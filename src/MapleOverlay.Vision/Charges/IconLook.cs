using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// Remembers how a quickslot icon looks while its number is read, to tell afterwards whether an icon without a number is
/// at zero or covered (a window, a tooltip). Rows of the icon are compared one by one, each against its own mean, so
/// dimming, the sweep of a cooldown and a changing number don't matter. Measured on the fixtures: the same icon is at 0.77
/// or more, also with a sweep and a cooldown number over it; other parts of the game are under 0.4 in 99 of 100 places.
/// </summary>
internal sealed class IconLook
{
    /// <summary>How alike the icon has to be to be the one remembered, from -1 to 1.</summary>
    public const double Alike = 0.7;

    /// <summary>The same for the frame around the corner the number is in, which a cover may hide alone.</summary>
    public const double CornerAlike = 0.5;

    private const int Cells = 16, Corner = 7; // the number is right of and below this cell, or as far from the other side
    private const int Depth = 3; // pixels of the frame no digit reaches, at the size of 32
    private double[]? _look;
    private double[]? _corner;

    /// <summary>The number is in the icon's bottom-left corner, as far as known.</summary>
    public bool NumberAtLeft { get; private set; }

    public void Learn(CapturedFrame frame, QuickslotBox box, bool numberAtLeft)
    {
        NumberAtLeft = numberAtLeft;
        (_look, _corner) = (Look(frame, box), Edge(frame, box));
    }

    /// <summary>
    /// True if the icon is in sight, its corner included. Before its look is known, whether an icon's frame is there.
    /// </summary>
    public bool IsInSight(CapturedFrame frame, QuickslotBox box) => _look is { } look && _corner is { } corner
        ? Likeness(look, Look(frame, box)) >= Alike && Correlation(corner, Edge(frame, box)) >= CornerAlike
        : IconOutline.IsNear(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, box.X, box.Y, Math.Min(box.Width, box.Height));

    // The brightness of a grid of cells.
    private static double[] Look(CapturedFrame frame, QuickslotBox box)
    {
        var cells = new double[Cells * Cells];
        for (var y = 0; y < Cells; y++)
        {
            for (var x = 0; x < Cells; x++)
            {
                cells[(y * Cells) + x] = Mean(
                    frame, box.X + (x * box.Width / Cells), box.Y + (y * box.Height / Cells), box.X + ((x + 1) * box.Width / Cells), box.Y + ((y + 1) * box.Height / Cells));
            }
        }
        return cells;
    }

    // The bottom and the side edge beside the number, line by line from the outside in.
    private double[] Edge(CapturedFrame frame, QuickslotBox box)
    {
        var (right, bottom) = (box.X + box.Width, box.Y + box.Height);
        var (fromX, fromY) = (box.X + (box.Width * 9 / 16), box.Y + (box.Height * 9 / 16));
        var (toX, toY) = (right - (box.Width / 8), bottom - (box.Height / 8));
        var lines = new double[Depth * 2];
        for (var i = 0; i < Depth; i++)
        {
            var (near, far) = (i * box.Width / 32, (i + 1) * box.Width / 32);
            far = Math.Max(far, near + 1);
            if (NumberAtLeft)
            {
                lines[i] = Mean(frame, box.X + right - toX, bottom - far, box.X + right - fromX, bottom - near);
                lines[Depth + i] = Mean(frame, box.X + near, fromY, box.X + far, toY);
                continue;
            }
            lines[i] = Mean(frame, fromX, bottom - far, toX, bottom - near);
            lines[Depth + i] = Mean(frame, right - far, fromY, right - near, toY);
        }
        return lines;
    }

    private static double Mean(CapturedFrame frame, int left, int top, int right, int bottom)
    {
        var pixels = frame.Pixels.Span;
        long sum = 0;
        for (var y = top; y < bottom; y++)
        {
            var row = pixels.Slice((y * frame.Stride) + (left * CapturedFrame.BytesPerPixel), (right - left) * CapturedFrame.BytesPerPixel);
            for (var i = 0; i < row.Length; i += CapturedFrame.BytesPerPixel)
            {
                sum += row[i] + row[i + 1] + row[i + 2];
            }
        }
        return sum / (3.0 * Math.Max(1, (right - left) * (bottom - top)));
    }

    // How alike the rows are on average, rows with more to see counting more.
    private double Likeness(double[] known, double[] now)
    {
        double sum = 0, weights = 0;
        for (var y = 0; y < Cells; y++)
        {
            var length = y < Cells * 9 / 16 ? Cells : Corner;
            var from = (y * Cells) + (NumberAtLeft ? Cells - length : 0);
            var before = known.AsSpan(from, length);
            var weight = Spread(before);
            if (weight >= 12) // a plain row says nothing
            {
                sum += weight * Correlation(before, now.AsSpan(from, length));
                weights += weight;
            }
        }
        return weights > 0 ? sum / weights : 0;
    }

    private static double Correlation(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
    {
        var (meanA, meanB) = (MeanOf(a), MeanOf(b));
        var (spreadA, spreadB) = (Spread(a), Spread(b));
        if (spreadA < 1 || spreadB < 4)
        {
            return 0;
        }
        double sum = 0;
        for (var i = 0; i < a.Length; i++)
        {
            sum += (a[i] - meanA) * (b[i] - meanB);
        }
        return sum / (spreadA * spreadB);
    }

    private static double Spread(ReadOnlySpan<double> values)
    {
        var mean = MeanOf(values);
        double sum = 0;
        foreach (var value in values)
        {
            sum += (value - mean) * (value - mean);
        }
        return Math.Sqrt(sum);
    }

    private static double MeanOf(ReadOnlySpan<double> values)
    {
        double sum = 0;
        foreach (var value in values)
        {
            sum += value;
        }
        return sum / values.Length;
    }
}
