using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BuffBar;

public class IconOutlineTests
{
    /// <summary>The count as it was before running sums: <see cref="IconOutline.IsAt"/> at every position.</summary>
    private static int Reference(ReadOnlySpan<byte> bgra, int stride, int left, int top, int width, int height, int size)
    {
        var found = new List<(int X, int Y)>();
        var apart = size * 4 / 5;
        for (var y = top; y <= top + height - size; y++)
        {
            for (var x = left; x <= left + width - size; x++)
            {
                var i = y * stride + (x + size / 2) * 4;
                var grey = (bgra[i] * 114 + bgra[i + 1] * 587 + bgra[i + 2] * 299) / 1000;
                if (grey >= 60 || found.Any(f => Math.Abs(f.X - x) < apart && Math.Abs(f.Y - y) < apart)
                    || !IconOutline.IsAt(bgra, stride, x, y, size))
                {
                    continue;
                }
                found.Add((x, y));
            }
        }
        return found.Count;
    }

    [Theory]
    [InlineData("03", 32)] // 720p, buff bar with timers
    [InlineData("09", 64)] // 1440p Ideal
    [InlineData("20", 45)] // 1080p Default (a scale that isn't whole)
    [InlineData("26", 60)] // 1440p Default
    public void Counts_the_same_icons_as_looking_at_every_position(string screenshot, int size)
    {
        var frame = GoldenFrames.Load(CountdownReaderTests.ScreenshotName(screenshot));
        var span = frame.Pixels.Span;
        var (left, height) = (frame.Width / 2, frame.Height / 4);

        var count = IconOutline.Count(span, frame.Stride, left, 0, frame.Width - left, height, size);

        Assert.Equal(Reference(span, frame.Stride, left, 0, frame.Width - left, height, size), count);
        Assert.True(count > 0);
    }

    [Fact]
    public void A_reused_scratch_gives_the_counts_a_fresh_one_does_whatever_it_held_before()
    {
        var frame = GoldenFrames.Load(CountdownReaderTests.ScreenshotName("09"));
        var span = frame.Pixels.Span;
        var scratch = new IconOutline.Scratch();
        // A big area first fills the tables with other sums, then smaller and shifted ones must not see them.
        var areas = new[]
        {
            (Left: frame.Width / 2, Top: 0, Width: frame.Width / 2, Height: frame.Height / 4),
            (Left: frame.Width / 2 + 7, Top: 3, Width: 300, Height: 120),
            (Left: frame.Width / 2, Top: 0, Width: frame.Width / 2, Height: frame.Height / 4),
            (Left: frame.Width - 500, Top: 0, Width: 500, Height: 90),
        };
        foreach (var a in areas)
        {
            Assert.Equal(
                IconOutline.Count(span, frame.Stride, a.Left, a.Top, a.Width, a.Height, 64),
                IconOutline.Count(span, frame.Stride, a.Left, a.Top, a.Width, a.Height, 64, scratch));
        }
    }

    [Fact]
    public void A_black_area_has_no_icons()
    {
        const int width = 400, height = 100;
        var black = new byte[width * height * 4];
        Assert.Equal(0, IconOutline.Count(black, width * 4, 0, 0, width, height, 32));
    }
}
