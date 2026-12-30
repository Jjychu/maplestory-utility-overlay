using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.BattleAnalysis;

/// <summary>What the panel shows: the total in damage points and its own timer.</summary>
internal readonly record struct BattleAnalysisReading(long TotalDamage, TimeSpan Duration);

/// <summary>
/// Reads the panel's total damage and duration from the solid yellow pixels of <see cref="BattleAnalysisGlyphs"/>. The
/// characters are taken from right to left and each must match exactly, as must the commas' places; anything else gives no
/// reading, never a guess. All positions are 1x pixels from the top left of the label's T.
/// </summary>
internal static class BattleAnalysisTextReader
{
    /// <summary>The top row of the total. It is drawn 2 pixels lower than the label it can run into.</summary>
    public const int TotalTop = 2;

    /// <summary>The top row of the duration.</summary>
    public const int DurationTop = TotalTop - 20;

    /// <summary>The left column of the total's <c>k</c>.</summary>
    public const int KLeft = 158;

    /// <summary>The last solid column of a total without a <c>k</c>.</summary>
    public const int PlainRight = 163;

    /// <summary>The columns looked at, from the T's left.</summary>
    public const int Columns = 167;

    // The duration's last digit ends near column 163.
    internal const int DurationRightMin = 160;
    internal const int DurationRightMax = 165;

    // Empty columns between two characters: 1 to this.
    internal const int MaxGap = 4;

    // As many as fit a long with the k worked in.
    internal const int MaxDigits = 16;

    /// <summary>The frame's rectangle that is read for a panel at <paramref name="origin"/>.</summary>
    public static ClientRect Area(PanelOrigin origin, int scale, int clientWidth, int clientHeight)
    {
        var top = Math.Max(0, origin.Y + DurationTop * scale);
        var right = Math.Min(clientWidth, origin.X + Columns * scale);
        var bottom = Math.Min(clientHeight, origin.Y + (TotalTop + BattleAnalysisGlyphs.Height) * scale);
        return new ClientRect(origin.X, top, right - origin.X, bottom - top);
    }

    public static PanelPixels Pixels(CapturedFrame frame, PanelOrigin origin, int scale) =>
        new(frame, origin.X + scale / 2, origin.Y + scale / 2, scale);

    public static bool TryRead(CapturedFrame frame, PanelOrigin origin, int scale, out BattleAnalysisReading reading)
    {
        reading = default;
        var pixels = Pixels(frame, origin, scale);
        Span<ushort> columns = stackalloc ushort[Columns];
        Fill(pixels, TotalTop, columns);
        if (ReadTotal(columns, out var left) is not { } total || !BattleAnalysisPanelFinder.IsFreeUpTo(pixels, left))
        {
            return false;
        }
        Fill(pixels, DurationTop, columns);
        if (ReadDuration(columns) is not { } duration)
        {
            return false;
        }
        reading = new BattleAnalysisReading(total, duration);
        return true;
    }

    // The solid pixels of a line of text, a bit mask for each column.
    private static void Fill(PanelPixels pixels, int top, Span<ushort> columns)
    {
        for (var x = 0; x < columns.Length; x++)
        {
            var bits = 0;
            for (var y = 0; y < BattleAnalysisGlyphs.Height; y++)
            {
                bits |= pixels.IsSolid(x, top + y) ? 1 << y : 0;
            }
            columns[x] = (ushort)bits;
        }
    }

    // Digits with a comma after every third, then a k, or none for the lone 0 (and so read as plain points).
    private static long? ReadTotal(ReadOnlySpan<ushort> columns, out int left)
    {
        var hasK = Matches(columns, BattleAnalysisGlyphs.K, KLeft);
        left = hasK ? KLeft : PlainRight + 2;
        if (LastSolid(columns, columns.Length) != PlainRight)
        {
            return null; // the k's last column is there too
        }
        long value = 0;
        long place = 1;
        var digits = 0;
        var digit = 0;
        while (digits == 0 || LastSolid(columns, left) >= 0)
        {
            if (digits == MaxDigits
                || (digits > 0 && digits % 3 == 0 && !Take(columns, BattleAnalysisGlyphs.Comma, ref left))
                || !TakeDigit(columns, ref left, out digit))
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
        if (!hasK)
        {
            return value;
        }
        return value <= long.MaxValue / 1000 ? value * 1000 : null;
    }

    // Always hh:mm:ss.
    private static TimeSpan? ReadDuration(ReadOnlySpan<ushort> columns)
    {
        var right = LastSolid(columns, columns.Length);
        if (right is < DurationRightMin or > DurationRightMax)
        {
            return null;
        }
        var left = right + 2;
        if (!TakeTwoDigits(columns, ref left, out var seconds) || !Take(columns, BattleAnalysisGlyphs.Colon, ref left)
            || !TakeTwoDigits(columns, ref left, out var minutes) || !Take(columns, BattleAnalysisGlyphs.Colon, ref left)
            || !TakeTwoDigits(columns, ref left, out var hours) || seconds > 59 || minutes > 59)
        {
            return null;
        }
        // Nothing more in reach on the left. Further off is the row's own label.
        return LastSolid(columns, left) >= left - 1 - MaxGap ? null : new TimeSpan(hours, minutes, seconds);
    }

    private static bool TakeTwoDigits(ReadOnlySpan<ushort> columns, ref int left, out int value)
    {
        value = 0;
        if (!TakeDigit(columns, ref left, out var ones) || !TakeDigit(columns, ref left, out var tens))
        {
            return false;
        }
        value = tens * 10 + ones;
        return true;
    }

    // The next digit to the left of the character that starts at left, which moves to the digit's own start.
    private static bool TakeDigit(ReadOnlySpan<ushort> columns, ref int left, out int digit)
    {
        for (digit = 0; digit < BattleAnalysisGlyphs.Digits.Length; digit++)
        {
            if (Take(columns, BattleAnalysisGlyphs.Digits[digit], ref left))
            {
                return true;
            }
        }
        return false;
    }

    private static bool Take(ReadOnlySpan<ushort> columns, BattleAnalysisGlyph glyph, ref int left)
    {
        var right = LastSolid(columns, left);
        var start = right - glyph.Width + 1;
        if (left - 1 - right is < 1 or > MaxGap || !Matches(columns, glyph, start))
        {
            return false;
        }
        left = start;
        return true;
    }

    private static int LastSolid(ReadOnlySpan<ushort> columns, int before) => columns[..before].LastIndexOfAnyExcept((ushort)0);

    // The column left of the character must be empty too, or a 1 is found inside other digits.
    private static bool Matches(ReadOnlySpan<ushort> columns, BattleAnalysisGlyph glyph, int left) =>
        left >= 1 && columns[left - 1] == 0 && columns.Slice(left, glyph.Width).SequenceEqual(glyph.Columns);
}
