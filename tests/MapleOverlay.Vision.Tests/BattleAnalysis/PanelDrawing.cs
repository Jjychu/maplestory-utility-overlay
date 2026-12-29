using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BattleAnalysis;

namespace MapleOverlay.Vision.Tests.BattleAnalysis;

/// <summary>What is behind a drawn panel.</summary>
public enum Backdrop
{
    Dark,
    Varied,
    Bright,
}

/// <summary>Draws synthetic Battle Analysis panels from the reader's own tables: the label, then the numbers over it.</summary>
internal sealed class PanelDrawing
{
    private readonly byte[] _pixels;
    private readonly int _width;
    private readonly int _height;
    private readonly int _scale;

    public PanelDrawing(int width, int height, int scale, Backdrop backdrop = Backdrop.Dark, int seed = 1)
    {
        (_width, _height, _scale) = (width, height, scale);
        _pixels = new byte[width * height * 4];
        var random = new Random(seed);
        for (var i = 0; i < _pixels.Length; i += 4)
        {
            var (b, g, r) = backdrop switch
            {
                Backdrop.Dark => (30, 40, 35),
                Backdrop.Varied => (random.Next(256), random.Next(256), random.Next(256)),
                _ => (random.Next(225, 256), random.Next(225, 256), random.Next(225, 256)),
            };
            if (b <= 30 && g >= 243)
            {
                b = 31; // never quite the numbers' own colour, which would rightly give no reading
            }
            (_pixels[i], _pixels[i + 1], _pixels[i + 2], _pixels[i + 3]) = ((byte)b, (byte)g, (byte)r, 255);
        }
    }

    /// <summary>The first solid column of the total last drawn, from the T's left.</summary>
    public int TotalLeft { get; private set; }

    /// <summary>A panel whose label's T has its top left frame pixel at (x, y).</summary>
    public PanelDrawing Panel(int x, int y, string total, string duration, params int[] gaps)
    {
        Label(x, y);
        TotalLeft = Number(x, y, BattleAnalysisTextReader.TotalTop, total, gaps);
        Number(x, y, BattleAnalysisTextReader.DurationTop, duration, []);
        return this;
    }

    public PanelDrawing Label(int x, int y)
    {
        var label = BattleAnalysisPanelFinder.Label;
        Set(x, y, BattleAnalysisPanelFinder.TallColumn, -1, 255, 255, 255);
        for (var row = 0; row < label.Length; row++)
        {
            for (var column = 0; column < label[row].Length; column++)
            {
                if (label[row][column] == '#')
                {
                    Set(x, y, column, row, 255, 255, 255);
                }
                else if (label[row][column] == '.')
                {
                    Set(x, y, column, row, 20, 25, 20);
                }
            }
        }
        var rest = BattleAnalysisPanelFinder.LabelRest;
        for (var row = 0; row < rest.Length; row++)
        {
            for (var column = 0; column < rest[row].Length; column++)
            {
                if (rest[row][column] == '#')
                {
                    Set(x, y, label[0].Length + column, row, 255, 255, 255);
                }
            }
        }
        return this;
    }

    // Right to left, ending where the game does: the k at its column, else the last solid column at 163. Each character
    // gets a dark outline first, as the game's do. The gaps are used in turn.
    private int Number(int x, int y, int top, string text, int[] gaps)
    {
        var right = BattleAnalysisTextReader.PlainRight;
        var left = right + 1;
        for (var i = text.Length - 1; i >= 0; i--)
        {
            var glyph = Glyph(text[i]);
            left = right - glyph.Width + 1;
            for (var pass = 0; pass < 2; pass++)
            {
                for (var row = 0; row < glyph.Rows.Count; row++)
                {
                    for (var column = 0; column < glyph.Width; column++)
                    {
                        if (glyph.Rows[row][column] != '#')
                        {
                            continue;
                        }
                        if (pass == 1)
                        {
                            Set(x, y, left + column, top + row, 0, 255, 228);
                            continue;
                        }
                        for (var d = 0; d < 9; d++)
                        {
                            var (ox, oy) = (left + column + d % 3 - 1, top + row + d / 3 - 1);
                            if (!IsYellow(x, y, ox, oy))
                            {
                                Set(x, y, ox, oy, 5, 5, 5);
                            }
                        }
                    }
                }
            }
            right = left - 1 - (gaps.Length == 0 ? 2 : gaps[(text.Length - 1 - i) % gaps.Length]);
        }
        return left;
    }

    private static BattleAnalysisGlyph Glyph(char c) => c switch
    {
        ',' => BattleAnalysisGlyphs.Comma,
        ':' => BattleAnalysisGlyphs.Colon,
        'k' => BattleAnalysisGlyphs.K,
        _ => BattleAnalysisGlyphs.Digits[c - '0'],
    };

    /// <summary>Sets one 1x pixel, counted from the T.</summary>
    public void Set(int x, int y, int column, int row, byte b, byte g, byte r)
    {
        for (var dy = 0; dy < _scale; dy++)
        {
            for (var dx = 0; dx < _scale; dx++)
            {
                var (px, py) = (x + column * _scale + dx, y + row * _scale + dy);
                if (px >= 0 && py >= 0 && px < _width && py < _height)
                {
                    var i = (py * _width + px) * 4;
                    (_pixels[i], _pixels[i + 1], _pixels[i + 2]) = (b, g, r);
                }
            }
        }
    }

    /// <summary>Turns a solid pixel into a dark one, and any other into a solid one.</summary>
    public void Flip(int x, int y, int column, int row)
    {
        if (IsYellow(x, y, column, row))
        {
            Set(x, y, column, row, 5, 5, 5);
        }
        else
        {
            Set(x, y, column, row, 0, 255, 228);
        }
    }

    public void Cover(int x, int y, int left, int top, int width, int height)
    {
        for (var row = top; row < top + height; row++)
        {
            for (var column = left; column < left + width; column++)
            {
                Set(x, y, column, row, 90, 80, 70);
            }
        }
    }

    private bool IsYellow(int x, int y, int column, int row)
    {
        var i = ((y + row * _scale) * _width + x + column * _scale) * 4;
        return i >= 0 && i < _pixels.Length && _pixels[i] == 0 && _pixels[i + 1] == 255 && _pixels[i + 2] == 228;
    }

    public byte[] Pixels => _pixels;

    public CapturedFrame Frame(double seconds = 0, IReadOnlyList<ClientRect>? regions = null) =>
        new(_width, _height, _width * 4, _pixels, TimeSpan.FromSeconds(seconds), regions);
}
