using System.Collections.Concurrent;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// Reads the countdown on an icon in one <see cref="CountdownLayout"/> (<see cref="IconNumberReader"/> reads it in whichever
/// the player chose); unless told otherwise, the large yellow one (<c>1:56</c>, <c>35</c>, or all seconds such as
/// <c>116</c>) at a known icon position. Glyph shapes come from <see cref="CountdownGlyphs"/>, scaled to
/// the icon the way the game scales its interface, and matched against how yellow each pixel is, so the
/// small white number in an icon's corner (minutes) is invisible to it. Anything that doesn't read as a
/// whole, centred countdown gives null.
/// </summary>
/// <remarks>Keeps the last pixels and result, so use one instance per watched icon; not thread-safe.</remarks>
public sealed class CountdownReader
{
    /// <summary>Lowest match score (normalized cross-correlation) a glyph is accepted at.</summary>
    private const float MinScore = 0.78f;

    /// <summary>
    /// The same for the white minutes, as icon art is often white: high on a skill, which would count as cooling. On a buff they
    /// only help to find the icon.
    /// </summary>
    private const float MinMinutesScore = 0.88f;
    private const float MinBuffMinutesScore = 0.78f;

    /// <summary>
    /// The same for the corner numbers: the skill's art touches them, and their colour, checked row by row, already keeps
    /// most of it out. At 0.78, 4-9 % of the frames at 1440p "Default Ratio" didn't read.
    /// </summary>
    private const float MinCornerScore = 0.70f;

    private static float MinScoreOf(CountdownLayout layout) => layout.Ink switch
    {
        CountdownInk.White => layout.RightAligned ? MinMinutesScore : MinBuffMinutesScore,
        CountdownInk.YellowToRed => MinCornerScore,
        _ => MinScore,
    };

    /// <summary>From this score up, a shape next to a number in a corner may be a digit that couldn't be read.</summary>
    private const float UnreadScore = 0.5f;

    /// <summary>
    /// The same beside a single coloured digit, which is a time worth a warning: at 0.6 a 4:17 was read as 4 on an orange icon
    /// (1440p "Default Ratio").
    /// </summary>
    private const float UnreadScoreBesideOne = 0.45f;

    /// <summary>The same for the white minutes, where a digit short does no harm and white art is common.</summary>
    private const float UnreadScoreMinutes = 0.6f;

    /// <summary>
    /// Lowest mean yellowness of a glyph's fill, so a faint shape can't pass for a digit. Far below what a
    /// captured frame shows (about 0.9) so that a compressed image, which washes the colour out, reads too.
    /// </summary>
    private const float MinFill = 0.30f;

    /// <summary>
    /// How far (in 1x pixels) the number's middle may be from the icon's. The game centres it to within a
    /// pixel; a missing digit moves it by at least 2.5.
    /// </summary>
    private const float CentreTolerance = 2.25f;

    /// <summary>
    /// Yellowness from which a pixel counts as part of a digit when deciding whether the number may have changed. The
    /// digits' fill reads about 0.9; what moves behind or around them (a cooldown's dimming, the game world behind a
    /// buff icon) rarely gets this yellow, so those frames reuse the last result instead of searching again.
    /// </summary>
    private const float DigitLevel = 0.5f;

    private static readonly ConcurrentDictionary<(int Size, IReadOnlyList<(char, string[])> Font), ScaledGlyphs> Cache = new();

    /// <summary>How many pixels past each side of an icon of this size <see cref="Read"/> looks.</summary>
    internal static int SideReach(int iconSize) => (int)Math.Ceiling(2 * (iconSize / (float)CountdownGlyphs.BaseIconSize));

    /// <summary>From this icon scale up, the digits are searched for on the map shrunk to 1x (<see cref="Reduce"/>).</summary>
    private const float MinReducedScale = 1.75f;

