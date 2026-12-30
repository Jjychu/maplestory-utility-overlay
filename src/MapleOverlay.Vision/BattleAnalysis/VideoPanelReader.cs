using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.BattleAnalysis;

/// <summary>
/// Finds and reads the Battle Analysis panel on a frame of a video, where compression changes every pixel a little and
/// smears the colours of small text (<see cref="CapturedFrame.Luma"/>). It knows the panel as
/// <see cref="BattleAnalysisPanelFinder"/> and <see cref="BattleAnalysisTextReader"/> do, but by brightness, and takes for
/// each place the character that fits best. One that doesn't fit well, or hardly better than another, gives no reading.
/// </summary>
/// <remarks>How far off a pixel is counts as a share of the digits' own brightness, so a wholly wrong pixel costs about 0.4.</remarks>
internal static class VideoPanelReader
{
    // The label. Before compression its white is 238 to 255 and what is compared around it at most 222.
    private const int LabelWhite = 230;
    private const int LabelDark = 228;
    private const double LabelError = 5;      // mean over the pixels compared
    private const int LabelContrast = 90;     // between the means of the two: about 150 on a panel
    private const int FirstLetter = 7;        // the T's columns: enough to rule most places out
    private const int StemLevel = 190;        // of a pixel worth a closer look

    // The numbers. Of their brightness, their solid pixels have all and the soft edges at most 0.81.
    private const double SolidFrom = 0.90;
    private const float SoftUpTo = 0.83f;
    private const float LabelNoise = 0.09f; // undoing the blending at a scale like 1.88 adds some
    private const float PanelUpTo = 0.65f;    // behind the numbers: at most about 0.55
    private const int DigitReach = 8;         // columns a digit and the gap before the next can take
    private const double MostError = 0.9;     // of one character: 0.05 to 0.2 at ordinary bitrates
    private const double LeastLead = 0.25;    // of the best character over the next, which must also fit
    private const double LeastLeadShare = 2;  // this many times worse
    private const double MostStray = 0.5;     // where nothing should be

    // Yellow is this much brighter than its blue, the white label seldom is. Only tells how far the label is free: smeared
    // into the digits' thin tips, little of it is left.
    private const int YellowFrom = 4;
    private const int YellowFull = 18;

    /// <summary>
    /// How bright the label is in the rows of the total, which long numbers run into: ninths of white, rounded up, a dot for
    /// what is no brighter than a digit's soft edge.
    /// </summary>
    private static readonly string[] LabelBehind =
    [
        ".79...9996.9999.9997.69....79...99.6999..79997799..69996..89989..998",
        ".79..98.79..97....69.79....69...79....89.896699.98....89.79..99.98.97",
        ".79..96..96.97..7999669....79...79..8999.79..97.89..8999.89..89.96.89",
        ".79.69...97.97.796.9669....69...89.89.69.89..97.89.89.79.89..98699999",
        ".79..9...97.98.89..9.69....79...98.98.69.79..97.89.98.79.796.99.96",
        ".79..98.79..98.79.79.79....79..89..99.99.79..97.89.99.99..89998.98",
        ".79...9996..799.9989669....79998....9989.89..97.89..9989.....97..9997",
        "..........................................................9997",
        "",
        "",
        "",
    ];

    private const int LabelColumns = 72;

    private const int Columns = BattleAnalysisTextReader.Columns;
    private const int Rows = BattleAnalysisGlyphs.Height;

    /// <summary>The panel if it is on this frame (which must have been read whole); one whose numbers can be read is preferred.</summary>
    public static PanelOrigin? Find(CapturedFrame frame, int scale)
    {
        PanelOrigin? unread = null;
        var luma = frame.Luma.Span;
        for (var y = scale / 2; y < frame.Height; y += BattleAnalysisPanelFinder.StemRows * scale)
        {
            for (var x = scale / 2; x < frame.Width; x += scale)
            {
                if (luma[y * frame.Width + x] < StemLevel || LabelAround(frame, x, y, scale) is not { } found)
                {
                    continue;
                }
                if (Read(frame, found, scale) is not null)
                {
                    return found;
                }
                unread ??= found;
            }
        }
        return unread;
    }

    public static bool IsLabelAt(CapturedFrame frame, PanelOrigin origin, int scale) => LabelErrorAt(frame, origin, scale) <= LabelError;

