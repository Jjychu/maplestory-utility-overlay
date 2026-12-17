using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// Shows the screenshot at a zoom and lets the player drag out a box. Draws other steps' boxes in blue and the
/// current step's box in orange. Only reads the mouse over its own window; sends nothing to the game.
/// </summary>
internal sealed class BoxCanvas : FrameworkElement
{
    private static Pen CurrentPen => Frozen(new Pen(Theme.AccentColor.Brush, 2));
    private static readonly Pen OtherPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x4D, 0xA6, 0xFF)), 1));
    private static Brush CurrentFill =>
        Frozen(new SolidColorBrush(Theme.AccentColor.Color) { Opacity = 0x30 / 255.0 });

    private BitmapSource? _image;
    private double _zoom = 1;
    private PixelRect? _current;
    private IReadOnlyList<PixelRect> _others = [];
    private Point? _dragStart;
    private PixelRect? _dragBox;

    public BoxCanvas()
    {
        Focusable = true;
        FocusVisualStyle = null;
    }

    /// <summary>The box being dragged out right now (region steps), in screenshot pixels; null when none.</summary>
    public PixelRect? DraftBox => _dragBox;

    /// <summary>True on an icon step: the mouse places and drags the box (raising pixel events) instead of drawing one.</summary>
    public bool FixedMode { get; set; }

    /// <summary>The pixel under the mouse (also while dragging), in screenshot pixels.</summary>
    public event EventHandler<(int X, int Y)>? PixelHovered;

    /// <summary>Fixed mode: the left button went down on this pixel.</summary>
    public event EventHandler<(int X, int Y)>? PixelPressed;

    /// <summary>Fixed mode: the mouse moved to this pixel with the left button held.</summary>
    public event EventHandler<(int X, int Y)>? PixelDragged;

    /// <summary>Raised when the player finishes dragging a box, in screenshot pixels.</summary>
    public event EventHandler<PixelRect>? BoxDrawn;

    /// <summary>Raised when the player Ctrl+scrolls; the argument is the wheel delta.</summary>
    public event EventHandler<int>? ZoomRequested;

    public BitmapSource? Image
    {
        get => _image;
        set
        {
            _image = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public PixelRect? CurrentBox
    {
        get => _current;
        set
        {
            _current = value;
            InvalidateVisual();
        }
    }

    public IReadOnlyList<PixelRect> OtherBoxes
    {
        get => _others;
        set
        {
            _others = value ?? [];
            InvalidateVisual();
        }
    }

    private ImageViewMapper? Mapper => _image is null ? null : new ImageViewMapper(_image.PixelWidth, _image.PixelHeight, _zoom);

    protected override Size MeasureOverride(Size availableSize) =>
        _image is null ? new Size(0, 0) : new Size(_image.PixelWidth * _zoom, _image.PixelHeight * _zoom);

    protected override void OnRender(DrawingContext dc)
    {
        if (_image is null || Mapper is not { } mapper)
        {
            return;
        }
        var bounds = new Rect(0, 0, _image.PixelWidth * _zoom, _image.PixelHeight * _zoom);
        RenderOptions.SetBitmapScalingMode(this, _zoom > 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        dc.DrawImage(_image, bounds);
        foreach (var other in _others)
        {
            var (x, y, w, h) = mapper.ToView(other);
            dc.DrawRectangle(null, OtherPen, new Rect(x, y, w, h));
        }
        if ((_dragBox ?? _current) is { } shownBox)
        {
            var (x, y, w, h) = mapper.ToView(shownBox);
            dc.DrawRectangle(CurrentFill, CurrentPen, new Rect(x, y, w, h));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_image is null)
        {
            return;
        }
        Focus();
        var pos = e.GetPosition(this);
        _dragStart = pos;
        CaptureMouse();
        e.Handled = true;
        if (Mapper is { } mapper)
        {
            var pixel = mapper.ToPixel(pos.X, pos.Y);
            if (FixedMode)
            {
                PixelPressed?.Invoke(this, pixel);
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Mapper is not { } mapper)
        {
            return;
        }
        var p = e.GetPosition(this);
        var pixel = mapper.ToPixel(p.X, p.Y);
        // The drag first, then the hover, so whatever follows the pointer (the magnifier) sees the box as it is now.
        if (_dragStart is { } start)
        {
            if (FixedMode)
            {
                PixelDragged?.Invoke(this, pixel);
            }
            else
            {
                _dragBox = mapper.BoxFromDrag(start.X, start.Y, p.X, p.Y);
                InvalidateVisual();
            }
        }
        PixelHovered?.Invoke(this, pixel);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_dragStart is null)
        {
            return;
        }
        var box = _dragBox;
        _dragStart = null;
        _dragBox = null;
        ReleaseMouseCapture();
        InvalidateVisual();
        if (box is { } drawn && !FixedMode)
        {
            BoxDrawn?.Invoke(this, drawn);
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ZoomRequested?.Invoke(this, e.Delta);
            e.Handled = true;
        }
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
