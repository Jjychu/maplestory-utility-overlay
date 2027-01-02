using System.Numerics;
using System.Runtime.InteropServices;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>Best place a template matched inside one region, in region pixels.</summary>
internal readonly record struct MatchResult(int X, int Y, float Score)
{
    public static MatchResult None { get; } = new(-1, -1, float.NegativeInfinity);
}

/// <summary>One rectangle of a template that is compared: its place in the template, zero-mean pixels and their sum of squares.</summary>
internal readonly record struct TemplatePart(int X, int Y, int Width, int Height, float[] Pixels, double Norm)
{
    /// <summary>A flat part carries no pattern to match.</summary>
    public bool IsFlat => Norm <= 1e-3 * Width * Height;
}

/// <summary>
/// A template ready for matching: zero-mean grayscale pixels at full size and at a coarse size for the
/// first search pass. A plain icon is compared whole. An icon that shows a countdown is compared in two
/// bands, above and below the number, each normalized by itself: the number changes every second, the
/// icon darkens from the bottom up as its time runs out, and the frame around every buff icon (left out
/// too) would make unlike icons look alike.
/// </summary>
internal sealed class PreparedTemplate
{
    /// <summary>Coarse templates are shrunk to about this many pixels on their shorter side.</summary>
    private const int CoarseTargetSize = 12;

    /// <summary>A 32 px icon without its bottom-right corner, where a count is.</summary>
    private static readonly (int Left, int Top, int Right, int Bottom)[] AroundCount = [(2, 2, 30, 20), (2, 20, 14, 30)];

    /// <summary>The same without its bottom-left corner.</summary>
    private static readonly (int Left, int Top, int Right, int Bottom)[] AroundCountAtLeft = [(2, 2, 30, 20), (18, 20, 30, 30)];

    /// <summary>What is compared of an icon without a number.</summary>
    private static readonly (int Left, int Top, int Right, int Bottom)[] InsideFrame = [(3, 0, 29, 3), (0, 3, 32, 29), (3, 29, 29, 32)];

    /// <summary>The bands are too thin to shrink further than this.</summary>
    private const int MaxBandedFactor = 3;

    /// <summary>From this size up (shorter side), coarse hits are refined on a half-size image first (<see cref="Half"/>).</summary>
    internal const int MinHalvedSize = 48;

    public PreparedTemplate(BuffIconTemplate template)
        : this(template.Gray.ToArray(), template.Width, template.Height, template.HasCountdown ? template.CountdownLayout.Bands : template.CountAtLeft ? AroundCountAtLeft : template.HasCount ? AroundCount : null, halve: true)
    {
        CountdownLayout = template.CountdownLayout;
        if (template.HasCountdown && template.CountdownLayout == CountdownLayout.Centered)
        {
            CornerNumber = new PreparedTemplate(template.Gray.ToArray(), Width, Height, CountdownLayout.ClearOfEveryNumber, halve: true);
        }
    }

    private PreparedTemplate(float[] gray, int width, int height, IReadOnlyList<(int Left, int Top, int Right, int Bottom)>? bands, bool halve)
    {
        var hasCountdown = bands is not null;
        Width = width;
        Height = height;
        Factor = Math.Max(1, Math.Min(Width, Height) / CoarseTargetSize);
        if (hasCountdown)
        {
            Factor = Math.Min(Factor, MaxBandedFactor);
        }
        CoarseWidth = Width / Factor;
        CoarseHeight = Height / Factor;

        // An icon without a number leaves out its rounded corners, which show whatever is behind it.
        (int Left, int Top, int Right, int Bottom)[] rects =
            [.. (bands ?? InsideFrame).Select(b => Scale(b, Width / 32f, Height / 32f))];
        Full = [.. rects.Select(r => Part(gray, Width, r))];

        if (Factor > 1)
        {
            var coarse = new float[CoarseWidth * CoarseHeight];
            GrayImage.Downsample(gray, Width, Factor, coarse, CoarseWidth, CoarseHeight);

            // Only the coarse pixels that lie wholly inside a compared rectangle.
            Coarse = [.. rects.Select(r => Part(coarse, CoarseWidth, (
                (r.Left + Factor - 1) / Factor,
                (r.Top + Factor - 1) / Factor,
                Math.Min(CoarseWidth, r.Right / Factor),
                Math.Min(CoarseHeight, r.Bottom / Factor))))];
        }
        else
        {
            Coarse = Full;
        }

        if (halve && Math.Min(Width, Height) >= MinHalvedSize)
        {
            var half = new float[(Width / 2) * (Height / 2)];
            GrayImage.Downsample(gray, Width, 2, half, Width / 2, Height / 2);
            Half = new PreparedTemplate(half, Width / 2, Height / 2, bands, halve: false);
        }
    }

