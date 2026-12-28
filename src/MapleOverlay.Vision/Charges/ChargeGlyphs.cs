namespace MapleOverlay.Vision.Charges;

/// <summary>One digit of a count font: its filled pixels and the ring of pixels around them.</summary>
internal sealed class ChargeGlyph
{
    public ChargeGlyph(int digit, params string[] rows)
    {
        Digit = digit;
        Width = rows[0].Length;
        Height = rows.Length;
        bool Filled(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && rows[y][x] == '#';
        var fill = new List<(int, int)>();
        var ring = new List<(int, int)>();
        for (var y = -1; y <= Height; y++)
        {
            for (var x = -1; x <= Width; x++)
            {
                if (Filled(x, y))
                {
                    fill.Add((x, y));
                }
                else if (Filled(x - 1, y) || Filled(x + 1, y) || Filled(x, y - 1) || Filled(x, y + 1))
                {
                    ring.Add((x, y));
                }
            }
        }
        Fill = fill;
        Ring = ring;
    }

    public int Digit { get; }

    public int Width { get; }

    public int Height { get; }

    public IReadOnlyList<(int X, int Y)> Fill { get; }

    public IReadOnlyList<(int X, int Y)> Ring { get; }
}

/// <summary>The two fonts the game draws counts in, at a 32 px icon.</summary>
internal static class ChargeGlyphs
{
    /// <summary>The narrow black-outlined font of buff stacks (and some quickslot counts).</summary>
    private static readonly ChargeGlyph[] Outlined =
    [
        new(0, "###", "#.#", "#.#", "#.#", "#.#", "#.#", "###"),
        new(1, "#", "#", "#", "#", "#", "#", "#"),
        new(2, "###", "..#", "..#", "###", "#..", "#..", "###"),
        new(3, "###", "..#", "..#", "###", "..#", "..#", "###"),
        new(4, "#.#", "#.#", "#.#", "###", "..#", "..#", "..#"),
        new(5, "###", "#..", "#..", "###", "..#", "..#", "###"),
        new(6, "###", "#..", "#..", "###", "#.#", "#.#", "###"),
        new(7, "###", "#.#", "#.#", "..#", "..#", "..#", "..#"),
        new(8, "###", "#.#", "#.#", "###", "#.#", "#.#", "###"),
        new(9, "###", "#.#", "#.#", "###", "..#", "..#", "###"),
    ];

    /// <summary>
    /// The wider shadowed font of quickslot charges. 0 to 5 are copied from captured frames; 6 to 9 are drawn in the
    /// same style and not yet checked against the game.
    /// </summary>
    private static readonly ChargeGlyph[] Shadowed =
    [
        new(0, ".###.", "#...#", "#.#.#", "#.#.#", "#.#.#", "#...#", ".###."),
        new(1, ".#", "##", ".#", ".#", ".#", ".#", ".#"),
        new(2, ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####"),
        new(3, ".###.", "#...#", "....#", "..##.", "....#", "#...#", ".###."),
        new(4, "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#."),
        new(5, "#####", "#....", "#....", ".###.", "....#", "#...#", ".###."),
        new(6, ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###."),
        new(7, "#####", "....#", "....#", "...#.", "..#..", "..#..", "..#.."),
        new(8, ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###."),
        new(9, ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###."),
    ];

    public static readonly IReadOnlyList<IReadOnlyList<ChargeGlyph>> Fonts = [Outlined, Shadowed];
}
