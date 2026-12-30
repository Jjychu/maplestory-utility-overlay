using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Quickslot;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// The number on a buff or skill in each way the game can show it. The golden screenshots (all "Middle, Large") must read as
/// they did; the other ways are drawn here with the game's shapes and colours at 1440p Ideal (2x).
/// </summary>
public class IconNumberReaderTests
{
    private const int Size = 64;
    private const int IconAt = 40;

    public static TheoryData<string, int, int, int[]> Rows => CountdownReaderTests.Rows;

    [Theory]
    [MemberData(nameof(Rows))]
    public void Buffs_on_the_golden_screenshots_read_as_before(string screenshot, int size, int y, int[] icons)
    {
        var frame = GoldenFrames.Load(CountdownReaderTests.ScreenshotName(screenshot));
        for (var i = 0; i < icons.Length; i += 2)
        {
            var read = new IconNumberReader(onSkill: false).Read(frame, icons[i], y, size);
            Assert.Equal((icons[i], icons[i + 1]), (icons[i], (int)(read.Time?.TotalSeconds ?? 0)));
        }
    }

    [Theory]
    [InlineData("01", "default", "L15")]
    [InlineData("02", "default", "L15")]
    [InlineData("03", "default", "L15")]
    [InlineData("04", "default", "L15")]
    [InlineData("08", "ideal", "L15")]
    [InlineData("09", "ideal", "L15")]
    [InlineData("10", "default", "L15")]
    [InlineData("12", "ideal", "L15")]
    [InlineData("14", "ideal", "L15")]
    [InlineData("15", "ideal", "L15")]
    [InlineData("16", "default", "R15")]
    [InlineData("17", "default", "L8")]
    [InlineData("18", "default", "R15")]
    [InlineData("20", "default", "R15")]
    [InlineData("21", "default", "R15")]
    [InlineData("22", "default", "L8")]
    [InlineData("23", "ideal", "R15")]
    [InlineData("24", "ideal", "L8")]
    [InlineData("25", "default", "R15")]
    [InlineData("26", "default", "R15")]
    [InlineData("27", "default", "R15")]
    [InlineData("28", "default", "L8")]
    [InlineData("30", "ideal", "L15")]
    [InlineData("36", "ideal", "L15")]
    public void Skills_on_the_golden_screenshots_read_as_before(string screenshot, string uiScale, string layout)
    {
        var frame = GoldenFrames.Load(CountdownReaderTests.ScreenshotName(screenshot));
        var columns = int.Parse(layout[1..]);
        var grid = UiLayout.Quickslots(
            new PixelSize(frame.Width, frame.Height), uiScale, new(layout[0] == 'R' ? QuickslotAlignment.Right : QuickslotAlignment.Left, columns))!;
        for (var cell = 0; cell < UiLayout.QuickslotRows * columns; cell++)
        {
            var box = grid.Cell(cell / columns, cell % columns);
            var large = new CountdownReader().Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, box.X, box.Y, box.Width);
            Assert.Equal((cell, new IconNumber(large, null, false)), (cell, new IconNumberReader(onSkill: true).Read(frame, box.X, box.Y, box.Width)));
        }
    }

    // "Middle, Normal". 1:08 is one the large font's reader took for a 4.
    [Theory]
    [InlineData("1:08", 68)]
    [InlineData("1:46", 106)]
    [InlineData("108", 108)]
    [InlineData("59", 59)]
    [InlineData("237", 237)]
    [InlineData("4", 4)]
    public void Small_in_the_middle(string text, int seconds)
    {
        foreach (var onSkill in new[] { false, true })
        {
            var read = Read(Draw(text, CountdownLayout.CenteredSmall), onSkill);
            Assert.Equal(new IconNumber(TimeSpan.FromSeconds(seconds), null, false), read);
        }
    }

    // "Side, Normal": top right on a skill, bottom left on a buff.
    [Theory]
    [InlineData("1:35", 95)]
    [InlineData("3:04", 184)]
    [InlineData("190", 190)]
    [InlineData("47", 47)]
    [InlineData("26", 26)]
    [InlineData("8", 8)]
    [InlineData("1", 1)]
    public void Small_in_the_corner(string text, int seconds)
    {
        var expected = new IconNumber(TimeSpan.FromSeconds(seconds), null, true);
        Assert.Equal(expected, Read(Draw(text, CountdownLayout.SkillCorner), onSkill: true));
        Assert.Equal(expected, Read(Draw(text, CountdownLayout.BuffCorner), onSkill: false));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    [InlineData("29")]
    public void White_minutes_are_never_a_time(string text)
    {
        var expected = new IconNumber(null, int.Parse(text), true);
        Assert.Equal(expected, Read(Draw(text, CountdownLayout.SkillMinutes), onSkill: true));
        Assert.Equal(expected, Read(Draw(text, CountdownLayout.BuffMinutes), onSkill: false));
        Assert.Equal(TimeSpan.FromMinutes(int.Parse(text)), expected.AtLeast);
    }

    // Part of a digit at the open end covered: the right time or none, never a shorter one.
    [Theory]
    [InlineData("135", 135)]
    [InlineData("47", 47)]
    [InlineData("1:35", 95)]
    [InlineData("3:04", 184)]
    [InlineData("280", 280)]
    public void A_corner_number_with_a_damaged_digit_at_its_open_end_is_not_a_shorter_one(string text, int seconds)
    {
        var right = new IconNumber(TimeSpan.FromSeconds(seconds), null, true);
        for (var rows = 5; rows <= 8; rows++)
        {
            Assert.Contains(Read(Draw(text, CountdownLayout.SkillCorner, 0, rows), onSkill: true), new[] { right, default });
            Assert.Contains(Read(Draw(text, CountdownLayout.BuffCorner, text.Length - 1, rows), onSkill: false), new[] { right, default });
        }
    }

    // A long consumable shows white minutes, then its seconds from one minute down.
    [Fact]
    public void A_buff_publishes_nothing_for_white_minutes_and_its_seconds_after_them()
    {
        var events = new RecordingPublisher();
        var detector = Detector();
        Show(detector, events, Draw("2", CountdownLayout.BuffMinutes), 0, 5);
        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));

        Show(detector, events, Draw("59", CountdownLayout.BuffCorner), 5, 5);
        Assert.Equal(TimeSpan.FromSeconds(59), Assert.IsType<BuffTimerRead>(events.Events[^1]).Remaining);

        Show(detector, events, Draw("58", CountdownLayout.Centered), 10, 5);
        Assert.Equal(TimeSpan.FromSeconds(58), Assert.IsType<BuffTimerRead>(events.Events[^1]).Remaining);
        Assert.Equal(3, events.Events.Count);
    }

    // The saved picture has its number in the middle and the screen in the corner.
    [Theory]
    [InlineData("3:04", 184)]
    [InlineData("47", 47)]
    public void A_buff_saved_with_its_number_in_the_middle_is_found_with_it_in_the_corner(string text, int seconds)
    {
        var events = new RecordingPublisher();
        Show(Detector(), events, Draw(text, CountdownLayout.BuffCorner), 0, 5);

        Assert.Collection(
            events.Events,
            e => Assert.IsType<BuffAppeared>(e),
            e => Assert.Equal(TimeSpan.FromSeconds(seconds), Assert.IsType<BuffTimerRead>(e).Remaining));
    }

    // Skills without a white flash (the burst) are told by the number alone.
    [Fact]
    public void A_burst_that_shows_white_minutes_is_cooling_and_they_are_no_time()
    {
        var events = new RecordingPublisher();
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("burst", new QuickslotBox(IconAt, IconAt, Size, Size))])));
        Show(detector, events, Art(1), 0, 5);
        Show(detector, events, Draw("1", CountdownLayout.SkillMinutes, art: 0.6), 5, 5);
        Assert.Equal(1, events.Events.OfType<CooldownMinutesRead>().First().Minutes);
        events.Events.RemoveAll(e => e is CooldownMinutesRead);
        Assert.Equal([typeof(SkillSeenReady), typeof(SkillUsed)], events.Events.Select(e => e.GetType()));

        Show(detector, events, Draw("59", CountdownLayout.SkillCorner, art: 0.6), 10, 5);
        Assert.Equal(TimeSpan.FromSeconds(59), Assert.IsType<CooldownRead>(events.Events[^1]).Remaining);

        Show(detector, events, Art(1), 15, 5);
        Assert.IsType<SkillReady>(events.Events[^1]);
        Assert.Equal(4, events.Events.Count);
    }

    [Theory]
    [InlineData("5", false, "1", true, true)]
    [InlineData("1", true, "2", true, true)]
    [InlineData("1", true, "95", false, false)] // 1 is 1:00 to 1:59: only the format was changed
    [InlineData("2", true, "1", true, false)]
    [InlineData("1", true, "59", false, false)]
    public void White_minutes_going_up_are_a_use_only_when_the_time_must_have_gone_up(string from, bool fromMinutes, string to, bool toMinutes, bool use)
    {
        var events = new RecordingPublisher();
        var detector = new CooldownRestartDetector(
            new QuickslotWatchConfig([new WatchedQuickslotCell("skill", new QuickslotBox(IconAt, IconAt, Size, Size))]));
        Show(detector, events, Draw(from, fromMinutes ? CountdownLayout.SkillMinutes : CountdownLayout.SkillCorner), 0, 8);
        Show(detector, events, Draw(to, toMinutes ? CountdownLayout.SkillMinutes : CountdownLayout.SkillCorner), 8, 8);

        Assert.Equal(use ? 1 : 0, events.Events.OfType<CooldownRestarted>().Count());
    }

    private static BuffBarDetector Detector()
    {
        var saved = Draw("33", CountdownLayout.Centered);
        var icon = BuffIconTemplate.FromBgra(
            "buff", [KnownRegions.BuffBar], Size, Size, saved.AsSpan((IconAt * Width + IconAt) * 4), Width * 4, hasCountdown: true);
        return new BuffBarDetector(Width, Width, new BuffSearchRegion(20, 20, 120, 110), null, [icon]);
    }

    private const int Width = 160;

    private static CapturedFrame Frame(byte[] bgra, TimeSpan at = default) => new(Width, Width, Width * 4, bgra, at);

    private static IconNumber Read(byte[] bgra, bool onSkill) => new IconNumberReader(onSkill).Read(Frame(bgra), IconAt, IconAt, Size);

    private static void Show(IDetector detector, RecordingPublisher events, byte[] bgra, int from, int frames)
    {
        for (var i = from; i < from + frames; i++)
        {
            detector.Process(Frame(bgra, TimeSpan.FromSeconds(i / 15.0)), events);
        }
    }

    /// <summary>A 2x icon with grey-green art, a light frame and nothing on it.</summary>
    private static byte[] Art(double brightness)
    {
        var frame = new byte[Width * Width * 4];
        var random = new Random(7);
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var edge = x is 0 or 31 || y is 0 or 31;
                var level = edge ? 0 : (60 + random.Next(120)) * brightness;
                Put(frame, x, y, ((byte)(level * 0.7), (byte)level, (byte)(level * 0.8)));
            }
        }
        return frame;
    }

    private static readonly int[] CornerColours = [0xffdd44, 0xffcc44, 0xffbb44, 0xffbb33, 0xee9933, 0xee8822, 0xee6622, 0xdd4411, 0xdd1100];
    private static readonly int[] WhiteColours = [0xffffff, 0xffffff, 0xffffff, 0xffffff, 0xeeffff, 0xddeeff, 0xbbddff, 0xaaccff, 0x99ccff];

    /// <summary>The icon with a number on it where and as the layout has it, each digit outlined in black.</summary>
    /// <param name="damaged">Index of a character that only has its first <paramref name="rows"/> rows.</param>
    private static byte[] Draw(string text, CountdownLayout layout, int damaged = -1, int rows = 9, double art = 1)
    {
        var frame = Art(art);
        var glyphs = text.Select(c => layout.Font.First(g => g.Character == c).Rows).ToList();
        var gaps = Enumerable.Range(1, text.Length - 1).Select(i => text[i] == ':' || text[i - 1] == ':' ? 3 : 2).ToList();
        var width = glyphs.Sum(g => g[0].Length) + gaps.Sum();
        var left = layout.RightAligned ? 30 - width : layout.LeftAligned ? 0 : 16 - width / 2;
        var fill = new List<(int X, int Y, int Row)>();
        for (var i = 0; i < glyphs.Count; i++)
        {
            for (var row = 0; row < glyphs[i].Length; row++)
            {
                for (var x = 0; x < glyphs[i][row].Length; x++)
                {
                    if (glyphs[i][row][x] >= '5' && !(i == damaged && row >= rows))
                    {
                        fill.Add((left + x, layout.DigitsTop + row, row));
                    }
                }
            }
            left += glyphs[i][0].Length + (i < gaps.Count ? gaps[i] : 0);
        }
        foreach (var (x, y, _) in fill)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    Put(frame, x + dx, y + dy, (0, 0, 0));
                }
            }
        }
        foreach (var (x, y, row) in fill)
        {
            var colour = layout.Ink switch
            {
                CountdownInk.YellowToRed => CornerColours[row],
                CountdownInk.White => WhiteColours[row],
                _ => 0xffdd00,
            };
            Put(frame, x, y, ((byte)colour, (byte)(colour >> 8), (byte)(colour >> 16)));
        }
        return frame;
    }

    private static void Put(byte[] frame, int x, int y, (byte B, byte G, byte R) colour)
    {
        for (var py = IconAt + 2 * y; py < IconAt + 2 * y + 2; py++)
        {
            for (var px = IconAt + 2 * x; px < IconAt + 2 * x + 2; px++)
            {
                var i = (py * Width + px) * 4;
                (frame[i], frame[i + 1], frame[i + 2], frame[i + 3]) = (colour.B, colour.G, colour.R, 255);
            }
        }
    }
}
