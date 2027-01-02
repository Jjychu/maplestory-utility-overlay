using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Overlay;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;
using Vector = System.Windows.Vector;
using Size = System.Windows.Size;
using Visual = Windows.UI.Composition.Visual;

namespace MapleOverlay.App.Alerts;

/// <summary>A picture that Windows has, to show as many times as wanted, and its size.</summary>
internal readonly record struct PartPicture(CompositionBrush Brush, double Width, double Height);

/// <summary>A picture drawn about a point (0, 0), and where that point is from its top left.</summary>
internal readonly record struct Cut(PartPicture Picture, Vector2 Pivot);

/// <summary>Where a part's pivot is at a moment, and how it is turned (degrees), stretched and seen.</summary>
internal readonly record struct Pose(double X, double Y, double Angle = 0, double ScaleX = 1, double ScaleY = 1, double Opacity = 1)
{
    public static Pose Sized(double x, double y, double scale, double opacity, double angle = 0) => new(x, y, angle, scale, scale, opacity);
}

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
    private readonly bool _once;
    private readonly double _scale;

    private CompositionParts(CompositionStage stage, CompositionLook look, PixelRect bounds, double speed, double? width, bool once)
    {
        (_stage, _look, _speed) = (stage, look, speed is > 0 and <= 4 ? speed : 1);
        _once = once;
        _scale = width is { } units ? bounds.Width / units : ScaleAt(bounds);
        (Width, Height) = (bounds.Width / _scale, bounds.Height / _scale);
        look.Root.Scale = new Vector3((float)_scale, (float)_scale, 1);
        _linear = look.Hold(stage.Compositor.CreateLinearEasingFunction());
        _jump = look.Hold(stage.Compositor.CreateStepEasingFunction(1)); // stays, and is there at once at the end
    }

    /// <summary>Makes a look from the parts <paramref name="fill"/> adds.</summary>
    /// <param name="width">How many units wide the screen is for a look drawn for one size and stretched; left out, units are WPF's.</param>
    /// <param name="once">Every round plays once and stays as it ends.</param>
    public static CompositionLook Look(CompositionStage stage, PixelRect bounds, double speed, Action<CompositionParts> fill, double? width = null, bool once = false)
    {
        var look = new CompositionLook(stage.Compositor.CreateContainerVisual());
        try
        {
            fill(new CompositionParts(stage, look, bounds, speed, width, once));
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

    /// <summary>A picture of what <paramref name="draw"/> draws about (0, 0), just large enough for it.</summary>
    /// <param name="detail">Under 1 for a soft or large picture that can do with fewer pixels.</param>
    public Cut Drawn(Action<DrawingContext> draw, double detail = 1)
    {
        var visual = new DrawingVisual();
        using (var x = visual.RenderOpen())
        {
            draw(x);
        }
        var box = visual.ContentBounds;
        box.Inflate(1, 1);
        visual.Offset = new Vector(-box.X, -box.Y);
        return new Cut(Upload(visual, box.Width, box.Height, detail), new Vector2((float)-box.X, (float)-box.Y));
    }

    /// <summary>A group of parts that is moved and seen as one (<see cref="Child"/>, <see cref="Play"/>). Keep it small: fading it costs by its area.</summary>
    public ContainerVisual Node(ContainerVisual? parent = null)
    {
        var node = _look.Hold(_stage.Compositor.CreateContainerVisual());
        (parent ?? _look.Group()).Children.InsertAtTop(node);
        return node;
    }

    /// <summary>Shows <paramref name="cut"/> with its (0, 0) at a point, over the parts before it; in <paramref name="parent"/>, or on its own.</summary>
    public SpriteVisual Child(Cut cut, ContainerVisual? parent = null, double x = 0, double y = 0)
    {
        var part = _look.Hold(_stage.Compositor.CreateSpriteVisual());
        part.Brush = cut.Picture.Brush;
        part.Size = new Vector2((float)cut.Picture.Width, (float)cut.Picture.Height);
        part.CenterPoint = new Vector3(cut.Pivot, 0);
        part.Offset = new Vector3((float)x - cut.Pivot.X, (float)y - cut.Pivot.Y, 0);
        (parent ?? _look.Group()).Children.InsertAtTop(part);
        return part;
    }

    /// <summary>A picture of <paramref name="columns"/> by <paramref name="rows"/> soft pixels, each <paramref name="step"/> units wide and high.</summary>
    public CompositionSurfaceBrush Pixels(int columns, int rows, double step, Func<int, int, Color> at)
    {
        var pixels = new byte[columns * rows * 4];
        for (int j = 0, k = 0; j < rows; j++)
        {
            for (var i = 0; i < columns; i++, k += 4)
            {
                var color = at(i, j);
                byte Share(byte v) => (byte)(v * color.A / 255);
                (pixels[k], pixels[k + 1], pixels[k + 2], pixels[k + 3]) = (Share(color.B), Share(color.G), Share(color.R), color.A);
            }
        }
        var picture = BitmapSource.Create(columns, rows, 96, 96, PixelFormats.Pbgra32, null, pixels, columns * 4);
        var brush = Unstretched(_look.Hold(_stage.Upload(picture)));
        brush.Scale = new Vector2((float)step);
        return brush;
    }

    /// <summary>Shows a part of the screen of <paramref name="sheet"/>, sliding sideways at <paramref name="pace"/> units a second, where <paramref name="mask"/> lets it through.</summary>
    /// <param name="loop">After this many units the sheet is the same again.</param>
    public void Slide(CompositionSurfaceBrush sheet, CompositionSurfaceBrush mask, Rect strip, double loop, double pace)
    {
        var moving = Unstretched(sheet.Surface);
        moving.Scale = sheet.Scale;
        moving.Offset = new Vector2(0, (float)-strip.Y);
        using (var slide = _stage.Compositor.CreateScalarKeyFrameAnimation())
        {
            slide.InsertKeyFrame(0, (float)(-strip.X - (pace > 0 ? loop : 0)));
            slide.InsertKeyFrame(1, (float)(-strip.X - (pace > 0 ? 0 : loop)), _linear);
            Forever(moving, "Offset.X", loop / Math.Abs(pace), slide);
        }
        var still = Unstretched(mask.Surface);
        still.Scale = mask.Scale;
        still.Offset = new Vector2((float)-strip.X, (float)-strip.Y);
        var masked = _look.Hold(_stage.Compositor.CreateMaskBrush());
        (masked.Source, masked.Mask) = (moving, still);
        Add(new PartPicture(masked, strip.Width, strip.Height), strip.X, strip.Y);
    }

    private CompositionSurfaceBrush Unstretched(ICompositionSurface surface)
    {
        var brush = _look.Hold(_stage.Compositor.CreateSurfaceBrush(surface));
        (brush.Stretch, brush.HorizontalAlignmentRatio, brush.VerticalAlignmentRatio) = (CompositionStretch.None, 0, 0);
        return brush;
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
        _look.Start(part, property, animation);
    }

    /// <summary>
    /// Plays <paramref name="pose"/> of a part from <paramref name="from"/> to <paramref name="to"/> seconds into each round of <paramref name="cycle"/> seconds.
    /// It isn't seen in the rest of the round. Only what changes is animated, with a key frame only where it bends.
    /// </summary>
    /// <param name="rounds">How often it has left the screen by then and come back elsewhere: it jumps there instead of crossing the screen.</param>
    public void Play(Visual part, double cycle, double from, double to, Func<double, Pose> pose, double step = 0.04, Func<double, int>? rounds = null)
    {
        to = Math.Min(to, cycle);
        var keys = Sample(cycle, from, to, pose, step, rounds);
        var pivot = part.CenterPoint;
        Vector3 Place(Pose p) => new((float)p.X - pivot.X, (float)p.Y - pivot.Y, 0);
        Track(part, "Offset", cycle, keys, Place, 0.25f);
        Track(part, "Scale", cycle, keys, p => new Vector3((float)p.ScaleX, (float)p.ScaleY, 1), 0.004f);
        Track(part, "RotationAngleInDegrees", cycle, keys, p => new Vector3((float)p.Angle, 0, 0), 0.3f);
        var seen = keys;
        if (from > 0)
        {
            var start = (float)(from / cycle);
            seen = [new(0, default(Pose), false), new(Math.Max(0.00001f, start - Blink), default, false), .. keys.Select((k, i) => i == 0 ? k with { Jump = true } : k)];
        }
        if (to < cycle * (1 - 3 * Blink))
        {
            seen = [.. seen, new((float)(to / cycle) + Blink, default, true), new(1, default, false)];
        }
        Track(part, "Opacity", cycle, seen, p => new Vector3((float)p.Opacity, 0, 0), 0.008f);
    }

    /// <summary>Plays <paramref name="pose"/> once for <paramref name="seconds"/>, as the glow opens, and leaves the part so.</summary>
    public void Open(Visual part, double seconds, Func<double, Pose> pose) => Play(part, seconds, pose, once: true);

    private void Play(Visual part, double seconds, Func<double, Pose> pose, bool once)
    {
        var keys = Sample(seconds, 0, seconds, pose, 0.04, null);
        Track(part, "Scale", seconds, keys, p => new Vector3((float)p.ScaleX, (float)p.ScaleY, 1), 0.004f, once);
        Track(part, "Opacity", seconds, keys, p => new Vector3((float)p.Opacity, 0, 0), 0.008f, once);
    }

    private const float Blink = 0.00002f;

    /// <summary>A moment of a round (0 to 1), and whether the part jumps there.</summary>
    internal readonly record struct Key(float At, Pose Pose, bool Jump);

    internal static List<Key> Sample(double cycle, double from, double to, Func<double, Pose> pose, double step, Func<double, int>? rounds)
    {
        var count = Math.Max(1, (int)Math.Ceiling((to - from) / step));
        var keys = new List<Key> { new((float)(from / cycle), pose(from), false) };
        var before = from;
        for (var i = 1; i <= count; i++)
        {
            var now = i == count ? to : from + (to - from) * i / count;
            if (rounds is not null && rounds(before) != rounds(now))
            {
                double low = before, high = now;
                for (var k = 0; k < 24; k++)
                {
                    var middle = (low + high) / 2;
                    if (rounds(middle) == rounds(before)) low = middle;
                    else high = middle;
                }
                var at = (float)(low / cycle);
                if (at > keys[^1].At + Blink) keys.Add(new(at, pose(low), false));
                at = Math.Max(at, keys[^1].At) + Blink;
                if (at < 1) keys.Add(new(at, pose(high), true));
            }
            var end = (float)(now / cycle);
            if (end > keys[^1].At) keys.Add(new(end, pose(now), false));
            before = now;
        }
        return keys;
    }

    /// <summary>The keys without those on a straight line between others.</summary>
    internal static List<Key> Bends(IReadOnlyList<Key> keys, Func<Pose, Vector3> value, float off)
    {
        var kept = new List<Key> { keys[0] };
        var last = 0;
        for (var i = 1; i < keys.Count; i++)
        {
            var straight = i + 1 < keys.Count && !keys[i].Jump && !keys[i + 1].Jump;
            if (straight)
            {
                Vector3 a = value(keys[last].Pose), b = value(keys[i + 1].Pose);
                for (var k = last + 1; k <= i && straight; k++)
                {
                    var share = (keys[k].At - keys[last].At) / (keys[i + 1].At - keys[last].At);
                    straight = Vector3.Distance(Vector3.Lerp(a, b, share), value(keys[k].Pose)) <= off;
                }
            }
            if (!straight)
            {
                kept.Add(keys[i]);
                last = i;
            }
        }
        return kept;
    }

    private void Track(Visual part, string property, double cycle, IReadOnlyList<Key> keys, Func<Pose, Vector3> value, float off, bool once = false)
    {
        var first = value(keys[0].Pose);
        var single = property is "Opacity" or "RotationAngleInDegrees";
        if (keys.All(k => Vector3.Distance(value(k.Pose), first) <= off / 4))
        {
            switch (property)
            {
                case "Offset": part.Offset = first; break;
                case "Scale": part.Scale = first; break;
                case "Opacity": part.Opacity = first.X; break;
                default: part.RotationAngleInDegrees = first.X; break;
            }
            return;
        }
        var bends = Bends(keys, value, off);
        using KeyFrameAnimation animation = single ? _stage.Compositor.CreateScalarKeyFrameAnimation() : _stage.Compositor.CreateVector3KeyFrameAnimation();
        void Insert(float at, Vector3 v, bool jump)
        {
            var easing = jump ? _jump : _linear;
            if (animation is ScalarKeyFrameAnimation number) number.InsertKeyFrame(at, v.X, easing);
            else ((Vector3KeyFrameAnimation)animation).InsertKeyFrame(at, v, easing);
        }
        if (bends[0].At > 0) Insert(0, first, false);
        foreach (var (at, pose, jump) in bends)
        {
            Insert(at, value(pose), jump);
        }
        if (bends[^1].At < 1) Insert(1, value(bends[^1].Pose), false);
        if (once)
        {
            animation.Duration = TimeSpan.FromSeconds(cycle / _speed);
            _look.Start(part, property, animation);
        }
        else
        {
            Forever(part, property, cycle, animation);
        }
    }

    /// <summary>Shows a part from its left to <paramref name="share"/> (0 to 1) of its width, as it is drawn in.</summary>
    public void Reveal(SpriteVisual part, double cycle, Func<double, double> share)
    {
        var clip = _look.Hold(_stage.Compositor.CreateInsetClip());
        part.Clip = clip;
        using var animation = _stage.Compositor.CreateScalarKeyFrameAnimation();
        foreach (var (at, pose, jump) in Bends(Sample(cycle, 0, cycle, t => new Pose((1 - share(t)) * part.Size.X, 0), 0.04, null), p => new Vector3((float)p.X, 0, 0), 0.5f))
        {
            animation.InsertKeyFrame(at, (float)pose.X, jump ? _jump : _linear);
        }
        Forever(clip, "RightInset", cycle, animation);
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

    private void Forever(CompositionObject part, string property, double seconds, KeyFrameAnimation animation)
    {
        animation.Duration = TimeSpan.FromSeconds(seconds / _speed);
        if (!_once) // it otherwise plays once and keeps its last value
        {
            animation.IterationBehavior = AnimationIterationBehavior.Forever;
        }
        _look.Start(part, property, animation);
    }

    private PartPicture Upload(System.Windows.Media.Visual visual, double width, double height, double detail = 1)
    {
        var scale = _scale * detail;
        var picture = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(width * scale)), Math.Max(1, (int)Math.Ceiling(height * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(visual);
        var brush = _look.Hold(_stage.Compositor.CreateSurfaceBrush(_look.Hold(_stage.Upload(picture))));
        brush.Stretch = CompositionStretch.Fill; // else it keeps its shape in a part of another one
        return new PartPicture(brush, picture.PixelWidth / scale, picture.PixelHeight / scale);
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
