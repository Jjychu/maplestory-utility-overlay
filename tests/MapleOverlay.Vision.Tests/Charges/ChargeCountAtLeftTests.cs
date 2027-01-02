using System.Globalization;
using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Charges;
using MapleOverlay.Vision.Quickslot;
using MapleOverlay.Vision.Tests.BuffBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.Charges;

/// <summary>
/// Counts in the bottom-left corner. The one real picture (a 15, read right) isn't in the repo: these are the game's own digits, cut with their
/// outline out of counts at the right and put at the left of other icons of the game. What must not be taken for a count
/// is real, or drawn with the shapes of the game's fonts.
/// </summary>
public class ChargeCountAtLeftTests
{
    private const string AtRest = "10_720p_quickslots-at-rest_favorites-no-fatal.png";

    // Icons of the bar at rest without a count (column, row), some with a letter in a box at the right.
    private static readonly (int Column, int Row)[] Backgrounds = [(1, 0), (2, 0), (4, 0), (7, 0), (10, 0), (12, 0), (13, 0), (1, 1), (4, 1), (5, 1), (7, 1), (9, 1), (13, 1)];

    /// <summary>A 32 px icon in BGRA.</summary>
    private static byte[] Background((int Column, int Row) cell)
    {
        var frame = GoldenFrames.Load(AtRest);
        return Cut(frame, 709 + (cell.Column * 35), 640 + (cell.Row * 35), 32);
    }

    private static byte[] Cut(CapturedFrame frame, int x, int y, int size)
    {
        var icon = new byte[size * size * 4];
        for (var row = 0; row < size; row++)
        {
            frame.Pixels.Span.Slice(((y + row) * frame.Stride) + (x * 4), size * 4).CopyTo(icon.AsSpan(row * size * 4));
        }
        return icon;
    }

    private static byte[] Captured(string file) => GoldenFrames.DecodePng(File.ReadAllBytes(RepoFiles.Fixture("charges", file + ".png"))).Bgra;

    /// <summary>The icon with the number of a captured one, its first pixels at <paramref name="left"/>.</summary>
    private static byte[] WithCountAtLeft(byte[] icon, string file, int left)
    {
        var result = (byte[])icon.Clone();
        var digits = Captured(file);
        var count = int.Parse(file.Split('-')[1], CultureInfo.InvariantCulture);
        // The columns of the number with its outline.
        var (from, to) = file.StartsWith("quickslot", StringComparison.Ordinal) ? (22, 28) : (count > 9 ? 17 : 21, 25);
        for (var y = 21; y <= 29; y++)
        {
            digits.AsSpan(((y * 32) + from) * 4, (to - from + 1) * 4).CopyTo(result.AsSpan(((y * 32) + left - 1) * 4));
        }
        return result;
    }

