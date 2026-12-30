using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision;

/// <summary>
/// Turns decoded pictures of a video (NV12: a row of brightness for every row, then one of blue and red values for every
/// two) into what the detectors read, <see cref="CapturedFrame.Pixels"/> and <see cref="CapturedFrame.Luma"/>.
/// </summary>
public sealed class VideoPixels
{
    private readonly int[] _level = new int[256];
    private readonly int[] _blue = new int[256];
    private readonly int[] _blueInGreen = new int[256];
    private readonly int[] _redInGreen = new int[256];
    private readonly int[] _red = new int[256];

    /// <param name="isBt601">Whether the colours were made by BT.601 instead of BT.709.</param>
    /// <param name="isFullRange">Whether brightness goes from 0 to 255 instead of 16 to 235.</param>
    public VideoPixels(bool isBt601, bool isFullRange)
    {
        var (kr, kb) = isBt601 ? (0.299, 0.114) : (0.2126, 0.0722);
        var kg = 1 - kr - kb;
        var colour = isFullRange ? 1 : 255 / 224.0;
        for (var i = 0; i < 256; i++)
        {
            _level[i] = (int)Math.Round(Math.Clamp(isFullRange ? i : (i - 16) * 255 / 219.0, 0, 255));
            var value = (i - 128) * colour;
            _blue[i] = (int)Math.Round(2 * (1 - kb) * value);
            _red[i] = (int)Math.Round(2 * (1 - kr) * value);
            _blueInGreen[i] = (int)Math.Round(-2 * (1 - kb) * kb / kg * value);
            _redInGreen[i] = (int)Math.Round(-2 * (1 - kr) * kr / kg * value);
        }
    }

    /// <summary>Fills one part of a frame.</summary>
    /// <param name="nv12">The whole decoded picture.</param>
    /// <param name="stride">Bytes from one of its rows to the next.</param>
    /// <param name="rows">Its rows of brightness, after which the colours start.</param>
    /// <param name="left">Where the frame starts in it; even, as is <paramref name="top"/>.</param>
    /// <param name="width">The frame's width.</param>
    /// <param name="bgra">The frame's pixels, without gaps between rows.</param>
    /// <param name="luma">The frame's brightness.</param>
    /// <param name="part">What to fill, inside the frame.</param>
    public void Fill(ReadOnlySpan<byte> nv12, int stride, int rows, int left, int top, int width, Span<byte> bgra, Span<byte> luma, ClientRect part)
    {
        for (var y = part.Y; y < part.Bottom; y++)
        {
            var source = nv12.Slice(((top + y) * stride) + left, width);
            var colours = nv12.Slice(((rows + ((top + y) / 2)) * stride) + left, (width + 1) & ~1);
            var levels = luma.Slice(y * width, width);
            var pixels = bgra.Slice(y * width * CapturedFrame.BytesPerPixel, width * CapturedFrame.BytesPerPixel);
            for (var x = part.X; x < part.Right; x++)
            {
                var level = _level[source[x]];
                var (blue, red) = (colours[x & ~1], colours[x | 1]);
                var i = x * CapturedFrame.BytesPerPixel;
                levels[x] = (byte)level;
                pixels[i] = (byte)Math.Clamp(level + _blue[blue], 0, 255);
                pixels[i + 1] = (byte)Math.Clamp(level + _blueInGreen[blue] + _redInGreen[red], 0, 255);
                pixels[i + 2] = (byte)Math.Clamp(level + _red[red], 0, 255);
                pixels[i + 3] = 255;
            }
        }
    }
}
