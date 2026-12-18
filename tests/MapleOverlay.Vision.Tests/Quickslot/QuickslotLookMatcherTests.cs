using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Quickslot;
using Xunit.Abstractions;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// Telling the two looks of a slot apart from the cell's picture, on cells cropped from the golden screenshots (the
/// real game has no pair showing one skill in two looks, so a "look" here is another cell's picture).
/// </summary>
public class QuickslotLookMatcherTests(ITestOutputHelper output)
{
    internal const string Rest720 = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    internal const string Cooldowns720 = "03_720p_boss-bar_buff-timers.png";
    internal const string Rest1440 = "14_1440p_quickslots-at-rest_favorites-no-fatal.png";
    internal const string Cooldowns1440 = "08_1440p_no-boss-bar_cooldowns_buff-timers.png";

    /// <summary>The 30 cells of the 15-column bar at 720p (32 px cells on a 35 px pitch).</summary>
    internal static IEnumerable<QuickslotBox> Bar720() =>
        Enumerable.Range(0, 2).SelectMany(row => Enumerable.Range(0, 15).Select(col => new QuickslotBox(709 + 35 * col, 640 + 35 * row, 32, 32)));

    internal static IEnumerable<QuickslotBox> Bar1440() =>
        Enumerable.Range(0, 2).SelectMany(row => Enumerable.Range(0, 15).Select(col => new QuickslotBox(1420 + 70 * col, 1280 + 70 * row, 64, 64)));

    internal static TemplateImageData Crop(CapturedFrame frame, QuickslotBox box)
    {
        var bytes = new byte[box.Width * box.Height * 4];
        for (var y = 0; y < box.Height; y++)
        {
            frame.Pixels.Span.Slice((box.Y + y) * frame.Stride + box.X * 4, box.Width * 4).CopyTo(bytes.AsSpan(y * box.Width * 4));
        }
        return new TemplateImageData(box.Width, box.Height, bytes);
    }

    internal static float[] Grey(CapturedFrame frame, QuickslotBox box)
    {
        var grey = new float[box.Width * box.Height];
        GrayImage.ToGray(frame.Pixels.Span, frame.Stride, box.X, box.Y, box.Width, box.Height, grey);
        return grey;
    }

    // Cells holding an icon: the empty ones are flat and can't be told from anything.
    private static List<QuickslotBox> WithIcons(CapturedFrame rest, IEnumerable<QuickslotBox> bar) =>
        [.. bar.Where(b => Variance(Grey(rest, b)) > 50)];

    private static double Variance(float[] v)
    {
        var mean = v.Average();
        return v.Average(x => (x - mean) * (x - mean));
    }

    [Theory]
    [InlineData(Rest720, Cooldowns720, 720)]
    [InlineData(Rest1440, Cooldowns1440, 1440)]
    public void Every_cell_is_told_from_every_other_even_while_cooling(string rest, string seen, int height)
    {
        var restFrame = GoldenFrames.Load(rest);
        var seenFrame = GoldenFrames.Load(seen);
        var cells = WithIcons(restFrame, height == 720 ? Bar720() : Bar1440());
        int right = 0, wrong = 0, none = 0;
        foreach (var own in cells)
        {
            foreach (var alt in cells.Where(c => c != own))
            {
                // Both ways round, so it doesn't matter which is the main look.
                foreach (var swap in new[] { false, true })
                {
                    QuickslotLook[] looks = [new("own", Crop(restFrame, own)), new("alt", Crop(restFrame, alt))];
                    var matcher = new QuickslotLookMatcher(own.Width, own.Height, swap ? [looks[1], looks[0]] : looks);
                    var id = matcher.Pick(Grey(seenFrame, own), out _);
                    if (id == "own") { right++; }
                    else if (id is null) { none++; }
                    else { wrong++; }
                }
            }
        }
        output.WriteLine($"{height}p: {cells.Count} cells with icons; right {right}, none {none}, wrong {wrong}");
        Assert.Equal(0, wrong);
        Assert.True(right > (right + none) * 0.98, $"{none} of {right + none} not told apart");
    }

    [Fact]
    public void A_picture_scaled_to_another_UI_size_still_matches()
    {
        // The looks were saved at 1440p (64 px cells); the cell is read at 720p (32 px).
        var saved = GoldenFrames.Load(Rest1440);
        var now = GoldenFrames.Load(Rest720);
        var cells = Bar720().ToList();
        var big = Bar1440().ToList();
        var checkedCells = 0;
        for (var i = 0; i < cells.Count; i++)
        {
            if (Variance(Grey(now, cells[i])) < 50 || Variance(Grey(saved, big[i])) < 50)
            {
                continue;
            }
            var other = (i + 7) % cells.Count;
            var matcher = new QuickslotLookMatcher(32, 32, [
                new QuickslotLook("own", Crop(saved, big[i])), new QuickslotLook("alt", Crop(saved, big[other]))]);
            Assert.Equal("own", matcher.Pick(Grey(now, cells[i]), out _));
            checkedCells++;
        }
        Assert.True(checkedCells >= 10);
    }

    [Fact]
    public void A_look_without_a_picture_can_not_be_matched()
    {
        var frame = GoldenFrames.Load(Rest720);
        var box = Bar720().First(b => Variance(Grey(frame, b)) > 50);
        var matcher = new QuickslotLookMatcher(32, 32, [new QuickslotLook("own", Crop(frame, box)), new QuickslotLook("alt", null)]);

        Assert.False(matcher.CanTell);
        Assert.Null(matcher.Pick(Grey(frame, box), out _));
    }

    [Fact]
    public void A_flat_cell_matches_nothing()
    {
        var frame = GoldenFrames.Load(Rest720);
        var cells = Bar720().Where(b => Variance(Grey(frame, b)) > 50).Take(2).ToList();
        var matcher = new QuickslotLookMatcher(32, 32, [new QuickslotLook("a", Crop(frame, cells[0])), new QuickslotLook("b", Crop(frame, cells[1]))]);

        Assert.Null(matcher.Pick(new float[32 * 32], out _));
    }
}
