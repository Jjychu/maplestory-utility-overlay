using MapleOverlay.Core.Detection;

namespace MapleOverlay.Core.Tests;

public class CapturedFrameTests
{
    [Fact]
    public void Accepts_a_buffer_that_fits()
    {
        var pixels = new byte[2 * 3 * 4];

        var frame = new CapturedFrame(2, 3, 8, pixels, TimeSpan.FromSeconds(1));

        Assert.Equal(2, frame.Width);
        Assert.Equal(3, frame.Height);
        Assert.Equal(8, frame.Stride);
        Assert.Equal(TimeSpan.FromSeconds(1), frame.Timestamp);
    }

    [Fact]
    public void Accepts_padded_rows_without_padding_after_the_last_row()
    {
        // stride 12 (4 bytes padding per row); last row needs only width * 4 bytes.
        var pixels = new byte[12 * 2 + 8];

        var frame = new CapturedFrame(2, 3, 12, pixels, TimeSpan.Zero);

        Assert.Equal(12, frame.Stride);
    }

    [Theory]
    [InlineData(0, 1, 4, 4)]
    [InlineData(1, 0, 4, 4)]
    [InlineData(2, 1, 4, 8)]
    public void Rejects_bad_sizes(int width, int height, int stride, int bufferLength)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CapturedFrame(width, height, stride, new byte[bufferLength], TimeSpan.Zero));
    }

    [Fact]
    public void Rejects_a_buffer_that_is_too_small()
    {
        Assert.Throws<ArgumentException>(() => new CapturedFrame(2, 2, 8, new byte[15], TimeSpan.Zero));
    }
}
