namespace MapleOverlay.Vision.BattleAnalysis;

/// <summary>One character of the panel's numbers: which pixels are solid, a bit mask for each column (bit 0 is the top row).</summary>
internal sealed class BattleAnalysisGlyph
{
    public BattleAnalysisGlyph(char character, params string[] rows)
    {
        Character = character;
        Rows = rows;
        Columns = new ushort[rows[0].Length];
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < Columns.Length; x++)
            {
                if (rows[y][x] == '#')
                {
                    Columns[x] |= (ushort)(1 << y);
                }
            }
        }
    }

    public char Character { get; }

    public IReadOnlyList<string> Rows { get; }

    public ushort[] Columns { get; }

    public int Width => Columns.Length;
}

/// <summary>
/// The panel's yellow characters at UI scale 1, from lossless frames of the maintainer's training dummy runs
/// (2026-12-28). The first and last column of each has a solid pixel, so the gap between two is never part of one.
/// </summary>
internal static class BattleAnalysisGlyphs
{
    /// <summary>Rows compared for each character. The last two hold nothing solid (only the comma's soft tail).</summary>
    public const int Height = 11;

    public static readonly BattleAnalysisGlyph Comma = Make(',', "..", "..", "..", "..", "..", "..", "..", "##", "##");

    public static readonly BattleAnalysisGlyph Colon = Make(':', "..", "..", "##", "##", "..", "..", "..", "##", "##");

    public static readonly BattleAnalysisGlyph K =
        Make('k', "##....", "##....", "##....", "##....", "##.#..", "##....", "##..#.", "##..#.", "##...#");

    /// <summary>The digits; the index is the digit.</summary>
    public static readonly BattleAnalysisGlyph[] Digits =
    [
        Make('0', "..##..", ".#..#.", ".#..#.", "##..##", "##..##", "##..##", ".#..#.", ".#..#.", "..##.."),
        Make('1', "...#", "..##", "#.##", "..##", "..##", "..##", "..##", "..##", "..##"),
        Make('2', ".##..", "#..#.", "...##", "...#.", "..##.", "..#..", ".....", ".....", "#####"),
        Make('3', ".##..", "#..#.", "...#.", "..#..", "...#.", "...##", "...#.", "#..#.", ".#..."),
        Make('4', "....#.", "...##.", "...##.", "...##.", "...##.", "...##.", "######", "...##.", "...##."),
        Make('5', "#####", "#....", "#....", "#.#..", "...#.", "...##", "...#.", "#..#.", ".##.."),
        Make('6', "...#..", ".#..#.", ".#....", "#..#..", "##..#.", "##..##", ".#..##", ".#..#.", "...#.."),
        Make('7', "######", "....#.", "....#.", "...#..", "......", "..#...", "..#...", "..#...", ".##..."),
        Make('8', "..##..", ".#..#.", "##..##", ".#..#.", "..##..", ".#..#.", "##..##", ".#..#.", "..##.."),
        Make('9', "..##..", ".#..#.", "##..#.", "##..##", ".#..##", "..#..#", "....#.", ".#..#.", "..#..."),
    ];

    private static BattleAnalysisGlyph Make(char character, params string[] rows)
    {
        var blank = new string('.', rows[0].Length);
        return new BattleAnalysisGlyph(character, [.. rows, .. Enumerable.Repeat(blank, Height - rows.Length)]);
    }
}