    /// <summary>The numbers of the panel at <paramref name="origin"/>, or null if they can't be told for certain.</summary>
    public static BattleAnalysisReading? Read(CapturedFrame frame, PanelOrigin origin, int scale)
    {
        Span<float> cells = stackalloc float[Columns * Rows];
        Span<float> soft = stackalloc float[Columns * Rows];
        Fill(frame, origin, scale, BattleAnalysisTextReader.TotalTop, cells, soft);
        if (ReadTotal(new Line(cells, soft), out var left) is not { } total || !IsFreeUpTo(frame, origin, scale, left))
        {
            return null;
        }
        Fill(frame, origin, scale, BattleAnalysisTextReader.DurationTop, cells, soft);
        return ReadDuration(new Line(cells, soft)) is { } duration ? new BattleAnalysisReading(total, duration) : null;
    }

    // The label if the bright pixel at (x, y) is in its T's stem. Which row of the stem and, at a larger scale, which pixel of
    // its block it is, is told by what fits best.
    private static PanelOrigin? LabelAround(CapturedFrame frame, int x, int y, int scale)
    {
        var (best, error) = ((PanelOrigin?)null, LabelError);
        for (var up = 0; up < BattleAnalysisPanelFinder.StemRows; up++)
        {
            if (y - up * scale < 0 || frame.Luma.Span[(y - up * scale) * frame.Width + x] < StemLevel)
            {
                break; // above the stem, so any higher start is too
            }
            for (var dy = 0; dy < scale; dy++)
            {
                for (var dx = 0; dx < scale; dx++)
                {
                    var origin = new PanelOrigin(x - dx - BattleAnalysisPanelFinder.StemColumn * scale, y - dy - up * scale);
                    if (LabelErrorAt(frame, origin, scale, error) is var at && at < error)
                    {
                        (best, error) = (origin, at);
                    }
                }
            }
        }
        return best;
    }

    // How far the label is from being there, a mean over the pixels compared; gives up early once it can't be under the most.
    private static double LabelErrorAt(CapturedFrame frame, PanelOrigin origin, int scale, double most = LabelError)
    {
        var (white, compared) = (BattleAnalysisPanelFinder.White, BattleAnalysisPanelFinder.Compared);
        var pixels = new Pixels(frame, origin, scale);
        double sum = 0;
        var (whites, darks, whiteSum, darkSum) = (0, 0, 0, 0);
        for (var x = 0; x < white.Length; x++)
        {
            if (x >= BattleAnalysisPanelFinder.AlwaysFree && NumberIsAt(pixels, x + BattleAnalysisPanelFinder.OutlineReach))
            {
                break;
            }
            for (var bit = 0; bit <= BattleAnalysisPanelFinder.Label.Length; bit++)
            {
                if ((compared[x] >> bit & 1) == 0)
                {
                    continue;
                }
                var level = pixels.Level(x, bit - 1);
                if (level < 0)
                {
                    return double.MaxValue;
                }
                if ((white[x] >> bit & 1) != 0)
                {
                    sum += Math.Max(0, LabelWhite - level);
                    whiteSum += level;
                    whites++;
                }
                else
                {
                    sum += Math.Max(0, level - LabelDark);
                    darkSum += level;
                    darks++;
                }
            }
            if (sum > most * white.Length * (BattleAnalysisPanelFinder.Label.Length + 1)
                || (x == FirstLetter && (whites == 0 || darks == 0 || whiteSum / whites - darkSum / darks < LabelContrast)))
            {
                return double.MaxValue;
            }
        }
        // A bright patch of the scene has the white, but not the dark around it.
        return whiteSum / whites - darkSum / darks < LabelContrast ? double.MaxValue : sum / (whites + darks);
    }

    // Two pixels, as a single one can be the compression's.
    private static bool NumberIsAt(Pixels pixels, int x)
    {
        var solid = 0;
        for (var y = 0; y < Rows; y++)
        {
            solid += pixels.Yellow(x, BattleAnalysisTextReader.TotalTop + y) >= 195 ? 1 : 0;
        }
        return solid >= 2;
    }

    // Something over the label may hide the number's first digits too.
    private static bool IsFreeUpTo(CapturedFrame frame, PanelOrigin origin, int scale, int numberLeft)
    {
        var pixels = new Pixels(frame, origin, scale);
        var (seen, missing) = (0, 0);
        for (var y = 0; y < BattleAnalysisPanelFinder.LabelRest.Length; y++)
        {
            var row = BattleAnalysisPanelFinder.LabelRest[y];
            for (var i = 0; i < row.Length && BattleAnalysisPanelFinder.White.Length + i < numberLeft - BattleAnalysisPanelFinder.OutlineReach; i++)
            {
                if (row[i] == '#')
                {
                    seen++;
                    missing += pixels.Level(BattleAnalysisPanelFinder.White.Length + i, y) < 200 ? 1 : 0;
                }
            }
        }
        return missing <= seen / 10;
    }