    private float[] _map = [];
    private float[] _small = [];
    private float[] _rows = [];
    private int _smallWidth;
    private int _smallHeight;
    private bool[] _digits = [];
    private bool[] _previousDigits = [];
    private (int Size, int Width, int Height) _previousShape;
    private CountdownLayout? _previousLayout;
    private TimeSpan? _result;

    // How much redder than blue the dimmed art behind a corner number still is; the digits' fill is 185 and more.
    private const float WarmArt = 70;

    // The same for the green and blue behind the white minutes, whose fill has 204 and more of both.
    private const float PaleArt = 145;

    // In a video: the brightness of the digits' outline and of their fill, and how yellow any pixel of a digit still is at least.
    private const float VideoOutline = 30;
    private const float VideoFill = 210;
    private const float VideoYellow = 70;

    /// <summary>How many times the digits were searched for (frames whose digit pixels changed). For tests.</summary>
    internal int Searches { get; private set; }

    /// <summary>Reads the countdown of the icon whose top-left corner is at (<paramref name="iconX"/>, <paramref name="iconY"/>).</summary>
    /// <param name="luma">The brightness of a video's frame (<see cref="Core.Detection.CapturedFrame.Luma"/>), else empty.</param>
    public TimeSpan? Read(
        ReadOnlySpan<byte> bgra, int stride, int frameWidth, int frameHeight, int iconX, int iconY, int iconSize,
        CountdownLayout? layout = null, ReadOnlySpan<byte> luma = default)
    {
        layout ??= CountdownLayout.Centered;
        var digitsTop = layout.DigitsTop;
        var font = layout.Font;
        var glyphs = Cache.GetOrAdd((iconSize, font), key => new ScaledGlyphs(key.Size, key.Font));
        var scale = glyphs.Scale;

        // The rows the text and its outline can be in (a calibrated box may be 2 px off at 1x), one icon wide.
        // Shrinking drops the part cells at the map's edges, so a shrunk map gets one more 1x row above and below (still
        // inside the icon).
        var margin = SideReach(iconSize);
        var reduced = scale >= MinReducedScale;
        var pad = reduced ? (int)MathF.Ceiling(scale) : 0;
        var left = Math.Max(0, iconX - margin);
        var top = Math.Max(layout.InsideIcon ? Math.Max(0, iconY) : 0, iconY + (int)Math.Floor((digitsTop - 3) * scale) - pad);
        var right = Math.Min(frameWidth, iconX + iconSize + margin);
        var bottom = Math.Min(
            layout.InsideIcon ? Math.Min(frameHeight, iconY + iconSize) : frameHeight,
            iconY + (int)Math.Ceiling((digitsTop + layout.DigitHeight + 3) * scale) + pad);
        var width = right - left;
        var height = bottom - top;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        if (_map.Length != width * height)
        {
            _map = new float[width * height];
            _digits = new bool[width * height];
            _previousDigits = new bool[width * height];
            _previousShape = default;
        }
        LoadInk(layout.Ink, (top - iconY) / scale - digitsTop, scale, bgra, stride, luma, frameWidth, left, top, width, height, _map, _digits);

        // The number changes once a second: on most frames its yellow pixels are the same as on the last one, even
        // while other pixels change (a cooldown's dimming moves on every frame). The search is the expensive part
        // (about 11 ms at a 60 px icon), so it runs only when the digit pixels changed.
        if (_previousShape == (iconSize, width, height) && _previousLayout == layout && _digits.AsSpan().SequenceEqual(_previousDigits))
        {
            return _result;
        }
        _digits.CopyTo(_previousDigits, 0);
        _previousShape = (iconSize, width, height);
        _previousLayout = layout;
        Searches++;
        if (reduced)
        {
            // Large icons: the search is done on the map shrunk to the 1x art (32 px icon), along the icon's own pixel
            // grid, where it costs about what it does at 32 px. Measured on the golden screenshots (Release), one search fell
            // from 4-7 ms to under 1 ms at 64 px and from 16-24 ms to under 1 ms at 60 px; every countdown there reads the same.
            var small = Reduce(width, height, iconX - left, iconY - top, scale);
            _result = Search(
                Cache.GetOrAdd((CountdownGlyphs.BaseIconSize, font), key => new ScaledGlyphs(key.Size, key.Font)), _small, small.Width, small.Height,
                small.IconCentre, layout);
            return _result;
        }
        _result = Search(glyphs, _map, width, height, iconX - left + iconSize / 2f, layout);
        return _result;
    }

