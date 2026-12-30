using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision;

/// <summary>
/// Gives back the pixels the game drew before it enlarged them. At the Default UI size above 768 lines the game draws a
/// picture 768 lines high and enlarges it with plain bilinear blending to a scale such as 1.41, which blurs its thin lines
/// and small text. Blending can be undone: with more pixels than were drawn, each drawn pixel follows from those around it.
/// So what reads the game's pixels at UI scale 1 can read these frames too. With "filter applied" the game blends only in a
/// strip one frame pixel wide between two drawn ones; each frame shows which of the two it is.
/// </summary>
/// <remarks>
/// Measured on lossless captures at 1920x1080, 1920x1200 and 2560x1440: the drawn picture has an even width, shares its
/// centre with the frame, and undoing the blending leaves only rounding. The filter's strip was measured at 1920x1080 and
/// 2560x1440 on the same scene with and without it. Not thread-safe, and the frame it returns is
/// overwritten by the next one: one for each detector.
/// </remarks>
internal sealed class EnlargedUi
{
    // Drawn pixels on each side that are solved for along with the one wanted.
    private const int Reach = 3;

    // Rows looked at to tell the filter, and how much better the other way must fit to change to it: on an even picture
    // both fit but for calculation errors, far below one level.
    private const int RowsCompared = 8;
    private const double ClearlyBetter = 0.9;
    private const double OneLevel = 1;

    private readonly int _width;
    private readonly int _height;
    private readonly (Axis Columns, Axis Rows) _plain;
    private readonly (Axis Columns, Axis Rows)? _filtered; // null: not enlarged by the game
    private Axis _columns; // the ones in use
    private Axis _rows;
    private readonly byte[] _pixels;
    private readonly float[] _line;
    private byte[]? _luma;
    private float[]? _lumaLine;

