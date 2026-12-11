using MapleOverlay.Core;

namespace MapleOverlay.Features.Fatal;

/// <summary>
/// Prepares the player's calibrated icon template for the widget (display only; the saved template and detection are
/// untouched). A loosely drawn calibration box leaves a margin (game background, window chrome, darker corners) around
/// the icon, so the trimmer finds the icon itself, in this order:
/// 1) a gold/yellow frame (a ring of saturated warm pixels) and its outer edge,
/// 2) the outermost strong, sharp edges on each side (the icon is crisp, the margin is flat or blurred),
/// 3) the old rule: rows/columns that are not near-black.
/// Every result is then cropped and everything outside the icon's rounded rectangle fades to transparent with a soft edge.
/// Unusable, tiny, all-dark images and trims that would cut away an implausible amount come back unchanged.
/// </summary>
public static class IconTrimmer
{
    private const int MinSize = 8;
    private const byte BrightThreshold = 48;
    private const byte MinAlpha = 32;
    private const double LineFraction = 0.2;
    private const double MaxTrimFractionDark = 0.4;
    private const double MinKeptFraction = 0.4;
    private const double CornerRadiusFraction = 0.1;
    private const double SquareTolerance = 0.08;

    private readonly record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left + 1;
        public int Height => Bottom - Top + 1;
    }

    /// <summary>The trimmed, corner-masked copy of <paramref name="source"/>, or <paramref name="source"/> itself when it is unusable, tiny, all dark, or the trim would remove too much.</summary>
    public static TemplateImageData Trim(TemplateImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        int w = source.Width, h = source.Height;
        if (w < MinSize || h < MinSize || source.Bgra.Length < (long)w * h * 4)
        {
            return source;
        }
        var src = source.Bgra.Span;

        var box = FindGoldFrame(src, w, h) ?? FindEdgeBox(src, w, h) ?? FindBrightBox(src, w, h);
        if (box is not { } b)
        {
            return source;
        }

        int nw = b.Width, nh = b.Height;
        var result = new byte[nw * nh * 4];
        for (var y = 0; y < nh; y++)
        {
            src.Slice(((b.Top + y) * w + b.Left) * 4, nw * 4).CopyTo(result.AsSpan(y * nw * 4, nw * 4));
        }
        ApplyCornerMask(result, nw, nh);
        return new TemplateImageData(nw, nh, result);
    }

    /// <summary>A black copy of the icon's shape (alpha scaled by <paramref name="opacity"/>), used as the darkening cover.</summary>
    public static TemplateImageData Silhouette(TemplateImageData icon, double opacity)
    {
        ArgumentNullException.ThrowIfNull(icon);
        var src = icon.Bgra.Span;
        var result = new byte[icon.Width * icon.Height * 4];
        for (var i = 0; i < icon.Width * icon.Height; i++)
        {
            result[i * 4 + 3] = (byte)Math.Round(src[i * 4 + 3] * Math.Clamp(opacity, 0, 1));
        }
        return new TemplateImageData(icon.Width, icon.Height, result);
    }

    private static bool Plausible(Box b, int w, int h, double minKept)
    {
        if (b.Right < b.Left || b.Bottom < b.Top || b.Width < MinSize || b.Height < MinSize)
        {
            return false;
        }
        if (b.Width < w * minKept || b.Height < h * minKept)
        {
            return false;
        }
        var aspect = (double)b.Width / b.Height;
        return aspect is >= 0.5 and <= 2.0;
    }

    // ---- 1) gold frame ----

    private static bool IsGold(ReadOnlySpan<byte> px, int i)
    {
        if (px[i + 3] < MinAlpha)
        {
            return false;
        }
        int bl = px[i], g = px[i + 1], r = px[i + 2];
        var max = Math.Max(r, Math.Max(g, bl));
        var min = Math.Min(r, Math.Min(g, bl));
        // Warm and saturated: red is the strongest channel, green clearly above blue (hue about 20-60 degrees).
        return max >= 110 && r == max && g >= bl + 0.3 * (r - bl) && (max - min) >= 0.4 * max;
    }

    private static Box? FindGoldFrame(ReadOnlySpan<byte> src, int w, int h)
    {
        var gold = new bool[w * h];
        var rows = new int[h];
        var cols = new int[w];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (IsGold(src, (y * w + x) * 4))
                {
                    gold[y * w + x] = true;
                    rows[y]++;
                    cols[x]++;
                }
            }
        }
        var maxRow = rows.Max();
        var maxCol = cols.Max();
        if (maxRow < MinSize || maxCol < MinSize)
        {
            return null;
        }
        var top = FirstAtLeast(rows, (int)Math.Ceiling(maxRow * 0.6), false);
        var bottom = FirstAtLeast(rows, (int)Math.Ceiling(maxRow * 0.6), true);
        var left = FirstAtLeast(cols, (int)Math.Ceiling(maxCol * 0.6), false);
        var right = FirstAtLeast(cols, (int)Math.Ceiling(maxCol * 0.6), true);
        if (top < 0 || left < 0)
        {
            return null;
        }
        var box = new Box(left, top, right, bottom);
        if (!Plausible(box, w, h, MinKeptFraction))
        {
            return null;
        }

        // It must be a ring: gold along each of the four sides (within a 3 px band), not just a gold blob.
        const int band = 3;
        bool Side(int from, int to, Func<int, int, bool> hit)
        {
            var margin = (to - from + 1) / 10;
            int total = 0, ok = 0;
            for (var t = from + margin; t <= to - margin; t++)
            {
                total++;
                for (var d = 0; d < band; d++)
                {
                    if (hit(t, d)) { ok++; break; }
                }
            }
            return total > 0 && ok >= total * 0.6;
        }
        var ring =
            Side(left, right, (x, d) => top + d <= bottom && gold[(top + d) * w + x]) &&
            Side(left, right, (x, d) => bottom - d >= top && gold[(bottom - d) * w + x]) &&
            Side(top, bottom, (y, d) => left + d <= right && gold[y * w + left + d]) &&
            Side(top, bottom, (y, d) => right - d >= left && gold[y * w + right - d]);
        return ring ? box : null;
    }

    // ---- 2) strong outer edges ----

    private static Box? FindEdgeBox(ReadOnlySpan<byte> src, int w, int h)
    {
        // Average colour change between neighbouring pixels, per column (over the middle rows, away from rounded
        // corners) and per row (over the middle columns).
        var colEdge = new double[w];
        var rowEdge = new double[h];
        int y0 = h / 5, y1 = h - h / 5, x0 = w / 5, x1 = w - w / 5;
        for (var x = 1; x < w; x++)
        {
            double sum = 0;
            for (var y = y0; y < y1; y++)
            {
                sum += Diff(src, (y * w + x) * 4, (y * w + x - 1) * 4);
            }
            colEdge[x] = sum / Math.Max(1, y1 - y0);
        }
        for (var y = 1; y < h; y++)
        {
            double sum = 0;
            for (var x = x0; x < x1; x++)
            {
                sum += Diff(src, (y * w + x) * 4, ((y - 1) * w + x) * 4);
            }
            rowEdge[y] = sum / Math.Max(1, x1 - x0);
        }
        var xs = StrongEdges(colEdge);
        var ys = StrongEdges(rowEdge);
        if (xs is null || ys is null)
        {
            return null;
        }
        // Outermost strong step on each side: step i lies between pixel i-1 and i, so a start edge i is the first icon
        // pixel and an end edge i means the last icon pixel is i-1. An edge within a pixel of the image border means
        // the icon already reaches it.
        int Start(int i) => i <= 1 ? 0 : i;
        int End(int i, int n) => i >= n - 2 ? n - 1 : i - 1;
        var (left, right) = (Start(xs[0]), End(xs[^1], w));
        var (top, bottom) = (Start(ys[0]), End(ys[^1], h));

        // Strong edges can also belong to what lies behind the icon (a bright strip, a window border). The icon is
        // about square, so when the outer box clearly isn't, re-pick the longer axis' sides from the strong edges
        // near each end so that the box gets closest to square (accepted only when that gets near enough).
        var aspect = (double)(right - left + 1) / (bottom - top + 1);
        if (Math.Abs(aspect - 1) > SquareTolerance)
        {
            var horizontal = aspect > 1;
            var edges = horizontal ? xs : ys;
            var n = horizontal ? w : h;
            var other = horizontal ? bottom - top + 1 : right - left + 1;
            int bestLo = horizontal ? left : top, bestHi = horizontal ? right : bottom;
            var best = Math.Abs(aspect - 1);
            foreach (var lo in edges.Where(e => e < n * 0.3).Select(Start))
            {
                foreach (var hi in edges.Where(e => e > n * 0.7).Select(e => End(e, n)))
                {
                    var len = hi - lo + 1;
                    var ratio = horizontal ? (double)len / other : (double)other / len;
                    if (Math.Abs(ratio - 1) < best - 1e-9)
                    {
                        best = Math.Abs(ratio - 1);
                        bestLo = lo;
                        bestHi = hi;
                    }
                }
            }
            if (best <= SquareTolerance)
            {
                if (horizontal) { (left, right) = (bestLo, bestHi); } else { (top, bottom) = (bestLo, bestHi); }
            }
        }
        var box = new Box(left, top, right, bottom);
        return Plausible(box, w, h, MinKeptFraction) ? box : null;
    }

    /// <summary>Indices whose edge strength is a clear step (at least 30% of the strongest and 12 levels), ascending; null when the image has no edges to speak of.</summary>
    private static List<int>? StrongEdges(double[] profile)
    {
        var max = profile.Max();
        if (max < 12)
        {
            return null; // flat image: no edges to speak of
        }
        var threshold = Math.Max(12, max * 0.3);
        var list = new List<int>();
        for (var i = 0; i < profile.Length; i++)
        {
            if (profile[i] >= threshold) { list.Add(i); }
        }
        return list.Count >= 2 ? list : null;
    }

    private static double Diff(ReadOnlySpan<byte> px, int a, int b) =>
        (Math.Abs(px[a] - px[b]) + Math.Abs(px[a + 1] - px[b + 1]) + Math.Abs(px[a + 2] - px[b + 2])) / 3.0;

    // ---- 3) legacy: not near-black ----

    private static bool IsContent(ReadOnlySpan<byte> px, int i) =>
        px[i + 3] >= MinAlpha && Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) > BrightThreshold;

    private static Box? FindBrightBox(ReadOnlySpan<byte> src, int w, int h)
    {
        var rowCount = new int[h];
        var colCount = new int[w];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (IsContent(src, (y * w + x) * 4))
                {
                    rowCount[y]++;
                    colCount[x]++;
                }
            }
        }
        var top = FirstAtLeast(rowCount, (int)Math.Ceiling(w * LineFraction), false);
        var bottom = FirstAtLeast(rowCount, (int)Math.Ceiling(w * LineFraction), true);
        var left = FirstAtLeast(colCount, (int)Math.Ceiling(h * LineFraction), false);
        var right = FirstAtLeast(colCount, (int)Math.Ceiling(h * LineFraction), true);
        if (top < 0 || left < 0 || bottom < top || right < left)
        {
            return null; // all dark
        }
        var box = new Box(left, top, right, bottom);
        if (box.Width < w * (1 - MaxTrimFractionDark) || box.Height < h * (1 - MaxTrimFractionDark) || box.Width < MinSize || box.Height < MinSize)
        {
            return null; // would cut away too much: not a margin
        }
        return box;
    }

    private static int FirstAtLeast(int[] counts, int min, bool fromEnd)
    {
        if (fromEnd)
        {
            for (var i = counts.Length - 1; i >= 0; i--)
            {
                if (counts[i] >= min) { return i; }
            }
        }
        else
        {
            for (var i = 0; i < counts.Length; i++)
            {
                if (counts[i] >= min) { return i; }
            }
        }
        return -1;
    }

    /// <summary>Fades everything outside a rounded rectangle (whatever its colour) to transparent, with a soft 1 px edge.</summary>
    private static void ApplyCornerMask(byte[] bgra, int w, int h)
    {
        var r = Math.Max(1.5, Math.Min(w, h) * CornerRadiusFraction);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var cx = x + 0.5 < r ? r : x + 0.5 > w - r ? w - r : x + 0.5;
                var cy = y + 0.5 < r ? r : y + 0.5 > h - r ? h - r : y + 0.5;
                var dx = x + 0.5 - cx;
                var dy = y + 0.5 - cy;
                var coverage = Math.Clamp(r - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1);
                if (coverage < 1)
                {
                    var i = (y * w + x) * 4 + 3;
                    bgra[i] = (byte)Math.Round(bgra[i] * coverage);
                }
            }
        }
    }
}