    /// <summary>
    /// The template shrunk by 2, for a large template (<see cref="MinHalvedSize"/>): coarse hits are refined on the
    /// region shrunk by 2, and only the best are checked at full size. Null for a smaller template.
    /// </summary>
    public PreparedTemplate? Half { get; }

    /// <summary>
    /// A buff's icon compared only where no number is, whichever way the game shows it, for when the number is in the
    /// icon's corner. Null for an icon whose number has one place.
    /// </summary>
    public PreparedTemplate? CornerNumber { get; }

    /// <summary>Where the number is on the icon, for the countdown reader.</summary>
    public CountdownLayout CountdownLayout { get; private init; } = CountdownLayout.Centered;

    public int Width { get; }

    public int Height { get; }

    public TemplatePart[] Full { get; }

    /// <summary>How much the coarse pass shrinks images; 1 means there is no coarse pass.</summary>
    public int Factor { get; }

    public int CoarseWidth { get; }

    public int CoarseHeight { get; }

    public TemplatePart[] Coarse { get; }

    private static (int, int, int, int) Scale((int Left, int Top, int Right, int Bottom) r, float x, float y) =>
        ((int)MathF.Round(r.Left * x), (int)MathF.Round(r.Top * y), (int)MathF.Round(r.Right * x), (int)MathF.Round(r.Bottom * y));

