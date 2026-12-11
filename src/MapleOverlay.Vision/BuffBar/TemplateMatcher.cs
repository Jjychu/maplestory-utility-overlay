using System.Numerics;
using System.Runtime.InteropServices;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>Best place a template matched inside one region, in region pixels.</summary>
internal readonly record struct MatchResult(int X, int Y, float Score)
{
    public static MatchResult None { get; } = new(-1, -1, float.NegativeInfinity);
}

/// <summary>
/// A template ready for matching: zero-mean grayscale pixels at full size and at a coarse size for the
/// first search pass.
/// </summary>
internal sealed class PreparedTemplate
{
    /// <summary>Coarse templates are shrunk to about this many pixels on their shorter side.</summary>
    private const int CoarseTargetSize = 12;

    public PreparedTemplate(BuffIconTemplate template)
    {
        Width = template.Width;
        Height = template.Height;
        Full = ZeroMean(template.Gray.ToArray(), out var norm);
        FullNorm = norm;

        Factor = Math.Max(1, Math.Min(Width, Height) / CoarseTargetSize);
        CoarseWidth = Width / Factor;
        CoarseHeight = Height / Factor;
        if (Factor > 1)
        {
            var coarse = new float[CoarseWidth * CoarseHeight];
            GrayImage.Downsample(template.Gray, Width, Factor, coarse, CoarseWidth, CoarseHeight);
            Coarse = ZeroMean(coarse, out norm);
            CoarseNorm = norm;
        }
        else
        {
            Coarse = Full;
            CoarseNorm = FullNorm;
        }
    }

    public int Width { get; }

    public int Height { get; }

    public float[] Full { get; }

    public double FullNorm { get; }

    /// <summary>How much the coarse pass shrinks images; 1 means there is no coarse pass.</summary>
    public int Factor { get; }

    public int CoarseWidth { get; }

    public int CoarseHeight { get; }

    public float[] Coarse { get; }

    public double CoarseNorm { get; }

    private static float[] ZeroMean(float[] pixels, out double sumSquares)
    {
        var mean = pixels.Average();
        sumSquares = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] -= mean;
            sumSquares += (double)pixels[i] * pixels[i];
        }
        return pixels;
    }
}

/// <summary>
/// Zero-mean normalized cross-correlation (scores -1..1, unaffected by uniform brightness/contrast
/// changes), searched coarse-to-fine: every position of a shrunk copy, then full size around the best
/// few coarse hits. A hint (where the icon was last frame) is tried first and ends the search if it
/// already scores well enough.
/// </summary>
internal sealed class TemplateMatcher
{
    /// <summary>Coarse candidates refined at full size.</summary>
    private const int Candidates = 12;

    private float[] _coarseScores = [];

    /// <summary>Best match of <paramref name="template"/> in <paramref name="full"/>; stops early once a coarse hit refines to <paramref name="acceptScore"/>.</summary>
    public MatchResult Find(PreparedTemplate template, GrayImage full, GrayImage? coarse, float acceptScore)
    {
        if (template.Width > full.Width || template.Height > full.Height)
        {
            return MatchResult.None;
        }

        if (template.Factor == 1 || coarse is null)
        {
            return Exhaustive(full, template);
        }

        return CoarseToFine(template, full, coarse, acceptScore);
    }

    /// <summary>NCC of the zero-mean template <paramref name="t"/> with the window of <paramref name="image"/> at (x, y).</summary>
    public static float Score(GrayImage image, int x, int y, float[] t, int width, int height, double templateNorm)
    {
        var n = width * height;
        var (sum, sumSquares) = image.WindowSums(x, y, width, height);
        var variance = sumSquares - sum * sum / n;
        // Flat windows (and flat templates) carry no pattern to match.
        if (variance < 1e-3 * n || templateNorm < 1e-3 * n)
        {
            return 0f;
        }

        // The template is zero-mean, so sum(I * T) equals sum((I - mean I) * T).
        double dot = 0;
        var pixels = image.Pixels.AsSpan();
        var templateSpan = t.AsSpan();
        for (var row = 0; row < height; row++)
        {
            dot += Dot(pixels.Slice((y + row) * image.Width + x, width), templateSpan.Slice(row * width, width));
        }
        return (float)(dot / Math.Sqrt(variance * templateNorm));
    }

    /// <summary>
    /// NCC at one place, read straight from the BGRA frame: used for the hint (where the icon was last
    /// frame) so an icon that hasn't moved costs one template's worth of pixels, not the whole region.
    /// </summary>
    public static float ScoreInFrame(ReadOnlySpan<byte> bgra, int stride, int x, int y, PreparedTemplate template)
    {
        var width = template.Width;
        var height = template.Height;
        var n = width * height;
        var t = template.Full;
        double sum = 0, sumSquares = 0, dot = 0;
        for (var row = 0; row < height; row++)
        {
            var src = bgra.Slice((y + row) * stride + x * 4, width * 4);
            var trow = row * width;
            for (var col = 0; col < width; col++)
            {
                var i = col * 4;
                double g = (29 * src[i] + 150 * src[i + 1] + 77 * src[i + 2] + 128) >> 8;
                sum += g;
                sumSquares += g * g;
                dot += g * t[trow + col];
            }
        }
        var variance = sumSquares - sum * sum / n;
        if (variance < 1e-3 * n || template.FullNorm < 1e-3 * n)
        {
            return 0f;
        }
        return (float)(dot / Math.Sqrt(variance * template.FullNorm));
    }

