using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// The orange frame the game draws over a quickslot while the charge just used has casts left. It is whole after each cast and
/// drains as the time for the next one runs out; most casts also change the picture in it. It covers part of the number.
/// </summary>
/// <param name="Left">The share of the frame that is left: 1 is whole, 0 none.</param>
/// <param name="Picture">The icon inside the frame, without the key's name and the number.</param>
internal readonly record struct CastFrame(double Left, byte[] Picture)
{
    /// <summary>From here on the frame is whole.</summary>
    public const double Whole = 0.95;

    /// <summary>With less than this there is no frame: some icons have pixels like it, 0.04 on the fixtures.</summary>
    public const double Least = 0.1;

    // In pixels of an icon of 32: the corners are round, and the picture is clear of the frame on all sides.
    private const int Size = 32, Corner = 4, PictureFrom = 6, PictureTo = 26;

    public bool IsThere => Left >= Least;

    public bool IsWhole => Left >= Whole;

    public static CastFrame Read(CapturedFrame frame, QuickslotBox box)
    {
        var pixels = new Pixels(frame, box);
        double left = 0;
        foreach (var (dx, dy) in Nearby)
        {
            left = Math.Max(left, Share(pixels, dx, dy));
        }
        return new CastFrame(left, left >= Least ? PictureOf(pixels) : []);
    }

    /// <summary>
    /// Whether two pictures are of the same cast. On the recording the same one is always pixel for pixel the same, and
    /// two different ones are 90 to 104 apart on average.
    /// </summary>
    public static bool IsSame(byte[] a, byte[] b)
    {
        long apart = 0;
        for (var i = 0; i < a.Length; i++)
        {
            apart += Math.Abs(a[i] - b[i]);
        }
        return apart <= 30L * a.Length;
    }

    // A computed cell can be a pixel off the game's own.
    private static readonly (int X, int Y)[] Nearby = [(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)];

    // From the edge inwards the frame is orange, then white: an icon's own edge is black, then grey.
    private static double Share(Pixels pixels, int dx, int dy)
    {
        var found = 0;
        for (var i = Corner; i < Size - Corner; i++)
        {
            found += IsFrame(pixels, i + dx, dy, 0, 1) + IsFrame(pixels, i + dx, Size - 1 + dy, 0, -1)
                + IsFrame(pixels, dx, i + dy, 1, 0) + IsFrame(pixels, Size - 1 + dx, i + dy, -1, 0);
        }
        return found / (4.0 * (Size - (2 * Corner)));
    }

    private static int IsFrame(Pixels pixels, int x, int y, int inX, int inY)
    {
        var (b, g, r) = pixels.At(x, y);
        // Not the yellow (170 of green) of the frame that flashes for 0.2 s as a cooldown begins.
        if (r < 200 || g is < 40 or > 130 || b > 110)
        {
            return 0;
        }
        // Half a pixel to either side as well: on icons larger than 32 the white line isn't always where it should be.
        return IsWhite(pixels.At(x + inX, y + inY)) || IsWhite(pixels.At(x + (inX * 0.5), y + (inY * 0.5))) || IsWhite(pixels.At(x + (inX * 1.5), y + (inY * 1.5))) ? 1 : 0;
    }

    private static bool IsWhite((byte B, byte G, byte R) pixel) => Math.Min(pixel.B, Math.Min(pixel.G, pixel.R)) >= 150;

    private static byte[] PictureOf(Pixels pixels)
    {
        var picture = new List<byte>((PictureTo - PictureFrom) * (PictureTo - PictureFrom) * 3);
        for (var y = PictureFrom; y < PictureTo; y++)
        {
            for (var x = PictureFrom; x < PictureTo; x++)
            {
                if ((x < 14 && y < 12) || (x >= 17 && y >= 17))
                {
                    continue; // the key's name, the number
                }
                var (b, g, r) = pixels.At(x, y);
                picture.Add(b);
                picture.Add(g);
                picture.Add(r);
            }
        }
        return [.. picture];
    }

    /// <summary>The pixels of a cell as if it were 32 wide.</summary>
    private readonly struct Pixels(CapturedFrame frame, QuickslotBox box)
    {
        public (byte B, byte G, byte R) At(double x, double y)
        {
            var column = box.X + (int)Math.Floor((x + 0.5) * box.Width / Size);
            var row = box.Y + (int)Math.Floor((y + 0.5) * box.Height / Size);
            if (column < 0 || row < 0 || column >= frame.Width || row >= frame.Height)
            {
                return default;
            }
            var pixel = frame.Pixels.Span.Slice((row * frame.Stride) + (column * CapturedFrame.BytesPerPixel), 3);
            return (pixel[0], pixel[1], pixel[2]);
        }
    }
}