    public EnlargedUi(int clientWidth, int clientHeight, double scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientHeight);
        if (!(scale > 1) || scale > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The UI scale must be more than 1 and at most 8.");
        }
        _width = clientWidth;
        _height = clientHeight;
        Width = Math.Max(2, 2 * (int)Math.Round(clientWidth / scale / 2));
        Height = Math.Max(1, (int)Math.Round(clientHeight / scale));
        _plain = (Axis.OfGame(clientWidth, Width, scale, filtered: false), Axis.OfGame(clientHeight, Height, scale, filtered: false));
        _filtered = (Axis.OfGame(clientWidth, Width, scale, filtered: true), Axis.OfGame(clientHeight, Height, scale, filtered: true));
        (_columns, _rows) = _plain;
        _pixels = new byte[Width * Height * CapturedFrame.BytesPerPixel];
        _line = new float[clientWidth * CapturedFrame.BytesPerPixel];
    }

    /// <summary>For a picture that a recorder enlarged, not the game (<see cref="RecorderEnlargement"/>).</summary>
    /// <param name="columns">Where the drawn picture's columns are on the frame.</param>
    /// <param name="rows">The same for its rows.</param>
    public EnlargedUi(int frameWidth, int frameHeight, int drawnWidth, int drawnHeight, Placement columns, Placement rows)
    {
        (_width, _height, Width, Height) = (frameWidth, frameHeight, drawnWidth, drawnHeight);
        _plain = (new Axis(frameWidth, drawnWidth, columns, filtered: false), new Axis(frameHeight, drawnHeight, rows, filtered: false));
        (_columns, _rows) = _plain;
        _pixels = new byte[Width * Height * CapturedFrame.BytesPerPixel];
        _line = new float[frameWidth * CapturedFrame.BytesPerPixel];
    }

    /// <summary>Whether the game blends its pixels at this UI scale: it doesn't at whole ones.</summary>
    public static bool IsNeeded(double scale) => scale is > 1 and <= 8 && scale != Math.Floor(scale);

    /// <summary>The width of the picture the game drew.</summary>
    public int Width { get; }

    /// <summary>Its height.</summary>
    public int Height { get; }

    /// <summary>Whether the last frame was enlarged with the filter applied.</summary>
    public bool IsFiltered => _columns == _filtered?.Columns;

    /// <summary>The part of the frame that is read to give back <paramref name="drawn"/>, a part of the drawn picture.</summary>
    public ClientRect Needed(ClientRect drawn)
    {
        var (left, right) = _columns.Needed(drawn.X, drawn.X + drawn.Width);
        var (top, bottom) = _rows.Needed(drawn.Y, drawn.Y + drawn.Height);
        return new ClientRect(left, top, right - left, bottom - top);
    }

    /// <summary>Where a part of the drawn picture is on the frame.</summary>
    public ClientRect OnFrame(ClientRect drawn)
    {
        var left = Math.Clamp((int)Math.Floor(_columns.OnFrame(drawn.X)), 0, _width - 1);
        var top = Math.Clamp((int)Math.Floor(_rows.OnFrame(drawn.Y)), 0, _height - 1);
        var right = Math.Clamp((int)Math.Ceiling(_columns.OnFrame(drawn.X + drawn.Width)), left + 1, _width);
        var bottom = Math.Clamp((int)Math.Ceiling(_rows.OnFrame(drawn.Y + drawn.Height)), top + 1, _height);
        return new ClientRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// The drawn picture, of which only <paramref name="drawn"/> is filled in. The frame must be the size this was made for
    /// and hold valid pixels in <see cref="Needed"/>.
    /// </summary>
    public CapturedFrame Restore(CapturedFrame frame, ClientRect drawn)
    {
        const int Bytes = CapturedFrame.BytesPerPixel;
        var source = frame.Pixels.Span;
        if (_filtered is null)
        {
            RestoreLight(source, frame.Stride, drawn, frame.IsVideo);
            return new CapturedFrame(Width, Height, Width * Bytes, _pixels, frame.Timestamp, luma: frame.IsVideo ? _luma : default);
        }
        TellFilter(frame, drawn, _filtered.Value);
        var (left, right) = _columns.Needed(drawn.X, drawn.X + drawn.Width);
        for (var y = drawn.Y; y < drawn.Y + drawn.Height; y++)
        {
            Blend(source, frame.Stride, left * Bytes, right * Bytes, y, _line);
            var pixels = MemoryMarshal.Cast<float, Vector128<float>>(_line.AsSpan());
            for (var x = drawn.X; x < drawn.X + drawn.Width; x++)
            {
                var sum = Vector128.Create(0.5f); // rounds to the nearest
                var first = _columns.First[x];
                foreach (var weight in _columns.WeightsOf(x))
                {
                    sum += pixels[first++] * weight;
                }
                var level = Vector128.ConvertToInt32(Vector128.Min(Vector128.Max(sum, Vector128<float>.Zero), Vector128.Create(255f)));
                var i = ((y * Width) + x) * Bytes;
                _pixels[i] = (byte)level[0];
                _pixels[i + 1] = (byte)level[1];
                _pixels[i + 2] = (byte)level[2];
                _pixels[i + 3] = 255;
            }
        }
        if (frame.IsVideo)
        {
            RestoreLuma(frame.Luma.Span, drawn, left, right);
        }
        return new CapturedFrame(Width, Height, Width * Bytes, _pixels, frame.Timestamp, luma: frame.IsVideo ? _luma : default);
    }

    // Each row of the frame is enlarged sideways in the same way, so the right blend gives its pixels back.
    private void TellFilter(CapturedFrame frame, ClientRect drawn, (Axis Columns, Axis Rows) withFilter)
    {
        var (from, to) = _rows.Needed(drawn.Y, drawn.Y + drawn.Height);
        var (plain, filtered) = (0.0, 0.0);
        for (var i = 0; i < RowsCompared; i++)
        {
            var y = from + (((2 * i) + 1) * (to - from) / (2 * RowsCompared));
            var row = frame.IsVideo ? frame.Luma.Span[(y * _width)..] : frame.Pixels.Span[((y * frame.Stride) + 1)..]; // green
            var step = frame.IsVideo ? 1 : CapturedFrame.BytesPerPixel;
            plain += _plain.Columns.Misfit(row, step, drawn.X, drawn.X + drawn.Width);
            filtered += withFilter.Columns.Misfit(row, step, drawn.X, drawn.X + drawn.Width);
        }
        if (IsFiltered ? plain + OneLevel < filtered * ClearlyBetter : filtered + OneLevel < plain * ClearlyBetter)
        {
            (_columns, _rows) = IsFiltered ? _plain : withFilter;
        }
    }

    // A recorder blends light, not the levels that stand for it, and each colour by itself: so the brightness is worked out from
    // the colours given back. Blending it as if it were a colour makes the red between white strokes too bright to tell.
    private void RestoreLight(ReadOnlySpan<byte> source, int stride, ClientRect drawn, bool withLuma)
    {
        const int Bytes = CapturedFrame.BytesPerPixel;
        if (withLuma)
        {
            _luma ??= new byte[Width * Height];
        }
        var (left, right) = _columns.Needed(drawn.X, drawn.X + drawn.Width);
        var line = _line.AsSpan(0, (right - left) * Bytes);
        for (var y = drawn.Y; y < drawn.Y + drawn.Height; y++)
        {
            line.Clear();
            var row = _rows.First[y];
            foreach (var weight in _rows.WeightsOf(y))
            {
                var levels = source.Slice((row++ * stride) + (left * Bytes), line.Length);
                for (var i = 0; i < line.Length; i++)
                {
                    line[i] += Light.Of(levels[i]) * weight;
                }
            }
            for (var x = drawn.X; x < drawn.X + drawn.Width; x++)
            {
                var (blue, green, red) = (0f, 0f, 0f);
                var from = (_columns.First[x] - left) * Bytes;
                foreach (var weight in _columns.WeightsOf(x))
                {
                    blue += line[from] * weight;
                    green += line[from + 1] * weight;
                    red += line[from + 2] * weight;
                    from += Bytes;
                }
                (blue, green, red) = (Light.Level(blue), Light.Level(green), Light.Level(red));
                var at = ((y * Width) + x) * Bytes;
                _pixels[at] = (byte)(blue + 0.5f);
                _pixels[at + 1] = (byte)(green + 0.5f);
                _pixels[at + 2] = (byte)(red + 0.5f);
                _pixels[at + 3] = 255;
                if (withLuma)
                {
                    _luma![(y * Width) + x] = (byte)((0.0722f * blue) + (0.7152f * green) + (0.2126f * red) + 0.5f);
                }
            }
        }
    }

    private void RestoreLuma(ReadOnlySpan<byte> luma, ClientRect drawn, int left, int right)
    {
        _luma ??= new byte[Width * Height];
        _lumaLine ??= new float[_width];
        for (var y = drawn.Y; y < drawn.Y + drawn.Height; y++)
        {
            Blend(luma, _width, left, right, y, _lumaLine);
            for (var x = drawn.X; x < drawn.X + drawn.Width; x++)
            {
                var sum = 0.5f;
                var first = _columns.First[x];
                foreach (var weight in _columns.WeightsOf(x))
                {
                    sum += _lumaLine[first++] * weight;
                }
                _luma[(y * Width) + x] = (byte)Math.Clamp(sum, 0f, 255f);
            }
        }
    }

    // One drawn row, still as wide as the frame.
    private void Blend(ReadOnlySpan<byte> source, int stride, int from, int to, int row, float[] line)
    {
        var into = line.AsSpan(from, to - from);
        into.Clear();
        var y = _rows.First[row];
        foreach (var weight in _rows.WeightsOf(row))
        {
            var bytes = source.Slice((y++ * stride) + from, into.Length);
            var x = 0;
            var weights = new Vector<float>(weight);
            for (; x <= into.Length - Vector<byte>.Count; x += Vector<byte>.Count)
            {
                Vector.Widen(new Vector<byte>(bytes[x..]), out var low, out var high);
                Vector.Widen(low, out var a, out var b);
                Vector.Widen(high, out var c, out var d);
                Add(into, x, a, weights);
                Add(into, x + Vector<float>.Count, b, weights);
                Add(into, x + (2 * Vector<float>.Count), c, weights);
                Add(into, x + (3 * Vector<float>.Count), d, weights);
            }
            for (; x < into.Length; x++)
            {
                into[x] += bytes[x] * weight;
            }
        }
    }

    private static void Add(Span<float> into, int at, Vector<uint> levels, Vector<float> weights)
    {
        var part = into.Slice(at, Vector<float>.Count);
        (new Vector<float>(part) + (Vector.ConvertToSingle(Vector.AsVectorInt32(levels)) * weights)).CopyTo(part);
    }

    /// <summary>Where the drawn picture is on the frame, along one side.</summary>
    /// <param name="Scale">How many frame pixels one drawn pixel covers.</param>
    /// <param name="Start">Where the first drawn pixel begins, in frame pixels; can be a part of one.</param>
    public readonly record struct Placement(double Scale, double Start);

    /// <summary>Between a pixel's level, 0 to 255, and how much light it stands for (sRGB), 0 to 1.</summary>
    private static class Light
    {
        private const int Steps = 1 << 14;
        private static readonly float[] Lights = [.. Enumerable.Range(0, 256).Select(level =>
            level / 255.0 is var v && v <= 0.04045 ? (float)(v / 12.92) : (float)Math.Pow((v + 0.055) / 1.055, 2.4))];
        private static readonly float[] Levels = [.. Enumerable.Range(0, Steps + 1).Select(step =>
            step / (double)Steps is var v && v <= 0.0031308 ? (float)(255 * v * 12.92) : (float)(255 * ((1.055 * Math.Pow(v, 1 / 2.4)) - 0.055)))];

        public static float Of(byte level) => Lights[level];

        public static float Level(float light) => Levels[(int)((Math.Clamp(light, 0f, 1f) * Steps) + 0.5f)];
    }

    /// <summary>
    /// The rows or the columns: which of the frame's pixels give back each drawn one, and with what weights. A frame pixel is
    /// a blend of the two drawn ones it lies between.
    /// </summary>
    internal sealed class Axis
    {
        private readonly float[][] _weights;
        private readonly double _scale;
        private readonly double _shift;
        private readonly bool _filtered;
        private readonly float[] _restored;

        /// <summary>As the game enlarges: the drawn picture shares its centre with the frame.</summary>
        public static Axis OfGame(int frame, int drawn, double scale, bool filtered) =>
            new(frame, drawn, new Placement(scale, (frame - (drawn * scale)) / 2), filtered);

        public Axis(int frame, int drawn, Placement placed, bool filtered)
        {
            _filtered = filtered;
            _restored = new float[drawn];
            _scale = placed.Scale;
            _shift = -placed.Start / placed.Scale;
            First = new int[drawn];
            _weights = new float[drawn][];
            for (var i = 0; i < drawn; i++)
            {
                (First[i], _weights[i]) = Solve(i, frame, drawn);
            }
        }

        public int[] First { get; }

        public ReadOnlySpan<float> WeightsOf(int drawn) => _weights[drawn];

        public (int From, int To) Needed(int from, int to)
        {
            var (first, last) = (int.MaxValue, 0);
            for (var i = from; i < to; i++)
            {
                first = Math.Min(first, First[i]);
                last = Math.Max(last, First[i] + _weights[i].Length);
            }
            return (first, last);
        }

        public double OnFrame(double drawn) => (drawn - _shift) * _scale;

        /// <summary>How far a row of the frame is from its own restored pixels enlarged again, summed over those pixels.</summary>
        /// <param name="light">Whether light was blended, as recorders do, and not levels.</param>
        public double Misfit(ReadOnlySpan<byte> row, int step, int from, int to, bool light = false)
        {
            for (var i = from; i < to; i++)
            {
                var (sum, x) = (0f, First[i] * step);
                foreach (var weight in _weights[i])
                {
                    sum += (light ? Light.Of(row[x]) : row[x]) * weight;
                    x += step;
                }
                _restored[i] = sum;
            }
            var misfit = 0.0;
            var (first, last) = Needed(from, to);
            for (var pixel = first; pixel < last; pixel++)
            {
                var at = At(pixel);
                if (at < from || at >= to - 1)
                {
                    continue;
                }
                var left = (int)at;
                var share = Share(at - left);
                var again = (_restored[left] * (1 - share)) + (_restored[left + 1] * share);
                misfit += Math.Abs((light ? Light.Level((float)again) : again) - row[pixel * step]);
            }
            return misfit;
        }

        // How much of the right one of two drawn pixels is in a frame pixel this far from the left one's centre.
        private double Share(double along) => _filtered ? Math.Clamp(((along - 0.5) * _scale) + 0.5, 0, 1) : along;

        private double At(int pixel) => ((pixel + 0.5) / _scale) - 0.5 + _shift;

        // Least squares over the drawn pixels around it, from every frame pixel that blends only these. Nothing is left over
        // at a pixel of the frame that blends another one, so the answer is exact but for rounding.
        private (int First, float[] Weights) Solve(int wanted, int frame, int drawn)
        {
            var low = Math.Max(0, wanted - Reach);
            var high = Math.Min(drawn - 1, wanted + Reach);
            var first = Math.Max(0, (int)Math.Floor(OnFrame(low)) - 1);
            while (first < frame - 1 && At(first) < low && low > 0)
            {
                first++;
            }
            var last = Math.Min(frame - 1, (int)Math.Ceiling(OnFrame(high + 1)) + 1);
            while (last > first && At(last) > high && high < drawn - 1)
            {
                last--;
            }
            var (rows, size) = (last - first + 1, high - low + 1);
            var blend = new double[rows, size];
            for (var r = 0; r < rows; r++)
            {
                var at = Math.Clamp(At(first + r), low, high) - low;
                var left = Math.Min((int)at, size - 1);
                var share = Share(at - left);
                blend[r, left] += 1 - share;
                if (left + 1 < size)
                {
                    blend[r, left + 1] += share;
                }
            }
            // The wanted row of (BᵀB)⁻¹Bᵀ: solve (BᵀB)·v = e, then the weights are B·v.
            var normal = new double[size, size + 1];
            for (var i = 0; i < size; i++)
            {
                for (var j = 0; j < size; j++)
                {
                    for (var r = 0; r < rows; r++)
                    {
                        normal[i, j] += blend[r, i] * blend[r, j];
                    }
                }
                normal[i, i] += 1e-9; // a drawn pixel past the frame's edge is on none of its pixels
            }
            normal[wanted - low, size] = 1;
            for (var p = 0; p < size; p++)
            {
                for (var i = 0; i < size; i++)
                {
                    if (i == p)
                    {
                        continue;
                    }
                    var factor = normal[i, p] / normal[p, p];
                    for (var j = p; j <= size; j++)
                    {
                        normal[i, j] -= factor * normal[p, j];
                    }
                }
            }
            var weights = new float[rows];
            for (var r = 0; r < rows; r++)
            {
                for (var i = 0; i < size; i++)
                {
                    weights[r] += (float)(blend[r, i] * normal[i, size] / normal[i, i]);
                }
            }
            return (first, weights);
        }
    }
}