    private static TemplatePart Part(float[] source, int sourceWidth, (int Left, int Top, int Right, int Bottom) r)
    {
        var width = Math.Max(0, r.Right - r.Left);
        var height = Math.Max(0, r.Bottom - r.Top);
        var pixels = new float[width * height];
        for (var y = 0; y < height; y++)
        {
            source.AsSpan((r.Top + y) * sourceWidth + r.Left, width).CopyTo(pixels.AsSpan(y * width, width));
        }

        var mean = pixels.Length == 0 ? 0f : pixels.Average();
        var sumSquares = 0d;
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] -= mean;
            sumSquares += (double)pixels[i] * pixels[i];
        }
        return new TemplatePart(r.Left, r.Top, width, height, pixels, sumSquares);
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
    private float[] _rowDots = [];
    private double[] _rowTotals = [];

    /// <summary>
    /// A coarse hit refined on the half-size image is checked at full size if it scores at least this much below the
    /// score that is accepted (and the best one always is). An icon scores about the same at both sizes.
    /// </summary>
    private const float HalfMargin = 0.15f;

    /// <summary>Best match of <paramref name="template"/> in <paramref name="full"/>; stops early once a coarse hit refines to <paramref name="acceptScore"/>.</summary>
    /// <param name="half"><paramref name="full"/> shrunk by 2, used if the template has a <see cref="PreparedTemplate.Half"/>.</param>
    public MatchResult Find(PreparedTemplate template, GrayImage full, GrayImage? coarse, float acceptScore, GrayImage? half = null)
    {
        if (template.Width > full.Width || template.Height > full.Height)
        {
            return MatchResult.None;
        }

        // A large template is refined on the half-size image and looks at only a few full-size windows; any other
        // looks at enough of them to want the tables.
        if (template.Half is null || half is null)
        {
            full.BuildIntegrals();
        }

        if (template.Factor == 1 || coarse is null)
        {
            return Exhaustive(full, template);
        }

        return CoarseToFine(template, full, coarse, acceptScore, template.Half is null ? null : half);
    }

    /// <summary>
    /// Match score of the template's parts with the window of <paramref name="image"/> at (x, y): the NCC
    /// of each part, weighted by its size.
    /// </summary>
    public static float Score(GrayImage image, int x, int y, TemplatePart[] parts)
    {
        double total = 0;
        var weight = 0;
        foreach (var part in parts)
        {
            if (part.IsFlat)
            {
                continue;
            }

            var n = part.Width * part.Height;
            weight += n;
            var (sum, sumSquares) = image.WindowSums(x + part.X, y + part.Y, part.Width, part.Height);
            var variance = sumSquares - sum * sum / n;
            if (variance < 1e-3 * n)
            {
                continue;
            }

            // The template is zero-mean, so sum(I * T) equals sum((I - mean I) * T).
            double dot = 0;
            var pixels = image.Pixels.AsSpan();
            var templateSpan = part.Pixels.AsSpan();
            for (var row = 0; row < part.Height; row++)
            {
                dot += Dot(
                    pixels.Slice((y + part.Y + row) * image.Width + x + part.X, part.Width),
                    templateSpan.Slice(row * part.Width, part.Width));
            }
            total += n * (dot / Math.Sqrt(variance * part.Norm));
        }
        return weight == 0 ? 0f : (float)(total / weight);
    }

    /// <summary>
    /// NCC at one place, read straight from the BGRA frame: used for the hint (where the icon was last
    /// frame) so an icon that hasn't moved costs one template's worth of pixels, not the whole region.
    /// </summary>
    public static float ScoreInFrame(ReadOnlySpan<byte> bgra, int stride, int x, int y, PreparedTemplate template)
    {
        double total = 0;
        var weight = 0;
        foreach (var part in template.Full)
        {
            if (part.IsFlat)
            {
                continue;
            }

            var n = part.Width * part.Height;
            weight += n;
            var t = part.Pixels;
            double sum = 0, sumSquares = 0, dot = 0;
            for (var row = 0; row < part.Height; row++)
            {
                var src = bgra.Slice((y + part.Y + row) * stride + (x + part.X) * 4, part.Width * 4);
                var trow = row * part.Width;
                for (var col = 0; col < part.Width; col++)
                {
                    var i = col * 4;
                    double g = (29 * src[i] + 150 * src[i + 1] + 77 * src[i + 2] + 128) >> 8;
                    sum += g;
                    sumSquares += g * g;
                    dot += g * t[trow + col];
                }
            }
            var variance = sumSquares - sum * sum / n;
            if (variance >= 1e-3 * n)
            {
                total += n * (dot / Math.Sqrt(variance * part.Norm));
            }
        }
        return weight == 0 ? 0f : (float)(total / weight);
    }

    private static MatchResult Exhaustive(GrayImage image, PreparedTemplate template)
    {
        var best = MatchResult.None;
        for (var y = 0; y + template.Height <= image.Height; y++)
        {
            for (var x = 0; x + template.Width <= image.Width; x++)
            {
                var score = Score(image, x, y, template.Full);
                if (score > best.Score)
                {
                    best = new MatchResult(x, y, score);
                }
            }
        }
        return best;
    }

    private MatchResult CoarseToFine(PreparedTemplate template, GrayImage full, GrayImage coarse, float acceptScore, GrayImage? half)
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
        ScoreAll(coarse, template.Coarse, cols, rows, scores);

        // Refine the best few coarse hits, suppressing each one's neighbours so they are distinct places.
        var best = MatchResult.None;
        var bestHalf = MatchResult.None;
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

            if (half is not null)
            {
                // Every half-size position the coarse cell can stand for, then full size next to the best one if it
                // could pass: about a third of the work of the full-size grid below.
                var reach = (f + 1) / 2;
                var halfBest = BestIn(
                    half, template.Half!, cx * f / 2 - reach, cy * f / 2 - reach, cx * f / 2 + reach, cy * f / 2 + reach, 1);
                if (halfBest.X >= 0 && (halfBest.Score > bestHalf.Score || halfBest.Score >= acceptScore - HalfMargin))
                {
                    if (halfBest.Score > bestHalf.Score)
                    {
                        bestHalf = halfBest;
                    }
                    var checkedAtFull = BestIn(
                        full, template, 2 * halfBest.X - 1, 2 * halfBest.Y - 1, 2 * halfBest.X + 1, 2 * halfBest.Y + 1, 1);
                    if (checkedAtFull.Score > best.Score)
                    {
                        best = checkedAtFull;
                    }
                    if (best.Score >= acceptScore)
                    {
                        break;
                    }
                }
                continue;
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

    /// <summary>
    /// <see cref="Score"/> at every position (x &lt; <paramref name="cols"/>, y &lt; <paramref name="rows"/>), a row of
    /// positions at a time: each template pixel times the image row shifted by its column is added to the whole row
    /// of sums at once, which vectorizes where a dot product per position (a dozen pixels a row) doesn't.
    /// </summary>
    private void ScoreAll(GrayImage image, TemplatePart[] parts, int cols, int rows, Span<float> scores)
    {
        if (_rowDots.Length < cols)
        {
            _rowDots = new float[cols];
            _rowTotals = new double[cols];
        }
        var dots = _rowDots.AsSpan(0, cols);
        var totals = _rowTotals.AsSpan(0, cols);
        var weight = 0;
        foreach (var part in parts)
        {
            weight += part.IsFlat ? 0 : part.Width * part.Height;
        }
        var pixels = image.Pixels.AsSpan();
        for (var y = 0; y < rows; y++)
        {
            totals.Clear();
            foreach (var part in parts)
            {
                if (part.IsFlat)
                {
                    continue;
                }
                dots.Clear();
                for (var row = 0; row < part.Height; row++)
                {
                    var source = pixels.Slice((y + part.Y + row) * image.Width + part.X, cols + part.Width - 1);
                    for (var column = 0; column < part.Width; column++)
                    {
                        AddScaled(part.Pixels[row * part.Width + column], source.Slice(column, cols), dots);
                    }
                }

                var n = part.Width * part.Height;
                for (var x = 0; x < cols; x++)
                {
                    var (sum, sumSquares) = image.WindowSums(x + part.X, y + part.Y, part.Width, part.Height);
                    var variance = sumSquares - sum * sum / n;
                    if (variance >= 1e-3 * n)
                    {
                        totals[x] += n * (dots[x] / Math.Sqrt(variance * part.Norm));
                    }
                }
            }
            var scoreRow = scores.Slice(y * cols, cols);
            for (var x = 0; x < cols; x++)
            {
                scoreRow[x] = weight == 0 ? 0f : (float)(totals[x] / weight);
            }
        }
    }

    /// <summary><paramref name="target"/>[i] += <paramref name="factor"/> * <paramref name="source"/>[i].</summary>
    private static void AddScaled(float factor, ReadOnlySpan<float> source, Span<float> target)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated && target.Length >= Vector<float>.Count)
        {
            var scale = new Vector<float>(factor);
            var last = target.Length - Vector<float>.Count;
            for (; i <= last; i += Vector<float>.Count)
            {
                (new Vector<float>(target[i..]) + scale * new Vector<float>(source[i..])).CopyTo(target[i..]);
            }
        }
        for (; i < target.Length; i++)
        {
            target[i] += factor * source[i];
        }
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
                var score = Score(image, x, y, template.Full);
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
