using MapleOverlay.Core;

namespace MapleOverlay.Vision.BossBar;

/// <summary>
/// Reads the HP % in the red box under the boss's portrait (<c>94.1%</c>) from one frame, pixel by pixel: white text on
/// solid red, the same for every boss. Every pixel of the box has to be what the number read would draw, so a covered or
/// blended box gives null, never a wrong number. Measured on the maintainer's screenshots at 720p, 1080p Ideal and 1440p
/// Ideal; at a whole UI scale n one 1x pixel is an n by n block, of which the middle is read.
/// </summary>
/// <remarks>
/// The text is right-aligned: the <c>%</c>, the point and each digit's five-pixel cell never move. 100% has not been
/// seen, so both ways of writing it are accepted: <c>100%</c> fits the box; <c>100.0%</c> is three pixels wider than
/// the box, so its first digit is looked for past the box's left edge, where anything but white may be behind it.
/// </remarks>
internal sealed class BossHpReader
{
    /// <summary>In a red pixel, red is at least this; it is 187 to 204 in the box, and 119 where its rounded corners blend.</summary>
    public const int MinRed = 160;

    /// <summary>In a red pixel, green and blue are at most this (34 and 0 in the box).</summary>
    public const int MaxGreenBlue = 60;

    /// <summary>In a video, white text is at least this bright and the red box at most <see cref="VideoRed"/> (255 and 54 to 82 before compression).</summary>
    public const int VideoWhite = 175;

    public const int VideoRed = 140;

    // 1x measurements. Columns count from Left, which is this far left of the game area's middle column.
    internal const int Left = 401;
    internal const int Top = 39;
    internal const int Columns = 36;
    internal const int Rows = 13;
    internal const int GlyphTop = 3;        // rows from Top
    internal const int GlyphRows = 7;
    internal const int BoxLeft = 3;         // the columns before it are only for the first digit of 100.0%
    internal const int DigitWidth = 5;
    internal const int HundredsColumn = 0;
    internal const int TensColumn = 6;
    internal const int OnesColumn = 12;
    internal const int PointColumn = 18;
    internal const int TenthsColumn = 20;
    internal const int PercentColumn = 26;
    internal const int WholeHundredsColumn = 8; // 100% without a decimal
    internal const int WholeTensColumn = 14;
    internal const int WholeOnesColumn = 20;

