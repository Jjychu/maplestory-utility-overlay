using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// A zoomed look at the pixels around a point of the screenshot, with a pixel grid and the current box's outline, so the
/// player can see exactly which pixels are inside the box. Display only.
/// </summary>
internal sealed class MagnifierView : FrameworkElement
{
    private static Pen BoxPen => Frozen(new Pen(Theme.AccentColor.Brush, 2));
    private static readonly Pen GridPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), 1));
    private static readonly Pen CrossPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xA0, 0x4D, 0xA6, 0xFF)), 1));

    /// <summary>Side of the view in WPF units, in a large window.</summary>
    public const double ViewSize = 220;

    /// <summary>The smallest it gets: two units a pixel still fits the widest span (64 pixels).</summary>
    public const double MinViewSize = 130;

    /// <summary>The side for a screenshot area of this size: about a third of its shorter side.</summary>
    public static double SizeFor(double width, double height) =>
        Math.Clamp(Math.Round(Math.Min(width, height) * 0.32), MinViewSize, ViewSize);

    private BitmapSource? _image;
    private (int X, int Y) _center;
    private PixelRect? _box;

    public MagnifierView()
    {
        Width = ViewSize;
        Height = ViewSize;
        SnapsToDevicePixels = true;
        ClipToBounds = true; // the outline of a box bigger than the view would otherwise spill over the screenshot
    }

    public BitmapSource? Image
    {
        get => _image;
        set { _image = value; InvalidateVisual(); }
    }

    /// <summary>The pixel kept in the middle of the view.</summary>
    public (int X, int Y) Center
    {
        get => _center;
        set { _center = value; InvalidateVisual(); }
    }

    public PixelRect? Box
    {
        get => _box;
        set { _box = value; InvalidateVisual(); }
    }

    /// <summary>
    /// Pixels to show across, instead of fitting the box. For a box much bigger than the view (the game area), where fitting it
    /// would zoom out too far to see single pixels. Null fits the box.
    /// </summary>
    public int? FixedSpan
    {
        get => _fixedSpan;
        set { _fixedSpan = value; InvalidateVisual(); }
    }

    private int? _fixedSpan;

    protected override void OnRender(DrawingContext dc)
    {
        var size = Width;
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, size, size));
        if (_image is null)
        {
            return;
        }
        // Show the whole box and a margin when there is one, but never fewer than 24 pixels across.
        var span = _fixedSpan ?? MagnifierMath.PixelSpan(_box);
        var cell = MagnifierMath.CellSize(span, size);
        var n = (int)Math.Floor(size / cell); // pixels across the view
        var left = _center.X - n / 2;
        var top = _center.Y - n / 2;

        // The visible part of the image.
        var sx = Math.Max(left, 0);
        var sy = Math.Max(top, 0);
        var ex = Math.Min(left + n, _image.PixelWidth);
        var ey = Math.Min(top + n, _image.PixelHeight);
        if (ex > sx && ey > sy)
        {
            var part = new CroppedBitmap(_image, new Int32Rect(sx, sy, ex - sx, ey - sy));
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            dc.DrawImage(part, new Rect((sx - left) * cell, (sy - top) * cell, (ex - sx) * cell, (ey - sy) * cell));
        }
        if (cell >= 6)
        {
            for (var i = 0; i <= n; i++)
            {
                dc.DrawLine(GridPen, new Point(i * cell, 0), new Point(i * cell, n * cell));
                dc.DrawLine(GridPen, new Point(0, i * cell), new Point(n * cell, i * cell));
            }
        }
        if (_box is { } box)
        {
            dc.DrawRectangle(null, BoxPen, new Rect((box.X - left) * cell, (box.Y - top) * cell, box.Width * cell, box.Height * cell));
        }
        // The centre pixel's cross marks where the pointer (or box centre) is.
        var cx = (_center.X - left + 0.5) * cell;
        var cy = (_center.Y - top + 0.5) * cell;
        dc.DrawLine(CrossPen, new Point(cx - cell / 2, cy), new Point(cx + cell / 2, cy));
        dc.DrawLine(CrossPen, new Point(cx, cy - cell / 2), new Point(cx, cy + cell / 2));
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}

/// <summary>How much of the screenshot the magnifier shows.</summary>
internal static class MagnifierMath
{
    /// <summary>Pixels to show across: the box plus 8 pixels of margin, at least 24 and at most 64.</summary>
    public static int PixelSpan(PixelRect? box) =>
        Math.Clamp(box is { } b ? Math.Max(b.Width, b.Height) + 8 : 24, 24, 64);

    /// <summary>Whole-WPF-unit size of one screenshot pixel so that <paramref name="span"/> pixels fill the view (at least 2).</summary>
    public static int CellSize(int span, double viewSize) => Math.Max(2, (int)Math.Floor(viewSize / span));
}
