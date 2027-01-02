using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MapleOverlay.Core.Alerts;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

// Screen glows of things that fall or rise, as Windows moves them.
internal static partial class ScreenBorder
{
    private static void ComposedRain(CompositionParts parts, AlertColor color, bool edges)
    {
        var fill = new LinearGradientBrush(Color.FromArgb(0, color.R, color.G, color.B), Color.FromRgb(color.R, color.G, color.B), new Point(0, 0), new Point(0, 1));
        // One picture, stretched to each streak's length: a smooth run of one colour.
        var picture = parts.Picture(2, parts.Height * 0.16, x => x.DrawRectangle(fill, null, new Rect(0, 0, 2, Math.Ceiling(parts.Height * 0.16))));
        foreach (var (left, length, seconds, offset) in RainStreaks(parts.Width, parts.Height, edges))
        {
            var streak = parts.Add(picture, left, -length, height: length);
            streak.Opacity = 0.6f;
            parts.Loop(streak, "Offset.Y", seconds, offset, p => -length + (parts.Height + length) * p, steps: 1);
        }
    }

    private static void ComposedEmbers(CompositionParts parts, AlertColor color, bool edges)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var spark = new SolidColorBrush(GlowVisuals.Lighten(c, 0.5));
        const int room = 10; // round a spark, for its blur
        // A picture for each half pixel of size, shown pixel for pixel: a stretched one would stretch the blur too.
        var pictures = new Dictionary<double, PartPicture>();
        foreach (var (size, seconds, left, offset) in EmberSparks(parts.Width, edges))
        {
            var drawn = Math.Round(size * 2) / 2;
            if (!pictures.TryGetValue(drawn, out var picture))
            {
                var side = (int)Math.Ceiling(drawn) + 2 * room;
                var dot = new Ellipse
                {
                    Width = drawn, Height = drawn, Fill = spark, Margin = new Thickness(room),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = 8, Opacity = 1 },
                };
                picture = parts.Picture(side, side, new Grid { Children = { dot } });
                pictures.Add(drawn, picture);
            }
            var x = left + (size - drawn) / 2 - room;
            var y = parts.Height + (size - drawn) / 2 - room;
            var ember = parts.Add(picture, x, y);
            parts.Loop(ember, "Offset.Y", seconds, offset, p => y - parts.Height * 0.85 * p, steps: 1);
            parts.Loop(ember, "Opacity", seconds, offset, (0, 0), (0.08, 0.9), (1, 0));
        }
    }

    private static void ComposedPetals(CompositionParts parts, AlertColor color, bool edges)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var (smallest, range) = (parts.Height * 0.012, parts.Height * 0.014);
        // Four pictures, each shrunk to the petals a little smaller than it: its outline stays as thick as theirs for their size.
        var pictures = new PartPicture?[4];
        foreach (var (x, lean, size, seconds, offset) in DriftingPetals(parts.Width, parts.Height, edges))
        {
            var bucket = Math.Min((int)((size - smallest) / range * pictures.Length), pictures.Length - 1);
            var drawn = smallest + range * (bucket + 1) / pictures.Length;
            // Its origin, which it turns about, is in the middle.
            var (halfWidth, halfHeight) = (Math.Ceiling(drawn * 0.6) + 2, Math.Ceiling(drawn * 1.1) + 2);
            var picture = pictures[bucket] ??= parts.Picture(2 * halfWidth, 2 * halfHeight, drawing =>
            {
                var shape = GlowVisuals.Petal(c, drawn);
                drawing.PushTransform(new TranslateTransform(halfWidth, halfHeight));
                drawing.DrawGeometry(shape.Fill, new Pen(shape.Stroke, shape.StrokeThickness), shape.Data);
                drawing.Pop();
            });
            var (width, height) = (picture.Width * size / drawn, picture.Height * size / drawn);
            double Across(double l) => x + lean * l + Math.Sin(l * 9) * parts.Height * 0.02 - width / 2;
            double Down(double l) => -parts.Height * 0.03 + parts.Height * 1.06 * l - height / 2;
            var petal = parts.Add(picture, Across(0), Down(0), width, height);
            parts.Loop(petal, "Offset.X", seconds, offset, Across, steps: 24);
            parts.Loop(petal, "Offset.Y", seconds, offset, Down, steps: 1);
            parts.Loop(petal, "RotationAngleInDegrees", seconds, offset, l => 540 * l, steps: 1);
            parts.Loop(petal, "Opacity", seconds, offset, (0, 0), (1.0 / 6, 1), (5.0 / 6, 1), (1, 0));
        }
    }
}
