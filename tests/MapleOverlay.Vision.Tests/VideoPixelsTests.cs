using MapleOverlay.Core;

namespace MapleOverlay.Vision.Tests;

public class VideoPixelsTests
{
    [Theory]
    [InlineData(false, false, 235, 128, 128, 255, 255, 255)] // white
    [InlineData(false, false, 16, 128, 128, 0, 0, 0)] // black
    [InlineData(false, true, 255, 128, 128, 255, 255, 255)]
    [InlineData(false, true, 16, 128, 128, 16, 16, 16)]
    [InlineData(false, false, 63, 102, 240, 255, 0, 0)] // red by BT.709
    [InlineData(true, false, 81, 90, 240, 255, 0, 0)] // red by BT.601
    [InlineData(false, false, 173, 42, 26, 0, 255, 0)] // green
    [InlineData(false, false, 32, 240, 118, 0, 0, 255)] // blue
    public void Turns_video_colours_into_the_games(bool bt601, bool full, byte level, byte blue, byte red, int r, int g, int b)
    {
        byte[] nv12 = [level, level, level, level, blue, red];
        var (bgra, luma) = (new byte[16], new byte[4]);

        new VideoPixels(bt601, full).Fill(nv12, 2, 2, 0, 0, 2, bgra, luma, new ClientRect(0, 0, 2, 2));

        for (var i = 0; i < 16; i += 4)
        {
            Assert.InRange(bgra[i + 2], r - 3, r + 3);
            Assert.InRange(bgra[i + 1], g - 3, g + 3);
            Assert.InRange(bgra[i], b - 3, b + 3);
            Assert.Equal(255, bgra[i + 3]);
        }
    }

    [Fact]
    public void Leaves_out_the_padding_and_what_was_not_asked_for()
    {
        // A 4 x 4 frame at (2, 2) of an 8 x 8 picture whose rows are 10 bytes apart. Every brightness is its place.
        var nv12 = new byte[10 * 12];
        Array.Fill(nv12, (byte)128, 80, 40);
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                nv12[(y * 10) + x] = (byte)((y * 10) + x);
            }
        }
        var (bgra, luma) = (new byte[64], new byte[16]);

        new VideoPixels(isBt601: false, isFullRange: true).Fill(nv12, 10, 8, 2, 2, 4, bgra, luma, new ClientRect(1, 2, 2, 1));

        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 0, 0, 43, 44, 0, 0, 0, 0, 0], luma);
        Assert.Equal([43, 43, 43, 255], bgra[36..40]);
        Assert.Equal(0, bgra[32]);
    }
}
