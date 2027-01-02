using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

// Screen glows of bands and bars, as Windows moves them.
internal static partial class ScreenBorder
{
    private static void ComposedAurora(CompositionParts parts, AlertColor color, double speed)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var pictures = new Dictionary<Color, PartPicture>(); // one for each band colour
        var reach = parts.Width * 0.08;
        foreach (var (index, left, top, width, height, seconds, ahead) in AuroraBlobs(parts.Width, parts.Height))
        {
            var band = AuroraBand(c, index);
            if (!pictures.TryGetValue(band, out var picture))
            {
                // The blob is so soft that a quarter of its size, stretched, looks the same.
                var (w, h) = (Math.Ceiling(width / 4), Math.Ceiling(height / 4));
                var brush = new RadialGradientBrush(Color.FromArgb(150, band.R, band.G, band.B), Color.FromArgb(0, band.R, band.G, band.B));
                picture = parts.Picture(w, h, x => x.DrawEllipse(brush, null, new Point(w / 2, h / 2), w / 2, h / 2));
                pictures.Add(band, picture);
            }
            var blob = parts.Add(picture, left - reach, top, width, height);
            // There and back with a sine ease at both ends is a cosine.
            parts.Loop(blob, "Offset.X", 2 * seconds, AuroraStart(seconds, ahead, speed), p => left - reach * Math.Cos(2 * Math.PI * p), steps: 24);
        }
    }

    /// <summary>
    /// How far into its round (there and back) a blob of Aurora starts. WPF's head start is in real time, so at another speed it is another share
    /// of the round. May be over 1: whole rounds don't count.
    /// </summary>
    internal static double AuroraStart(double seconds, double ahead, double speed) => ahead * (speed is > 0 and <= 4 ? speed : 1) / (2 * seconds);

    private static void ComposedScanline(CompositionParts parts, AlertColor color)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var edge = GlowVisuals.Lighten(c, 0.6);
        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(200, c.R, c.G, c.B), 0.95));
        fill.GradientStops.Add(new GradientStop(edge, 0.97));
        fill.GradientStops.Add(new GradientStop(edge, 1));
        var band = parts.Height * ScanBandShare;
        // Its full height, for the crisp line, and a few pixels wide.
        var picture = parts.Picture(4, band, x => x.DrawRectangle(fill, null, new Rect(0, 0, 4, Math.Ceiling(band))));
        var scan = parts.Add(picture, 0, -band, parts.Width, band);
        parts.Loop(scan, "Offset.Y", ScanPass.TotalSeconds, 0, (0, ScanBandTop(0, parts.Height)), (1, ScanBandTop(1 - 1e-9, parts.Height)));
    }

    private static void ComposedCinemaBars(CompositionParts parts, AlertColor color, double share, bool repeat)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var tall = parts.Height * share;
        var line = parts.Height * 0.008;
        var bar = parts.Flat(Color.FromArgb(215, 0, 0, 0));
        var edge = parts.Flat(GlowVisuals.Lighten(c, 0.2));
        foreach (var top in new[] { true, false })
        {
            var away = (top ? -1 : 1) * (tall + line);
            Slide(bar, top ? 0 : parts.Height - tall, tall);
            Slide(edge, top ? tall : parts.Height - tall - line, line);

            void Slide(PartPicture picture, double y, double height)
            {
                var part = parts.Add(picture, 0, y + away, parts.Width, height);
                if (repeat)
                {
                    static double Ease(double p) => p * p * (3 - 2 * p);
                    parts.Loop(part, "Offset.Y", CinemaSeconds, 0, p => y + away * (p < 0.15 ? 1 - Ease(p / 0.15) : p > 0.85 ? Ease((p - 0.85) / 0.15) : 0));
                }
                else
                {
                    parts.Once(part, "Offset.Y", y + away, y, 0, CinemaSlide.TotalSeconds);
                }
            }
        }
    }
}
