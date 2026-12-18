using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Tells which of the (two) looks saved for a quickslot cell is showing: the grey picture of the cell as it was at rest
/// is compared with each look's saved picture by normalised correlation (the zero-mean, unit-length dot product, so
/// brightness and contrast don't matter, as in the buff bar's template matcher). Built once per cell when the watch
/// config is applied; <see cref="Pick"/> runs only when the cell becomes ready.
/// </summary>
internal sealed class QuickslotLookMatcher
{
    /// <summary>The best look must correlate at least this well, else nothing matched and the main skill is used.</summary>
    public const float MinScore = 0.3f;

    /// <summary>The best look must beat the next one by at least this much, else it isn't a clear match.</summary>
    public const float MinMargin = 0.03f;

    private readonly (string Id, float[] Values)[] _looks;

    public QuickslotLookMatcher(int width, int height, IReadOnlyList<QuickslotLook> looks)
    {
        Width = width;
        Height = height;
        var list = new List<(string, float[])>();
        foreach (var look in looks)
        {
            if (look.Picture is not { Width: > 0, Height: > 0 } picture)
            {
                continue;
            }
            var grey = new float[picture.Width * picture.Height];
            GrayImage.ToGray(picture.Bgra.Span, picture.Width * 4, 0, 0, picture.Width, picture.Height, grey);
            var fitted = picture.Width == width && picture.Height == height
                ? grey
                : Resample(grey, picture.Width, picture.Height, width, height);
            if (Normalise(fitted))
            {
                list.Add((look.SkillId, fitted));
            }
        }
        _looks = [.. list];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>False when fewer than two looks have a usable picture: nothing can be told apart.</summary>
    public bool CanTell => _looks.Length > 1;

    /// <summary>The skill id whose picture the cell matches best, or null when none matches clearly.</summary>
    public string? Pick(ReadOnlySpan<float> cell, out float score)
    {
        score = 0;
        if (!CanTell || cell.Length != Width * Height)
        {
            return null;
        }
        var values = cell.ToArray();
        if (!Normalise(values))
        {
            return null;
        }
        string? best = null;
        float top = float.NegativeInfinity, second = float.NegativeInfinity;
        foreach (var (id, reference) in _looks)
        {
            var dot = 0f;
            for (var i = 0; i < values.Length; i++)
            {
                dot += values[i] * reference[i];
            }
            if (dot > top)
            {
                (second, top, best) = (top, dot, id);
            }
            else if (dot > second)
            {
                second = dot;
            }
        }
        score = top;
        return top >= MinScore && top - second >= MinMargin ? best : null;
    }

    /// <summary>Subtracts the mean and scales to unit length; false for a flat picture (nothing to correlate).</summary>
    private static bool Normalise(float[] values)
    {
        double sum = 0;
        foreach (var v in values)
        {
            sum += v;
        }
        var mean = (float)(sum / values.Length);
        double squares = 0;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] -= mean;
            squares += values[i] * values[i];
        }
        if (squares < 1e-3 * values.Length)
        {
            return false;
        }
        var scale = (float)(1 / Math.Sqrt(squares));
        for (var i = 0; i < values.Length; i++)
        {
            values[i] *= scale;
        }
        return true;
    }

    /// <summary>Average of the source pixels each destination pixel covers (at least one).</summary>
    private static float[] Resample(float[] source, int sw, int sh, int dw, int dh)
    {
        var result = new float[dw * dh];
        for (var y = 0; y < dh; y++)
        {
            var y0 = y * sh / dh;
            var y1 = Math.Max(y0 + 1, (y + 1) * sh / dh);
            for (var x = 0; x < dw; x++)
            {
                var x0 = x * sw / dw;
                var x1 = Math.Max(x0 + 1, (x + 1) * sw / dw);
                float sum = 0;
                for (var yy = y0; yy < y1; yy++)
                {
                    for (var xx = x0; xx < x1; xx++)
                    {
                        sum += source[yy * sw + xx];
                    }
                }
                result[y * dw + x] = sum / ((y1 - y0) * (x1 - x0));
            }
        }
        return result;
    }
}