    /// <summary>
    /// The digits 0 to 9, each in its five-pixel cell. All are copied from the screenshots in tests/fixtures except the
    /// 6: no screenshot shows one yet, so it was copied from a video of a real fight.
    /// </summary>
    internal static readonly string[][] Digits =
    [
        [".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
        ["..#..", ".##..", "..#..", "..#..", "..#..", "..#..", "..#.."],
        [".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####"],
        [".###.", "#...#", "....#", "..##.", "....#", "#...#", ".###."],
        ["...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#."],
        ["#####", "#....", "#....", ".###.", "....#", "#...#", ".###."],
        [".###.", "#...#", "#....", "####.", "#...#", "#...#", ".###."], // from a video, no fixture
        ["#####", "....#", "....#", "...#.", "...#.", "..#..", "..#.."],
        [".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###."],
        [".###.", "#...#", "#...#", ".####", "....#", "#...#", ".###."],
    ];

    internal static readonly string[] Point = [".", ".", ".", ".", ".", ".", "#"];

    internal static readonly string[] Percent = [".#....#", "#.#..#.", ".#..#..", "...#...", "..#..#.", ".#..#.#", "#....#."];

    private const int Blank = -1;
    private const int Unknown = -2;

    // One bit per column, the leftmost lowest; a digit's rows are packed one after the other.
    private const ulong InBox = ((1UL << Columns) - 1) & ~((1UL << BoxLeft) - 1);
    private const ulong DigitMask = (1UL << DigitWidth) - 1;
    private static readonly ulong[] DigitBits = [.. Digits.Select(d => Pack(d, DigitWidth))];
    private static readonly ulong[] PointRows = [.. Point.Select(r => RowBits(r) << PointColumn)];
    private static readonly ulong[] PercentRows = [.. Percent.Select(r => RowBits(r) << PercentColumn)];

    private readonly int _width;
    private readonly int _height;
    private readonly int _scale;
    private readonly int _left;
    private readonly bool _fits;
    private readonly ulong[] _white = new ulong[GlyphRows];

    public BossHpReader(int clientWidth, int clientHeight, int scale)
    {
        _width = clientWidth;
        _height = clientHeight;
        _scale = scale;
        _left = clientWidth / 2 - Left * scale;
        // A game area 800 wide holds the box, but cuts off the first (empty) column of 100.0% past it.
        _fits = _left + BoxLeft * scale >= 0 && _left + Columns * scale <= clientWidth && (Top + Rows) * scale <= clientHeight;
        var x = Math.Max(0, _left);
        Area = _fits ? new ClientRect(x, Top * scale, _left + Columns * scale - x, Rows * scale) : default;
    }

    /// <summary>The pixels read, in client-area pixels; empty if the game area is too small to hold the box.</summary>
    public ClientRect Area { get; }

    /// <summary>The HP in tenths of a percent (0 to 1000), or null if it can't be read for certain.</summary>
    /// <param name="luma">The brightness of a video's frame (<see cref="Core.Detection.CapturedFrame.Luma"/>), else empty.</param>
    public int? Read(ReadOnlySpan<byte> bgra, int stride, int width, int height, ReadOnlySpan<byte> luma = default)
    {
        if (!_fits || width != _width || height != _height || !Scan(bgra, stride, luma))
        {
            return null;
        }
        return ReadWithPoint() ?? ReadWhole100();
    }

    // Notes the white pixels of the text's rows; false as soon as a pixel of the box is neither text nor red.
    private bool Scan(ReadOnlySpan<byte> bgra, int stride, ReadOnlySpan<byte> luma)
    {
        for (var row = 0; row < Rows; row++)
        {
            var line = bgra.Slice((Top * _scale + row * _scale + _scale / 2) * stride, _width * 4);
            var corner = CornerWidth(row);
            var inText = row is >= GlyphTop and < GlyphTop + GlyphRows;
            var white = 0UL;
            for (var column = inText ? 0 : BoxLeft + corner; column < Columns - corner; column++)
            {
                var x = _left + column * _scale + _scale / 2;
                if (x < 0)
                {
                    continue;
                }
                if (!luma.IsEmpty)
                {
                    var bright = VideoLuma.Block(luma, _width, _left + column * _scale, (Top + row) * _scale, _scale);
                    if (bright >= VideoWhite)
                    {
                        white |= 1UL << column;
                    }
                    else if (column >= BoxLeft && bright > VideoRed)
                    {
                        return false;
                    }
                    continue;
                }
                int b = line[x * 4], g = line[x * 4 + 1], r = line[x * 4 + 2];
                if (Math.Min(b, Math.Min(g, r)) >= BossBarFinder.WhiteLevel)
                {
                    white |= 1UL << column;
                }
                else if (column >= BoxLeft && !(r >= MinRed && g <= MaxGreenBlue && b <= MaxGreenBlue))
                {
                    return false;
                }
            }
            if (inText)
            {
                _white[row - GlyphTop] = white;
            }
            else if (white != 0)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>How many pixels the box's rounded corners take off each end of a row: these aren't solid red and aren't read.</summary>
    internal static int CornerWidth(int row) => row switch
    {
        0 or Rows - 1 => 2,
        1 or Rows - 2 => 1,
        _ => 0,
    };

    // 0.0% to 99.9%, and 100.0%.
    private int? ReadWithPoint()
    {
        const ulong cells = (DigitMask << TensColumn) | (DigitMask << OnesColumn) | (DigitMask << TenthsColumn);
        if (!RestIs(cells, PointRows))
        {
            return null;
        }
        int tens = Digit(TensColumn), ones = Digit(OnesColumn), tenths = Digit(TenthsColumn);
        if (ones < 0 || tenths < 0 || tens == Unknown)
        {
            return null;
        }
        if (tens == 0)
        {
            // No number starts with a 0 before another digit, so only the end of 100.0% is right.
            return Digit(HundredsColumn) == 1 && ones == 0 && tenths == 0 ? 1000 : null;
        }
        return (tens == Blank ? 0 : tens * 100) + ones * 10 + tenths;
    }

    private int? ReadWhole100()
    {
        const ulong cells = (DigitMask << WholeHundredsColumn) | (DigitMask << WholeTensColumn) | (DigitMask << WholeOnesColumn);
        return RestIs(cells, null) && Digit(WholeHundredsColumn) == 1 && Digit(WholeTensColumn) == 0 && Digit(WholeOnesColumn) == 0
            ? 1000
            : null;
    }

    // True if the box's white pixels outside the digits' cells are the % and the point, and nothing else.
    private bool RestIs(ulong cells, ulong[]? point)
    {
        for (var row = 0; row < GlyphRows; row++)
        {
            if ((_white[row] & InBox & ~cells) != (PercentRows[row] | (point is null ? 0 : point[row])))
            {
                return false;
            }
        }
        return true;
    }

    private int Digit(int column)
    {
        var bits = 0UL;
        for (var row = 0; row < GlyphRows; row++)
        {
            bits |= ((_white[row] >> column) & DigitMask) << (row * DigitWidth);
        }
        if (bits == 0)
        {
            return Blank;
        }
        var digit = Array.IndexOf(DigitBits, bits);
        return digit >= 0 ? digit : Unknown;
    }

    private static ulong Pack(string[] rows, int width)
    {
        var bits = 0UL;
        for (var row = 0; row < rows.Length; row++)
        {
            bits |= RowBits(rows[row]) << (row * width);
        }
        return bits;
    }

    private static ulong RowBits(string row)
    {
        var bits = 0UL;
        for (var x = 0; x < row.Length; x++)
        {
            if (row[x] == '#')
            {
                bits |= 1UL << x;
            }
        }
        return bits;
    }
}
