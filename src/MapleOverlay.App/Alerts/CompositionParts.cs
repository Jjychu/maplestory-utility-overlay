using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Overlay;
using Windows.UI.Composition;
using Size = System.Windows.Size;
using Visual = Windows.UI.Composition.Visual;

namespace MapleOverlay.App.Alerts;

/// <summary>A picture that Windows has, to show as many times as wanted, and its size.</summary>
internal readonly record struct PartPicture(CompositionBrush Brush, double Width, double Height);

/// <summary>
/// Makes the parts of a screen glow that Windows moves (<see cref="CompositionGlowWindow"/>): WPF draws each picture once, then <see cref="Add"/> shows it
/// and <see cref="Loop(Visual, string, double, double, Func{double, double}, int)"/> or <see cref="Once"/> moves it. What moves costs Windows about the same each,
/// however small: some tens of parts are fine, hundreds are not. All sizes are WPF's units (pixels at 100% display scaling), so a look is as large as its WPF one.
/// </summary>
internal sealed class CompositionParts
{
    private readonly CompositionStage _stage;
    private readonly CompositionLook _look;
    private readonly CompositionEasingFunction _linear;
    private readonly CompositionEasingFunction _jump;
    private readonly double _speed;
    private readonly double _scale;

    private CompositionParts(CompositionStage stage, CompositionLook look, PixelRect bounds, double speed)
    {
        (_stage, _look, _speed) = (stage, look, speed is > 0 and <= 4 ? speed : 1);
        _scale = ScaleAt(bounds);
        (Width, Height) = (bounds.Width / _scale, bounds.Height / _scale);
        look.Root.Scale = new Vector3((float)_scale, (float)_scale, 1);
        _linear = look.Hold(stage.Compositor.CreateLinearEasingFunction());
        _jump = look.Hold(stage.Compositor.CreateStepEasingFunction(1)); // stays, and is there at once at the end
    }

    /// <summary>Makes a look from the parts <paramref name="fill"/> adds.</summary>
    public static CompositionLook Look(CompositionStage stage, PixelRect bounds, double speed, Action<CompositionParts> fill)
    {
        var look = new CompositionLook(stage.Compositor.CreateContainerVisual());
        try
        {
            fill(new CompositionParts(stage, look, bounds, speed));
            return look;
        }
        catch
        {
            look.Dispose();
            throw;
        }
    }

    /// <summary>The screen's size; (0, 0) is its top left.</summary>
    public double Width { get; }

    public double Height { get; }