    // How bright each pixel of a line of text is, and at most is where no digit is solid, as shares of the digits' own
    // brightness. That is 218 or 231, by how the video keeps its colours.
    private static void Fill(CapturedFrame frame, PanelOrigin origin, int scale, int top, Span<float> cells, Span<float> soft)
    {
        const int Brightest = 12; // the least number of solid pixels of a line: a lone 0 has more
        var pixels = new Pixels(frame, origin, scale);
        Span<float> brightest = stackalloc float[Brightest];
        brightest.Clear();
        for (var x = 0; x < Columns; x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                var level = cells[x * Rows + y] = Math.Max(0, pixels.Level(x, top + y));
                if (x >= LabelColumns && level > brightest[0])
                {
                    brightest[0] = level;
                    brightest.Sort();
                }
            }
        }
        var full = 0f;
        foreach (var level in brightest)
        {
            full += level / Brightest;
        }
        full = Math.Clamp(full, 205, 240);
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] /= full;
            var (x, y) = (i / Rows, i % Rows);
            var behind = top == BattleAnalysisTextReader.TotalTop && x < LabelBehind[y].Length && LabelBehind[y][x] != '.' ? (LabelBehind[y][x] - '0') * 255 / 9f : 0;
            soft[i] = Math.Max(SoftUpTo, (behind / full) + LabelNoise);
        }
    }

    private static long? ReadTotal(Line line, out int left)
    {
        var hasK = GlyphError(line, BattleAnalysisGlyphs.K, BattleAnalysisTextReader.KLeft) <= MostError;
        left = hasK ? BattleAnalysisTextReader.KLeft : BattleAnalysisTextReader.PlainRight + 2;
        if (Stray(line, BattleAnalysisTextReader.PlainRight + 1, Columns) > MostStray)
        {
            return null;
        }
        long value = 0, place = 1;
        var (digits, digit) = (0, 0);
        while (digits == 0 || Stray(line, 0, left) > MostStray)
        {
            if (digits == BattleAnalysisTextReader.MaxDigits
                || (digits > 0 && digits % 3 == 0 && !Take(line, BattleAnalysisGlyphs.Comma, ref left))
                || !TakeDigit(line, ref left, out digit))
            {
                return null;
            }
            value += digit * place;
            place *= 10;
            digits++;
        }
        if (digit == 0 && (digits > 1 || hasK))
        {
            return null; // only the lone 0 starts with a 0: the number's start is hidden
        }
        if (!StartsAt(line, left))
        {
            return null;
        }
        return !hasK ? value : value <= long.MaxValue / 1000 ? value * 1000 : null;
    }

    // Its last digit ends in one of a few columns: each place looks at as many as may lie between two characters.
    private static TimeSpan? ReadDuration(Line line) =>
        ReadDuration(line, BattleAnalysisTextReader.DurationRightMax + 2) ?? ReadDuration(line, BattleAnalysisTextReader.DurationRightMin + 2);

    // Always hh:mm:ss.
    private static TimeSpan? ReadDuration(Line line, int left)
    {
        if (Stray(line, left, Columns) > MostStray)
        {
            return null;
        }
        if (!TakeTwoDigits(line, ref left, out var seconds) || !Take(line, BattleAnalysisGlyphs.Colon, ref left)
            || !TakeTwoDigits(line, ref left, out var minutes) || !Take(line, BattleAnalysisGlyphs.Colon, ref left)
            || !TakeTwoDigits(line, ref left, out var hours) || seconds > 59 || minutes > 59)
        {
            return null;
        }
        // Nothing more in reach on the left. Further off is the row's own label.
        return Stray(line, Math.Max(0, left - 1 - BattleAnalysisTextReader.MaxGap), left) > MostStray ? null : new TimeSpan(hours, minutes, seconds);
    }

    private static bool TakeTwoDigits(Line line, ref int left, out int value)
    {
        value = 0;
        if (!TakeDigit(line, ref left, out var ones) || !TakeDigit(line, ref left, out var tens))
        {
            return false;
        }
        value = tens * 10 + ones;
        return true;
    }

    // The digit left of the character that starts at left, which moves to the digit's own start.
    private static bool TakeDigit(Line line, ref int left, out int digit)
    {
        var (best, next, start) = (double.MaxValue, double.MaxValue, 0);
        digit = 0;
        for (var candidate = 0; candidate < BattleAnalysisGlyphs.Digits.Length; candidate++)
        {
            var (error, at) = BestPlace(line, BattleAnalysisGlyphs.Digits[candidate], left);
            if (error < best)
            {
                (next, best, start, digit) = (best, error, at, candidate);
            }
            else
            {
                next = Math.Min(next, error);
            }
        }
        if (best > MostError || next - best < LeastLead || next < best * LeastLeadShare)
        {
            return false;
        }
        left = start;
        return true;
    }

    private static bool Take(Line line, BattleAnalysisGlyph glyph, ref int left)
    {
        var (error, start) = BestPlace(line, glyph, left);
        if (error > MostError)
        {
            return false;
        }
        left = start;
        return true;
    }

    // Where the character fits best, with 1 to MaxGap empty columns between it and the next.
    private static (double Error, int Start) BestPlace(Line line, BattleAnalysisGlyph glyph, int left)
    {
        var best = (Error: double.MaxValue, Start: 0);
        for (var gap = 1; gap <= BattleAnalysisTextReader.MaxGap; gap++)
        {
            var start = left - gap - glyph.Width;
            if (start < 1)
            {
                break;
            }
            var error = GlyphError(line, glyph, start) + Stray(line, left - gap, left);
            if (error < best.Error)
            {
                best = (error, start);
            }
        }
        return best;
    }

    // The column left of the character must be empty too, or a 1 is found inside other digits.
    private static double GlyphError(Line line, BattleAnalysisGlyph glyph, int start)
    {
        var error = Stray(line, start - 1, start);
        for (var x = 0; x < glyph.Width; x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                var at = ((start + x) * Rows) + y;
                var level = line.Cells[at];
                error += (glyph.Columns[x] >> y & 1) != 0 ? Math.Max(0, SolidFrom - level) : Math.Max(0, level - line.Soft[at]);
            }
        }
        return error;
    }

    // Compression can blur a thin first digit until nothing of it is solid any more. The panel is darker than what is left of it.
    private static bool StartsAt(Line line, int left)
    {
        double bright = 0;
        for (var at = Math.Max(0, left - DigitReach) * Rows; at < Math.Max(0, left - 1) * Rows; at++)
        {
            bright += Math.Max(0, line.Cells[at] - (line.Soft[at] > SoftUpTo ? line.Soft[at] : PanelUpTo));
        }
        return bright <= MostStray;
    }

    // How much solid yellow there is in columns that should hold none.
    private static double Stray(Line line, int from, int to)
    {
        double error = 0;
        for (var at = from * Rows; at < to * Rows; at++)
        {
            error += Math.Max(0, line.Cells[at] - line.Soft[at]);
        }
        return error;
    }

    /// <summary>A line of text, column by column: how bright each pixel is and how bright one that isn't solid can be.</summary>
    private readonly ref struct Line(ReadOnlySpan<float> cells, ReadOnlySpan<float> soft)
    {
        public readonly ReadOnlySpan<float> Cells = cells;
        public readonly ReadOnlySpan<float> Soft = soft;
    }

    /// <summary>The panel's pixels at UI scale 1, from the top left of the label's T.</summary>
    private readonly ref struct Pixels(CapturedFrame frame, PanelOrigin origin, int scale)
    {
        private readonly ReadOnlySpan<byte> _luma = frame.Luma.Span;
        private readonly ReadOnlySpan<byte> _bgra = frame.Pixels.Span;
        private readonly int _width = frame.Width;
        private readonly int _height = frame.Height;
        private readonly int _stride = frame.Stride;
        private readonly int _x = origin.X;
        private readonly int _y = origin.Y;
        private readonly int _scale = scale;

        /// <summary>The brightness, or -1 outside the frame.</summary>
        public int Level(int x, int y)
        {
            var (px, py) = (_x + x * _scale, _y + y * _scale);
            return px < 0 || py < 0 || px + _scale > _width || py + _scale > _height ? -1 : VideoLuma.Block(_luma, _width, px, py, _scale);
        }

        /// <summary>The brightness of a yellow pixel; towards 0 the less yellow it is.</summary>
        public float Yellow(int x, int y)
        {
            var level = Level(x, y);
            if (level < 0)
            {
                return 0;
            }
            var blue = _bgra[(_y + y * _scale + _scale / 2) * _stride + (_x + x * _scale + _scale / 2) * CapturedFrame.BytesPerPixel];
            return level * Math.Clamp((level - blue - YellowFrom) / (float)(YellowFull - YellowFrom), 0, 1);
        }
    }
}
