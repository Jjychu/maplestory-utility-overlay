using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MapleOverlay.Core.Alerts;
using Path = System.Windows.Shapes.Path;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

// Screen glows of small lights, as Windows moves them.
internal static partial class ScreenBorder
{
    private static void ComposedSparkles(CompositionParts parts, AlertColor color)
    {
        const int room = 10; // for the blur
        var c = Color.FromRgb(color.R, color.G, color.B);
        var fill = new SolidColorBrush(GlowVisuals.Lighten(c, 0.6));
        // A picture for each whole radius, stretched a little to the star's own.
        var pictures = new Dictionary<int, PartPicture>();
        foreach (var (x, y, radius, seconds, offset) in SparkleStars(parts.Width, parts.Height))
        {
            var drawn = (int)Math.Round(radius);
            if (!pictures.TryGetValue(drawn, out var picture))
            {
                var star = new Path { Data = StarGeometry(drawn), Fill = fill, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = 8, Opacity = 1 } };
                Canvas.SetLeft(star, drawn + room);
                Canvas.SetTop(star, drawn + room);
                picture = parts.Picture(2 * (drawn + room), 2 * (drawn + room), new Canvas { Children = { star } });
                pictures.Add(drawn, picture);
            }
            var side = picture.Width * radius / drawn;
            var sparkle = parts.Add(picture, x - side / 2, y - side / 2, side, side);
            parts.Loop(sparkle, "Opacity", seconds, offset, (0, 0), (0.3, 1), (0.6, 0), (1, 0));
        }
    }

    private static void ComposedFireflies(CompositionParts parts, AlertColor color)
    {
        var height = parts.Height;
        // One picture, as large as the largest, made smaller for the others: it is soft all over.
        var largest = Math.Ceiling(height * 0.038);
        var picture = parts.Picture(largest, largest, GlowVisuals.SoftDot(Color.FromRgb(color.R, color.G, color.B), largest));
        foreach (var (x, y, size, a, b, seconds) in FireflyDots(parts.Width, height))
        {
            var dot = parts.Add(picture, x - size / 2, y - size / 2, size, size);
            parts.Loop(dot, "Offset", seconds, 0, p => new Vector3(
                (float)(x - size / 2 + Math.Sin(2 * Math.PI * (p + a)) * height * 0.03),
                (float)(y - size / 2 + Math.Sin(2 * Math.PI * (2 * p + b)) * height * 0.02),
                0));
            parts.Loop(dot, "Opacity", seconds, 0, p => 0.55 + 0.45 * Math.Sin(2 * Math.PI * (p + b)), steps: 18);
        }
    }

    /// <summary>
    /// Each burst is one picture of all its rays that grows, sinks and fades: 8 parts to move instead of 128. The tips are where WPF's are all the way.
    /// The rays' thickness and inner ends are only right at <c>drawnAt</c>: thinner before (most in the first tenth of a second), a little thicker after.
    /// </summary>
    private static void ComposedFireworks(CompositionParts parts, AlertColor color)
    {
        const double drawnAt = 0.4; // of a burst's life, while it is still bright
        var (width, height) = (parts.Width, parts.Height);
        var c = Color.FromRgb(color.R, color.G, color.B);
        // As in Fireworks.
        Point[] centres = [new(0.14, 0.22), new(0.7, 0.68), new(0.86, 0.2), new(0.3, 0.72), new(0.55, 0.18), new(0.1, 0.6), new(0.9, 0.55), new(0.4, 0.4)];
        var fill = new LinearGradientBrush(
        [
            new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0), new GradientStop(c, 0.55), new GradientStop(GlowVisuals.Lighten(c, 0.8), 1),
        ], 0);
        double Life(double l) => Math.Min(1, l / FireworkBurstShare);
        // How far out a long ray's two ends are; a short ray's are in proportion, so one scale is right for both.
        double Inner(double life) => height * 0.11 * (1 - (1 - life) * (1 - life));
        double Tip(double life) => Inner(life) + height * 0.075 * Math.Min(1, 0.15 + life * 3);

        // Drawn at its largest, so that it is never stretched beyond its pixels.
        var largest = Tip(1) / Tip(drawnAt);
        var (inner, tip, thick) = (Inner(drawnAt) * largest, Tip(1), Math.Max(2, height * 0.006) * largest);
        var middle = Math.Ceiling(tip + thick);
        var picture = parts.Picture(2 * middle, 2 * middle, x =>
        {
            x.PushTransform(new TranslateTransform(middle, middle));
            for (var i = 0; i < FireworkSparks; i++)
            {
                var reach = i % 2 == 0 ? 1.0 : 0.65;
                x.PushTransform(new RotateTransform(i * 360.0 / FireworkSparks));
                x.DrawRoundedRectangle(fill, null, new Rect(inner * reach, 0, (tip - inner) * reach, thick), thick / 2, thick / 2);
                x.Pop();
            }
            x.Pop();
        });
        for (var k = 0; k < FireworkCount; k++)
        {
            var (left, top) = (width * centres[k].X - middle, height * centres[k].Y - middle);
            var offset = (double)(FireworkCount - k) / FireworkCount % 1;
            var burst = parts.Add(picture, left, top);
            parts.Loop(burst, "Scale", FireworkSeconds, offset, l => new Vector3((float)(Tip(Life(l)) / tip), (float)(Tip(Life(l)) / tip), 1));
            parts.Loop(burst, "Offset.Y", FireworkSeconds, offset, l => top + height * 0.05 * Life(l) * Life(l));
            parts.Loop(burst, "Opacity", FireworkSeconds, offset, l => 1 - Life(l) * Life(l));
        }
    }
}