    /// <summary>A picture of this size (rounded up to whole pixels), drawn by <paramref name="draw"/>.</summary>
    public PartPicture Picture(double width, double height, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var x = visual.RenderOpen())
        {
            draw(x);
        }
        return Upload(visual, width, height);
    }

    /// <summary>A picture of this size of <paramref name="element"/>, with its effects (a blur needs room round it: put it in a larger panel).</summary>
    public PartPicture Picture(double width, double height, FrameworkElement element)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        return Upload(element, width, height);
    }

    /// <summary>One flat colour, for a part of any size.</summary>
    public PartPicture Flat(Color color) =>
        new(_look.Hold(_stage.Compositor.CreateColorBrush(Windows.UI.Color.FromArgb(color.A, color.R, color.G, color.B))), 1, 1);

    /// <summary>
    /// Shows <paramref name="picture"/> with its top left at (<paramref name="x"/>, <paramref name="y"/>), over the parts before it, at its own size or
    /// stretched to <paramref name="width"/> by <paramref name="height"/>. It scales and turns about <paramref name="pivot"/>, from its top left (its middle if left out).
    /// Each part fades on its own with the glow: one group over the whole screen took the graphics card about four times as much (see <see cref="CompositionLook"/>).
    /// </summary>
    public SpriteVisual Add(PartPicture picture, double x, double y, double? width = null, double? height = null, Vector2? pivot = null)
    {
        var part = _look.Hold(_stage.Compositor.CreateSpriteVisual());
        part.Brush = picture.Brush;
        part.Size = new Vector2((float)(width ?? picture.Width), (float)(height ?? picture.Height));
        part.CenterPoint = new Vector3(pivot ?? part.Size / 2, 0);
        part.Offset = new Vector3((float)x, (float)y, 0);
        _look.Group().Children.InsertAtTop(part);
        return part;
    }

    /// <summary>
    /// Plays <paramref name="value"/> of a number ("Opacity", "RotationAngleInDegrees", "Offset.X", "Offset.Y", "Scale.X", "Scale.Y") over and over.
    /// </summary>
    /// <param name="seconds">How long one round takes at normal speed.</param>
    /// <param name="offset">How far into the round it starts (0 to 1).</param>
    /// <param name="value">The value at a moment of the round (0 to 1). If it ends elsewhere than it starts, it jumps back.</param>
    /// <param name="steps">How many straight pieces the round is made of; 1 if it is a straight line.</param>
    public void Loop(Visual part, string property, double seconds, double offset, Func<double, double> value, int steps = 36)
    {
        using var animation = _stage.Compositor.CreateScalarKeyFrameAnimation();
        foreach (var (at, phase, jump) in Steps(offset, [.. Enumerable.Range(0, steps + 1).Select(i => (double)i / steps)]))
        {
            animation.InsertKeyFrame((float)at, (float)value(phase), jump ? _jump : _linear);
        }
        Forever(part, property, seconds, animation);
    }

    /// <summary>The same for a value of three numbers ("Offset", "Scale"): one animation instead of two.</summary>
    public void Loop(Visual part, string property, double seconds, double offset, Func<double, Vector3> value, int steps = 36)
    {
        using var animation = _stage.Compositor.CreateVector3KeyFrameAnimation();
        foreach (var (at, phase, jump) in Steps(offset, [.. Enumerable.Range(0, steps + 1).Select(i => (double)i / steps)]))
        {
            animation.InsertKeyFrame((float)at, value(phase), jump ? _jump : _linear);
        }
        Forever(part, property, seconds, animation);
    }

    /// <summary>The same with the value on straight lines between these points, the first at 0 and the last at 1.</summary>
    public void Loop(Visual part, string property, double seconds, double offset, params (double At, double Value)[] points)
    {
        using var animation = _stage.Compositor.CreateScalarKeyFrameAnimation();
        foreach (var (at, phase, jump) in Steps(offset, [.. points.Select(p => p.At)]))
        {
            animation.InsertKeyFrame((float)at, (float)On(points, phase), jump ? _jump : _linear);
        }
        Forever(part, property, seconds, animation);
    }

    /// <summary>Moves a value once, gently at both ends (a sine, as the WPF looks), and leaves it there. Before its turn it has the value it starts from.</summary>
    public void Once(Visual part, string property, double from, double to, double wait, double seconds)
    {
        const int steps = 24;
        using var animation = _stage.Compositor.CreateScalarKeyFrameAnimation();
        for (var i = 0; i <= steps; i++)
        {
            var p = (double)i / steps;
            animation.InsertKeyFrame((float)p, (float)(from + (to - from) * (1 - Math.Cos(Math.PI * p)) / 2), _linear);
        }
        animation.Duration = TimeSpan.FromSeconds(seconds / _speed);
        animation.DelayTime = TimeSpan.FromSeconds(wait / _speed);
        animation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        part.StartAnimation(property, animation); // the part has its own copy
    }

    /// <summary>
    /// The key frames of a round that starts <paramref name="offset"/> of the way in: when (0 to 1), which moment of the round that is, and whether it jumps
    /// there, back at the round's start.
    /// </summary>
    internal static IEnumerable<(double At, double Phase, bool Jump)> Steps(double offset, IReadOnlyList<double> phases)
    {
        const double blink = 0.0001;
        offset -= Math.Floor(offset);
        if (offset is < 2 * blink or > 1 - 2 * blink)
        {
            foreach (var phase in phases)
            {
                yield return (phase, phase, false);
            }
            yield break;
        }
        yield return (0, offset, false);
        foreach (var phase in phases.Where(p => p > offset + blink && p < 1 - blink))
        {
            yield return (phase - offset, phase, false);
        }
        yield return (1 - offset, 1, false);
        yield return (1 - offset + blink, 0, true);
        foreach (var phase in phases.Where(p => p > 2 * blink && p < offset - blink))
        {
            yield return (1 - offset + phase, phase, false);
        }
        yield return (1, offset, false);
    }

    private static double On((double At, double Value)[] points, double phase)
    {
        for (var i = 1; i < points.Length; i++)
        {
            var (from, to) = (points[i - 1], points[i]);
            if (phase <= to.At)
            {
                return to.At > from.At ? from.Value + (to.Value - from.Value) * (phase - from.At) / (to.At - from.At) : to.Value;
            }
        }
        return points[^1].Value;
    }

    private void Forever(Visual part, string property, double seconds, KeyFrameAnimation animation)
    {
        animation.Duration = TimeSpan.FromSeconds(seconds / _speed);
        animation.IterationBehavior = AnimationIterationBehavior.Forever;
        part.StartAnimation(property, animation);
    }

    private PartPicture Upload(System.Windows.Media.Visual visual, double width, double height)
    {
        var picture = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(width * _scale)), Math.Max(1, (int)Math.Ceiling(height * _scale)), 96 * _scale, 96 * _scale, PixelFormats.Pbgra32);
        picture.Render(visual);
        var brush = _look.Hold(_stage.Compositor.CreateSurfaceBrush(_look.Hold(_stage.Upload(picture))));
        brush.Stretch = CompositionStretch.Fill; // else it keeps its shape in a part of another one
        return new PartPicture(brush, picture.PixelWidth / _scale, picture.PixelHeight / _scale);
    }

    /// <summary>The display scaling where <paramref name="bounds"/> is (1.5 for 150%).</summary>
    private static double ScaleAt(PixelRect bounds)
    {
        var place = new Edges { Left = bounds.X, Top = bounds.Y, Right = bounds.X + bounds.Width, Bottom = bounds.Y + bounds.Height };
        return GetDpiForMonitor(MonitorFromRect(in place, NearestMonitor), 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
    }

    private const uint NearestMonitor = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(in Edges place, uint otherwise);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
}