    private static MatchResult Exhaustive(GrayImage image, PreparedTemplate template)
    {
        var best = MatchResult.None;
        for (var y = 0; y + template.Height <= image.Height; y++)
        {
            for (var x = 0; x + template.Width <= image.Width; x++)
            {
                var score = Score(image, x, y, template.Full, template.Width, template.Height, template.FullNorm);
                if (score > best.Score)
                {
                    best = new MatchResult(x, y, score);
                }
            }
        }
        return best;
    }

    private MatchResult CoarseToFine(PreparedTemplate template, GrayImage full, GrayImage coarse, float acceptScore)
    {
        var cols = coarse.Width - template.CoarseWidth + 1;
        var rows = coarse.Height - template.CoarseHeight + 1;
        if (cols <= 0 || rows <= 0)
        {
            return Exhaustive(full, template);
        }

        if (_coarseScores.Length < cols * rows)
        {
            _coarseScores = new float[cols * rows];
        }
        var scores = _coarseScores.AsSpan(0, cols * rows);
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < cols; x++)
            {
                scores[y * cols + x] = Score(
                    coarse, x, y, template.Coarse, template.CoarseWidth, template.CoarseHeight, template.CoarseNorm);
            }
        }

        // Refine the best few coarse hits, suppressing each one's neighbours so they are distinct places.
        var best = MatchResult.None;
        var radius = Math.Max(1, Math.Min(template.CoarseWidth, template.CoarseHeight) / 2);
        var f = template.Factor;
        for (var c = 0; c < Candidates; c++)
        {
            var at = IndexOfMax(scores);
            if (at < 0)
            {
                break;
            }
            var cx = at % cols;
            var cy = at / cols;
            for (var y = Math.Max(0, cy - radius); y <= Math.Min(rows - 1, cy + radius); y++)
            {
                scores.Slice(y * cols + Math.Max(0, cx - radius), Math.Min(cols - 1, cx + radius) - Math.Max(0, cx - radius) + 1)
                    .Fill(float.NegativeInfinity);
            }

            // Full size around the coarse hit: a grid with a step of half a coarse cell, then every
            // position next to the best grid point.
            var step = Math.Max(1, f / 2);
            var gridBest = BestIn(full, template, cx * f - f, cy * f - f, cx * f + f, cy * f + f, step);
            if (step > 1 && gridBest.X >= 0)
            {
                gridBest = BestIn(
                    full, template, gridBest.X - step + 1, gridBest.Y - step + 1, gridBest.X + step - 1, gridBest.Y + step - 1, 1);
            }
            if (gridBest.Score > best.Score)
            {
                best = gridBest;
            }
            if (best.Score >= acceptScore)
            {
                break;
            }
        }
        return best;
    }

    /// <summary>Best score at positions (x0..x1, y0..y1) stepping by <paramref name="step"/>, clamped to the image.</summary>
    private static MatchResult BestIn(GrayImage image, PreparedTemplate template, int x0, int y0, int x1, int y1, int step)
    {
        x0 = Math.Max(0, x0);
        y0 = Math.Max(0, y0);
        x1 = Math.Min(image.Width - template.Width, x1);
        y1 = Math.Min(image.Height - template.Height, y1);
        var best = MatchResult.None;
        for (var y = y0; y <= y1; y += step)
        {
            for (var x = x0; x <= x1; x += step)
            {
                var score = Score(image, x, y, template.Full, template.Width, template.Height, template.FullNorm);
                if (score > best.Score)
                {
                    best = new MatchResult(x, y, score);
                }
            }
        }
        return best;
    }

    private static int IndexOfMax(ReadOnlySpan<float> values)
    {
        var at = -1;
        var max = float.NegativeInfinity;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] > max)
            {
                max = values[i];
                at = i;
            }
        }
        return at;
    }

    private static double Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var i = 0;
        var total = 0f;
        if (Vector.IsHardwareAccelerated && a.Length >= Vector<float>.Count)
        {
            var acc = Vector<float>.Zero;
            var va = MemoryMarshal.Cast<float, Vector<float>>(a);
            var vb = MemoryMarshal.Cast<float, Vector<float>>(b);
            for (var v = 0; v < va.Length; v++)
            {
                acc += va[v] * vb[v];
            }
            total = Vector.Sum(acc);
            i = va.Length * Vector<float>.Count;
        }
        for (; i < a.Length; i++)
        {
            total += a[i] * b[i];
        }
        return total;
    }
}