    /// <summary>How many characters were found last, whether or not they made a number.</summary>
    internal int Found { get; private set; }

    private TimeSpan? Search(ScaledGlyphs glyphs, float[] map, int width, int height, float iconCentre, CountdownLayout layout)
    {
        var (chain, top, phaseY) = Find(glyphs, map, width, height, MinScoreOf(layout));
        var read = Parse(chain, iconCentre, glyphs.Scale, layout);
        if (read is not null && GoesOn(glyphs, map, width, height, chain, top, phaseY, layout))
        {
            read = null;
        }
        Found = chain.Count;
        return read;
    }

    /// <summary>
    /// A number that is centred can't lose a digit unnoticed, but one in a corner can, at its open end: <c>1:35</c> would
    /// pass for <c>35</c>. True if something much like a digit is where the next one would be.
    /// </summary>
    private static bool GoesOn(
        ScaledGlyphs glyphs, float[] map, int width, int height, List<Hit> chain, int top, int phaseY, CountdownLayout layout)
    {
        if (!layout.InsideIcon)
        {
            return false;
        }
        var unread = layout.IsMinutes ? UnreadScoreMinutes : chain.Count == 1 ? UnreadScoreBesideOne : UnreadScore;
        foreach (var glyph in glyphs.All)
        {
            foreach (var shape in glyph.Shapes)
            {
                if (shape.PhaseY != phaseY || top + shape.Height > height)
                {
                    continue;
                }
                for (var x = 0; x + shape.Width <= width; x++)
                {
                    var left = x + shape.InkLeft;
                    var gap = layout.RightAligned ? chain[0].Left - left - glyph.InkWidth : left - chain[^1].Right;
                    if (gap >= 0.5f * glyphs.Scale && gap <= layout.MaxGap * glyphs.Scale
                        && shape.Score(map, width, x, top, MinFill) >= unread)
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Shrinks <see cref="_map"/> by <paramref name="scale"/> into <see cref="_small"/> (area average) along the icon's 1x
    /// pixel grid. The box may be a few pixels off the icon, so the grid is tried at each whole-pixel offset and the
    /// sharpest result kept: off the grid, every 1x pixel is spread over two cells and the sum of squares drops.
    /// </summary>
    private (int Width, int Height, float IconCentre) Reduce(int width, int height, int iconX, int iconY, float scale)
    {
        var steps = (int)MathF.Ceiling(scale - 0.01f);
        var baseX = iconX - MathF.Floor(iconX / scale) * scale;
        var baseY = iconY - MathF.Floor(iconY / scale) * scale;
        var best = (Energy: -1d, X: 0f, Y: 0f);
        for (var dy = 0; dy < steps; dy++)
        {
            for (var dx = 0; dx < steps; dx++)
            {
                var originX = (baseX + dx) % scale;
                var originY = (baseY + dy) % scale;
                var energy = ReduceAt(width, height, originX, originY, scale);
                if (energy > best.Energy)
                {
                    best = (energy, originX, originY);
                }
            }
        }
        ReduceAt(width, height, best.X, best.Y, scale);
        return (_smallWidth, _smallHeight, (iconX + scale * CountdownGlyphs.BaseIconSize / 2f - best.X) / scale);
    }

    /// <summary>Area-average shrink with cell corners at (<paramref name="originX"/> + i * scale, ...); returns the sum of squares.</summary>
    private double ReduceAt(int width, int height, float originX, float originY, float scale)
    {
        _smallWidth = (int)((width - originX) / scale);
        _smallHeight = (int)((height - originY) / scale);
        if (_small.Length < _smallWidth * _smallHeight)
        {
            _small = new float[_smallWidth * _smallHeight];
        }
        if (_rows.Length < _smallHeight * width)
        {
            _rows = new float[_smallHeight * width];
        }

        // Rows first (each small row is a weighted sum of map rows), then columns.
        var area = 1f / scale;
        _rows.AsSpan(0, _smallHeight * width).Clear();
        for (var y = 0; y < _smallHeight; y++)
        {
            var from = originY + y * scale;
            var to = from + scale;
            var target = _rows.AsSpan(y * width, width);
            for (var row = (int)from; row < to && row < height; row++)
            {
                var weight = (Math.Min(to, row + 1) - Math.Max(from, row)) * area;
                var source = _map.AsSpan(row * width, width);
                for (var x = 0; x < width; x++)
                {
                    target[x] += weight * source[x];
                }
            }
        }
        var energy = 0d;
        for (var x = 0; x < _smallWidth; x++)
        {
            var from = originX + x * scale;
            var to = from + scale;
            for (var y = 0; y < _smallHeight; y++)
            {
                var source = _rows.AsSpan(y * width, width);
                var value = 0f;
                for (var column = (int)from; column < to && column < width; column++)
                {
                    value += (Math.Min(to, column + 1) - Math.Max(from, column)) * area * source[column];
                }
                _small[y * _smallWidth + x] = value;
                energy += value * value;
            }
        }
        return energy;
    }

    /// <summary>0 for anything that isn't the ink's colour, up to 1 for the digits' fill colour.</summary>
    private static void LoadInk(
        CountdownInk ink, float fromDigitsTop, float scale, ReadOnlySpan<byte> bgra, int stride, ReadOnlySpan<byte> luma, int frameWidth, int x0, int y0, int width, int height, Span<float> map, Span<bool> digits)
    {
        for (var y = 0; y < height; y++)
        {
            var row = bgra.Slice((y0 + y) * stride + x0 * 4, width * 4);
            var share = ShareIn(ink == CountdownInk.White ? RedByRow : GreenByRow, fromDigitsTop + (y + 0.5f) / scale);
            for (var x = 0; x < width; x++)
            {
                var i = x * 4;
                if (ink != CountdownInk.Yellow)
                {
                    // From yellow to red, red stays far above blue; in white to light blue, green and blue both stay high.
                    var colour = ink == CountdownInk.White
                        ? (Math.Min(row[i], row[i + 1]) - PaleArt) / 60f * OfThisRow(row[i + 2], row[i], share, 0.27f)
                        : (row[i + 2] - row[i] - WarmArt) / 130f * OfThisRow(row[i + 1], row[i + 2], share, 0.4f);
                    map[y * width + x] = Math.Clamp(colour, 0f, 1f);
                    digits[y * width + x] = colour >= DigitLevel;
                    continue;
                }
                var yellow = Math.Min(row[i + 1], row[i + 2]) - row[i];
                var value = Math.Clamp(yellow / 235f, 0f, 1f);
                if (!luma.IsEmpty)
                {
                    // A video smears the digits' yellow into their dark outline; how bright it is still tells the two apart.
                    var bright = luma[((y0 + y) * frameWidth) + x0 + x];
                    value = Math.Clamp((bright - VideoOutline) / (VideoFill - VideoOutline), 0f, 1f) * Math.Clamp(yellow / VideoYellow, 0f, 1f);
                }
                map[y * width + x] = value;
                digits[y * width + x] = value >= DigitLevel;
            }
        }
    }

    // How green a corner number is for its red, from its top row of pixels to its bottom one (ffdd44 down to dd1100).
    private static readonly float[] GreenByRow = [0.87f, 0.80f, 0.76f, 0.70f, 0.64f, 0.57f, 0.43f, 0.29f, 0.08f];

    // How red the white minutes are for their blue (ffffff down to 99ccff).
    private static readonly float[] RedByRow = [1f, 1f, 1f, 1f, 0.95f, 0.87f, 0.73f, 0.67f, 0.60f];

    private static float ShareIn(float[] byRow, float digitRow) => byRow[Math.Clamp((int)MathF.Floor(digitRow), 0, byRow.Length - 1)];

    /// <summary>1 for the colour a digit has in this row (a row off still passes), 0 for another, such as red art beside its yellow top.</summary>
    private static float OfThisRow(byte part, byte whole, float share, float farthest) =>
        Math.Clamp((farthest - Math.Abs(part / (float)Math.Max((byte)1, whole) - share)) / 0.15f, 0f, 1f);

    /// <summary>The best row of glyphs: all on one baseline, not overlapping.</summary>
    private static (List<Hit> Chain, int Top, int PhaseY) Find(ScaledGlyphs glyphs, float[] map, int width, int height, float minScore)
    {
        var best = (Chain: new List<Hit>(), Top: 0, PhaseY: 0);
        var bestGain = 0f;
        var hits = new List<Hit>();
        for (var top = 0; top + glyphs.MinHeight <= height; top++)
        {
            for (var phaseY = 0; phaseY < glyphs.Phases; phaseY++)
            {
                hits.Clear();
                foreach (var glyph in glyphs.All)
                {
                    foreach (var shape in glyph.Shapes)
                    {
                        if (shape.PhaseY != phaseY || top + shape.Height > height)
                        {
                            continue;
                        }
                        for (var x = 0; x + shape.Width <= width; x++)
                        {
                            var score = shape.Score(map, width, x, top, MinFill);
                            if (score >= minScore)
                            {
                                var inkLeft = x + shape.InkLeft;
                                var inkRight = inkLeft + glyph.InkWidth;
                                hits.Add(new Hit(glyph.Character, inkLeft, inkRight, score, (score - minScore + 0.02f) * glyph.Columns));
                            }
                        }
                    }
                }
                if (hits.Count == 0)
                {
                    continue;
                }
                var (chain, gain) = BestChain(hits, glyphs.Scale);
                if (gain > bestGain)
                {
                    best = (chain, top, phaseY);
                    bestGain = gain;
                }
            }
        }
        return best;
    }

    /// <summary>The non-overlapping hits with the largest total gain, left to right.</summary>
    private static (List<Hit> Chain, float Gain) BestChain(List<Hit> hits, float scale)
    {
        hits.Sort((a, b) => a.Right.CompareTo(b.Right));
        Span<float> total = hits.Count <= 512 ? stackalloc float[hits.Count] : new float[hits.Count];
        Span<int> previous = hits.Count <= 512 ? stackalloc int[hits.Count] : new int[hits.Count];
        var bestAt = 0;
        for (var i = 0; i < hits.Count; i++)
        {
            total[i] = hits[i].Gain;
            previous[i] = -1;
            for (var j = 0; j < i; j++)
            {
                // Glyphs never touch: there is at least a pixel of outline (at 1x) between them.
                if (hits[j].Right <= hits[i].Left - 0.5f * scale && total[j] + hits[i].Gain > total[i])
                {
                    total[i] = total[j] + hits[i].Gain;
                    previous[i] = j;
                }
            }
            if (total[i] > total[bestAt])
            {
                bestAt = i;
            }
        }

        var chain = new List<Hit>();
        for (var i = bestAt; i >= 0; i = previous[i])
        {
            chain.Add(hits[i]);
        }
        chain.Reverse();
        return (chain, total[bestAt]);
    }

    /// <summary>
    /// The time the glyphs spell, or null unless they are <c>m:ss</c> or whole seconds, evenly spaced and
    /// centred on the icon (so a number with an unreadable digit isn't read as a shorter one).
    /// </summary>
    private static TimeSpan? Parse(List<Hit> chain, float iconCentre, float scale, CountdownLayout layout)
    {
        if (chain.Count is 0 or > 5)
        {
            return null;
        }
        if (layout.RightAligned)
        {
            var expected = iconCentre + (16 - CountdownLayout.RightInset) * scale;
            if (Math.Abs(chain[^1].Right - expected) > CentreTolerance * scale)
            {
                return null;
            }
        }
        else if (layout.LeftAligned)
        {
            // The first digit starts near the icon's left edge, on a buff right at it (the icon's centre is 16 of its 32 1x pixels from it).
            var expected = iconCentre - 16 * scale + (layout.InsideIcon ? 0f : CountdownLayout.LeftInset) * scale;
            if (Math.Abs(chain[0].Left - expected) > CountdownLayout.LeftTolerance * scale)
            {
                return null;
            }
        }
        else if (Math.Abs((chain[0].Left + chain[^1].Right) / 2 - iconCentre) > CentreTolerance * scale)
        {
            return null;
        }

        Span<char> text = stackalloc char[chain.Count];
        for (var i = 0; i < chain.Count; i++)
        {
            if (i > 0 && chain[i].Left - chain[i - 1].Right > layout.MaxGap * scale)
            {
                return null;
            }
            text[i] = chain[i].Character;
        }

        if (layout.InsideIcon && text.Length > 1 && text[0] == '0')
        {
            return null; // the end of a longer one: 1:08
        }

        var colon = text.IndexOf(':');
        if (layout.IsMinutes)
        {
            return text.Length <= 2 && int.TryParse(text, out var whole) && whole > 0 ? TimeSpan.FromMinutes(whole) : null;
        }
        if (colon < 0)
        {
            return text.Length <= 3 && int.TryParse(text, out var seconds) ? TimeSpan.FromSeconds(seconds) : null;
        }
        if (colon is < 1 or > 2 || text.Length - colon != 3
            || !int.TryParse(text[..colon], out var minutes)
            || !int.TryParse(text[(colon + 1)..], out var rest)
            || rest > 59)
        {
            return null;
        }
        return new TimeSpan(0, minutes, rest);
    }

    /// <summary>A glyph found in the search area; <see cref="Left"/> and <see cref="Right"/> bound its fill.</summary>
    private readonly record struct Hit(char Character, float Left, float Right, float Score, float Gain);

    /// <summary>Every glyph resampled for one icon size.</summary>
    private sealed class ScaledGlyphs
    {
        public ScaledGlyphs(int iconSize, IReadOnlyList<(char Character, string[] Rows)> font)
        {
            Scale = iconSize / (float)CountdownGlyphs.BaseIconSize;

            // At a whole multiple the game doubles pixels; in between it blurs them, differently depending
            // on where the glyph falls between screen pixels.
            var whole = Math.Abs(Scale - MathF.Round(Scale)) < 0.01f;
            Phases = whole ? 1 : 2;
            All = [.. font.Select(g => new ScaledGlyph(g.Character, g.Rows, Scale, Phases, whole))];
            MinHeight = All.SelectMany(g => g.Shapes).Min(s => s.Height);
        }

        public float Scale { get; }

        public int Phases { get; }

        public int MinHeight { get; }

        public ScaledGlyph[] All { get; }
    }

    private sealed class ScaledGlyph
    {
        public ScaledGlyph(char character, string[] rows, float scale, int phases, bool whole)
        {
            Character = character;
            var columns = rows[0].Length;
            Columns = columns + 2;
            InkWidth = columns * scale;

            // One empty cell around the glyph: the outline, which must not be yellow.
            var cells = new float[Columns, rows.Length + 2];
            for (var y = 0; y < rows.Length; y++)
            {
                for (var x = 0; x < columns; x++)
                {
                    cells[x + 1, y + 1] = rows[y][x] == '.' ? 0f : (rows[y][x] - '0') / 9f;
                }
            }

            Shapes = new Shape[phases * phases];
            for (var py = 0; py < phases; py++)
            {
                for (var px = 0; px < phases; px++)
                {
                    Shapes[py * phases + px] = new Shape(cells, scale, px / (float)phases, py / (float)phases, py, whole);
                }
            }
        }

        public char Character { get; }

        /// <summary>Width in 1x cells including the outline.</summary>
        public int Columns { get; }

        /// <summary>Width of the fill in screen pixels.</summary>
        public float InkWidth { get; }

        public Shape[] Shapes { get; }
    }

    /// <summary>One glyph as screen pixels, starting a fraction of a pixel right of and below its window's corner.</summary>
    private sealed class Shape
    {
        private readonly float[] _zeroMean;
        private readonly int[] _fill;
        private readonly double _norm;

        public Shape(float[,] cells, float scale, float offsetX, float offsetY, int phaseY, bool whole)
        {
            var columns = cells.GetLength(0);
            var rows = cells.GetLength(1);
            Width = (int)MathF.Ceiling(columns * scale + offsetX - 0.01f);
            Height = (int)MathF.Ceiling(rows * scale + offsetY - 0.01f);
            PhaseY = phaseY;
            InkLeft = offsetX + scale;

            var values = new float[Width * Height];
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    var u = (x + 0.5f - offsetX) / scale;
                    var v = (y + 0.5f - offsetY) / scale;
                    values[y * Width + x] = whole
                        ? Cell(cells, (int)MathF.Floor(u), (int)MathF.Floor(v))
                        : Bilinear(cells, u - 0.5f, v - 0.5f);
                }
            }

            _fill = [.. Enumerable.Range(0, values.Length).Where(i => values[i] >= 0.5f)];
            var mean = values.Average();
            _zeroMean = [.. values.Select(value => value - mean)];
            _norm = _zeroMean.Sum(value => (double)value * value);
        }

        public int Width { get; }

        public int Height { get; }

        public int PhaseY { get; }

        /// <summary>Where the fill starts, from the window's left edge.</summary>
        public float InkLeft { get; }

        /// <summary>Match score of this shape at (x, y) of the map; 0 if the fill isn't yellow enough there.</summary>
        public float Score(float[] map, int mapWidth, int x, int y, float minFill)
        {
            var origin = y * mapWidth + x;
            var fill = 0f;
            foreach (var i in _fill)
            {
                fill += map[origin + i / Width * mapWidth + i % Width];
            }
            if (fill < minFill * _fill.Length)
            {
                return 0f;
            }

            double sum = 0, squares = 0, dot = 0;
            for (var row = 0; row < Height; row++)
            {
                var source = map.AsSpan(origin + row * mapWidth, Width);
                var target = _zeroMean.AsSpan(row * Width, Width);
                for (var column = 0; column < source.Length; column++)
                {
                    double value = source[column];
                    sum += value;
                    squares += value * value;
                    dot += value * target[column];
                }
            }
            var variance = squares - sum * sum / (Width * Height);
            return variance < 1e-6 ? 0f : (float)(dot / Math.Sqrt(variance * _norm));
        }

        private static float Cell(float[,] cells, int x, int y) =>
            x >= 0 && y >= 0 && x < cells.GetLength(0) && y < cells.GetLength(1) ? cells[x, y] : 0f;

        private static float Bilinear(float[,] cells, float u, float v)
        {
            var x = (int)MathF.Floor(u);
            var y = (int)MathF.Floor(v);
            var fx = u - x;
            var fy = v - y;
            return Cell(cells, x, y) * (1 - fx) * (1 - fy) + Cell(cells, x + 1, y) * fx * (1 - fy)
                + Cell(cells, x, y + 1) * (1 - fx) * fy + Cell(cells, x + 1, y + 1) * fx * fy;
        }
    }
}
