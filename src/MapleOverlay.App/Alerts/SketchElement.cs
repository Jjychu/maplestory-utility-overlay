using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// A look that is drawn afresh from the time it has been up: <see cref="Time"/> is animated, and each new value draws
/// again. A look with a <c>settle</c> time draws in and then stays (kept as one picture, so fading it costs nothing
/// more), or, repeating, holds, fades and draws in again. A look without one keeps moving.
/// </summary>
internal sealed class SketchElement : FrameworkElement
{
    public static readonly DependencyProperty TimeProperty = DependencyProperty.Register(
        nameof(Time), typeof(double), typeof(SketchElement), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How long a repeating look stays complete, and how long it then takes to go, in seconds.</summary>
    public const double Hold = 1.6, Out = 0.4;

    /// <summary>Longer than any glow is up.</summary>
    private const double Forever = 3600;

    private readonly Action<DrawingContext, Size, double> _draw;
    private readonly double? _settle;
    private readonly bool _repeat;
    private (Size Size, BitmapSource Picture)? _kept;

    public SketchElement(Action<DrawingContext, Size, double> draw, double? settle = null, bool repeat = false, int frameRate = 20, double speed = 1)
    {
        (_draw, _settle, _repeat) = (draw, settle, repeat && settle is not null);
        IsHitTestVisible = false;
        ClipToBounds = true;
        var seconds = _repeat ? settle!.Value + Hold + Out : settle ?? Forever;
        var animation = new DoubleAnimation(0, seconds, TimeSpan.FromSeconds(seconds / speed));
        if (_repeat)
        {
            animation.RepeatBehavior = RepeatBehavior.Forever;
        }
        Timeline.SetDesiredFrameRate(animation, frameRate);
        BeginAnimation(TimeProperty, animation);
    }

    public double Time
    {
        get => (double)GetValue(TimeProperty);
        set => SetValue(TimeProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = RenderSize;
        if (size.Width < 1 || size.Height < 1)
        {
            return;
        }
        var time = Time;
        if (_settle is not { } settle)
        {
            _draw(drawingContext, size, time);
            return;
        }
        var opacity = _repeat ? Math.Clamp((settle + Hold + Out - time) / Out, 0, 1) : 1;
        drawingContext.PushOpacity(opacity);
        if (time < settle)
        {
            _draw(drawingContext, size, time);
        }
        else
        {
            drawingContext.DrawImage(Kept(size, settle), new Rect(size));
        }
        drawingContext.Pop();
    }

    private BitmapSource Kept(Size size, double settle)
    {
        if (_kept is { } kept && kept.Size == size)
        {
            return kept.Picture;
        }
        var scale = VisualTreeHelper.GetDpi(this);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            _draw(context, size, settle);
        }
        var picture = new RenderTargetBitmap(
            (int)Math.Ceiling(size.Width * scale.DpiScaleX), (int)Math.Ceiling(size.Height * scale.DpiScaleY),
            scale.PixelsPerInchX, scale.PixelsPerInchY, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        _kept = (size, picture);
        return picture;
    }
}