    private static CapturedFrame Frame(byte[] icon, int scale = 1)
    {
        var size = 32 * scale;
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++)
        {
            icon.AsSpan((((i / size / scale) * 32) + (i % size / scale)) * 4, 4).CopyTo(pixels.AsSpan(i * 4));
        }
        return new CapturedFrame(size, size, size * 4, pixels, default);
    }

    public static TheoryData<string> Counts()
    {
        var data = new TheoryData<string>();
        foreach (var file in new[]
        {
            "buff-1-141029", "buff-2-141038", "buff-3-141043", "buff-4-141048", "buff-5-141052", "buff-6-141057", "buff-7-141101", "buff-8-141106",
            "buff-9-141112", "buff-10-141117", "buff-12-141123", "buff-13-141127", "buff-14-141131", "quickslot-0-141003", "quickslot-1-140959",
            "quickslot-2-140955", "quickslot-3-140948", "quickslot-3-140952", "quickslot-4-140931", "quickslot-5-140927",
        })
        {
            data.Add(file);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Counts))]
    public void Reads_a_count_at_the_left_of_any_icon(string file)
    {
        var expected = int.Parse(file.Split('-')[1], CultureInfo.InvariantCulture);
        foreach (var cell in Backgrounds)
        {
            for (var left = 2; left <= 7; left++) // 2 on the one real picture
            {
                foreach (var scale in new[] { 1, 2 })
                {
                    var read = ChargeCountReader.Look(Frame(WithCountAtLeft(Background(cell), file, left), scale), 0, 0, 32 * scale);
                    Assert.True(read is { IsSure: true, AtLeft: true } && read.Value == expected, $"{cell}, {left} from the left, {scale}x: {read}");
                }
            }
        }
    }

    [Fact]
    public void A_count_at_the_right_is_read_as_such_and_an_icon_without_one_has_none()
    {
        foreach (var path in Directory.GetFiles(Path.GetDirectoryName(RepoFiles.Fixture("charges", "x"))!, "*.png"))
        {
            Assert.False(ChargeCountReader.Look(Frame(Captured(Path.GetFileNameWithoutExtension(path))), 0, 0, 32).AtLeft, path);
        }
    }

    [Theory]
    [InlineData("01_720p_quickslot-white-flash-R_no-boss-bar.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("03_720p_boss-bar_buff-timers.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("04_720p_quickslot-5s-blink-dark-R.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData(AtRest, "default", QuickslotAlignment.Left, 15)]
    [InlineData("11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("08_1440p_no-boss-bar_cooldowns_buff-timers.png", "ideal", QuickslotAlignment.Left, 15)]
    [InlineData("09_1440p_boss-bar_buff-timers.png", "ideal", QuickslotAlignment.Left, 15)]
    [InlineData("36_1440p_training-dummy_no-boss-bar.png", "ideal", QuickslotAlignment.Left, 15)]
    [InlineData("16_720p_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("20_1080p-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("21_1080p-default-filtered_layout_quickslots-right_15col.png", "default-filtered", QuickslotAlignment.Right, 15)]
    [InlineData("25_1920x1200-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("26_1440p-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("27_1440p-default-filtered_layout_quickslots-right_15col.png", "default-filtered", QuickslotAlignment.Right, 15)]
    [InlineData("47_1920x1200-default_boss-bar_battle-analysis.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("48_1440p-default_boss-bar_battle-analysis.png", "default", QuickslotAlignment.Left, 15)]
    public void Keys_cooldowns_item_quantities_and_icon_art_on_the_quickslots_are_no_count(
        string file, string uiScale, QuickslotAlignment alignment, int columns)
    {
        var frame = GoldenFrames.Load(file);
        var grid = UiLayout.Quickslots(new PixelSize(frame.Width, frame.Height), uiScale, new(alignment, columns))!;
        for (var i = 0; i < 2 * columns; i++)
        {
            var cell = grid.Cell(i / columns, i % columns);
            var read = ChargeCountReader.Look(frame, cell.X, cell.Y, cell.Width);
            Assert.False(read.AtLeft, $"{i}: {read}");
        }
    }

    [Theory]
    [InlineData("37_720p_boss-bind_12.png")]
    [InlineData("38_720p_boss-bind_10.png")]
    [InlineData("39_720p_boss-bind_7.png")]
    [InlineData("40_720p_boss-bind_5.png")]
    [InlineData("41_720p_boss-bind_3.png")]
    public void The_number_of_a_bind_is_no_count(string file)
    {
        var frame = GoldenFrames.Load(file);
        for (var i = 0; i < 5; i++) // the row of debuffs, each with its own number
        {
            for (var nudge = 0; nudge < 9; nudge++)
            {
                var read = ChargeCountReader.Look(frame, 279 + (i * 32) - 1 + (nudge % 3), 20 - 1 + (nudge / 3), 32);
                Assert.False(read.AtLeft, $"{i}, {nudge}: {read}");
            }
        }
    }

    /// <summary>A real count as 1440p "Default" draws it, blurred to 60 px icons, moved from the right to the left.</summary>
    [Fact]
    public void Reads_a_count_at_the_left_of_an_icon_the_game_enlarged_unevenly()
    {
        const int size = 60, moved = 30; // 16 pixels of the 32 px icon
        var frame = GoldenFrames.Load("48_1440p-default_boss-bar_battle-analysis.png");
        var icon = Cut(frame, 2278, 1356, size);
        Assert.Equal(3, ChargeCountReader.Read(frame, 2278, 1356, size));
        for (var y = 38; y < 56; y++)
        {
            icon.AsSpan(((y * size) + 43) * 4, 10 * 4).CopyTo(icon.AsSpan(((y * size) + 43 - moved) * 4));
            icon.AsSpan(((y * size) + 43) * 4, 10 * 4).Clear();
        }

        Assert.Equal(new CountReading(3, false, true), ChargeCountReader.Look(new CapturedFrame(size, size, size * 4, icon, default), 0, 0, size));
    }

    [Theory]
    [InlineData("ideal_large-default", 64)]
    [InlineData("ideal_mid-default", 64)]
    [InlineData("ideal_mid-minsec", 64)]
    [InlineData("ideal_mid-sec", 64)]
    [InlineData("ideal_side-default", 64)]
    [InlineData("ideal_side-minsec", 64)]
    [InlineData("ideal_side-sec", 64)]
    [InlineData("default-ratio_side-minsec", 60)]
    public void The_time_left_on_a_buff_is_no_count(string picture, int size)
    {
        var (width, height, bgra) = GoldenFrames.DecodePng(File.ReadAllBytes(RepoFiles.Fixture("cooldown-options", $"buffs_{picture}.png")));
        var frame = new CapturedFrame(width, height, width * 4, bgra, default);
        foreach (var y in new[] { 6, 80 }.Where(y => y + size <= height))
        {
            for (var x = 12; x + size <= width; x += size)
            {
                var read = ChargeCountReader.Look(frame, x, y, size);
                Assert.False(read.AtLeft, $"{x}, {y}: {read}");
            }
        }
    }

    [Fact]
    public void Whole_minutes_on_long_buffs_are_no_count()
    {
        var frame = GoldenFrames.Load("03_720p_boss-bar_buff-timers.png");
        for (var x = 842; x < 1240; x += 32)
        {
            var read = ChargeCountReader.Look(frame, x, 78, 32);
            Assert.False(read.AtLeft, $"{x}: {read}");
        }
    }

    public static TheoryData<string, string> OtherNumbers() => new()
    {
        { "corner", "yellow to red" }, { "corner", "white" }, { "bind", "yellow" }, { "bind", "white" },
    };

    [Theory]
    [MemberData(nameof(OtherNumbers))]
    public void No_number_of_the_games_other_fonts_is_a_count(string font, string colour)
    {
        // White in the bind's font was never seen; only its larger size tells it apart then.
        var glyphs = font == "corner" ? CountdownGlyphs.Corner : CountdownGlyphs.Debuff;
        var (top, gap) = font == "corner" ? (21, 1) : (22, 1);
        var texts = Enumerable.Range(0, 200).Select(n => n.ToString(CultureInfo.InvariantCulture));
        if (font == "corner")
        {
            texts = texts.Concat(Enumerable.Range(60, 240).Select(s => $"{s / 60}:{s % 60:00}"));
        }
        var misread = new List<string>();
        foreach (var text in texts)
        {
            foreach (var cell in new[] { (2, 0), (7, 0), (12, 0) })
            {
                var icon = Background(cell);
                Write(icon, text, glyphs, 2, top, gap, colour);
                var read = ChargeCountReader.Look(Frame(icon), 0, 0, 32);
                if (read.AtLeft)
                {
                    misread.Add($"{text} as {read.Value} on {cell}");
                }
            }
        }
        Assert.Empty(misread);
    }

    // The digits with a black outline.
    private static void Write(
        byte[] icon, string text, IReadOnlyList<(char Character, string[] Rows)> glyphs, int left, int top, int gap, string colour)
    {
        var fill = new HashSet<(int X, int Y)>();
        foreach (var character in text)
        {
            var rows = glyphs.First(g => g.Character == character).Rows;
            fill.UnionWith(from y in Enumerable.Range(0, rows.Length) from x in Enumerable.Range(0, rows[y].Length) where rows[y][x] != '.' select (left + x, top + y));
            left += rows[0].Length + gap;
        }
        void Set(int x, int y, (byte B, byte G, byte R) c)
        {
            if (x is >= 0 and < 32 && y is >= 0 and < 32)
            {
                (icon[((y * 32) + x) * 4], icon[(((y * 32) + x) * 4) + 1], icon[(((y * 32) + x) * 4) + 2]) = c;
            }
        }
        foreach (var (x, y) in fill)
        {
            for (var i = 0; i < 9; i++)
            {
                Set(x - 1 + (i % 3), y - 1 + (i / 3), default);
            }
        }
        foreach (var (x, y) in fill)
        {
            Set(x, y, colour switch
            {
                "white" => (255, 255, 255),
                "yellow" => (0, (byte)(y > top + 3 ? 150 : 220), 255),
                _ => (0, (byte)(220 - ((y - top) * 20)), 255),
            });
        }
    }

    // On a quickslot and in the buff bar

    private const int Width = 200, Height = 80;

    private static CapturedFrame Screen(byte[] icon, double seconds, int x = 40, int y = 20)
    {
        var pixels = new byte[Width * Height * 4];
        for (var row = 0; row < 32; row++)
        {
            icon.AsSpan(row * 32 * 4, 32 * 4).CopyTo(pixels.AsSpan((((y + row) * Width) + x) * 4));
        }
        return new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(seconds));
    }

    /// <summary>An icon with art at the right that is a little like a 1, which alone is read as one.</summary>
    private static byte[] IconWithArtLikeAOne()
    {
        var icon = Background((13, 0));
        for (var y = 20; y <= 30; y++)
        {
            for (var x = 24; x <= 28; x++)
            {
                icon.AsSpan(((y * 32) + x) * 4, 3).Fill((byte)(x == 26 ? 200 : 60));
            }
        }
        return icon;
    }

    [Fact]
    public void A_slot_with_its_count_at_the_left_follows_it_down_to_zero()
    {
        var icon = IconWithArtLikeAOne();
        Assert.Equal(1, ChargeCountReader.Read(Frame(icon), 0, 0, 32)); // as it always was
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32), null)]);
        var events = new Recorder();
        var looks = 0;
        foreach (var shown in new[] { WithCountAtLeft(icon, "quickslot-3-140948", 4), WithCountAtLeft(icon, "quickslot-2-140955", 4), WithCountAtLeft(icon, "quickslot-1-140959", 4), icon })
        {
            for (var i = 0; i < 4; i++, looks++)
            {
                detector.Process(Screen(shown, looks * 0.1), events);
            }
        }

        Assert.Equal([3, 2, 1, 0], events.Counts);
    }

    [Fact]
    public void Each_step_down_of_a_count_at_the_left_is_a_use_also_the_last()
    {
        var icon = Background((12, 0));
        var detector = new ChargeSlotDetector(Width, Height, [("damage-graph-1", new QuickslotBox(40, 20, 32, 32), 3)]);
        var events = new Recorder();
        var looks = 0;
        foreach (var shown in new[] { WithCountAtLeft(icon, "buff-3-141043", 4), WithCountAtLeft(icon, "buff-2-141038", 4), WithCountAtLeft(icon, "buff-1-141029", 4), icon })
        {
            for (var i = 0; i < 30; i++, looks++)
            {
                detector.Process(Screen(shown, looks * 0.1), events);
            }
        }

        Assert.Equal([3, 6, 9], events.Uses.Select(u => Math.Round(u, 1)));
    }

    [Theory]
    [InlineData("buff-7-141101")] // boxed while it showed 7
    [InlineData(null)] // boxed without a number
    public void A_buff_with_its_count_at_the_left_is_found_whatever_its_count(string? boxedWith)
    {
        foreach (var cell in Backgrounds)
        {
            var icon = Background(cell);
            var template = BuffIconTemplate.FromBgra(
                "charge-1", ["buff-bar"], 32, 32, boxedWith is null ? icon : WithCountAtLeft(icon, boxedWith, 4), hasCount: true);
            Assert.Equal(boxedWith is not null, template.CountAtLeft);
            var detector = new BuffBarDetector(Width, Height, new BuffSearchRegion(0, 0, Width, Height), null, [template]);
            var events = new Recorder();
            var looks = 0;
            foreach (var file in new[] { "buff-12-141123", "buff-14-141131", "buff-8-141106" })
            {
                for (var i = 0; i < 4; i++, looks++)
                {
                    detector.Process(Screen(WithCountAtLeft(icon, file, 4), looks * 0.1, 100, 30), events);
                }
            }
            Assert.True(events.Counts is [12, 14, 8], $"{cell}: {string.Join(' ', events.Counts)}");
        }
    }

    private sealed class Recorder : IEventPublisher
    {
        public List<int> Counts { get; } = [];

        public List<double> Uses { get; } = [];

        public void Publish(IOverlayEvent evt)
        {
            if (evt is ChargeCountRead count)
            {
                Counts.Add(count.Count);
            }
            if (evt is ChargeUsed use)
            {
                Uses.Add(use.Timestamp.TotalSeconds);
            }
        }
    }
}
