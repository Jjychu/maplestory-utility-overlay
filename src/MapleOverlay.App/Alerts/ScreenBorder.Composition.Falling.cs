using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

// Screen glows of things that fall or rise, as Windows moves them.
internal static partial class ScreenBorder
{
    private static void ComposedRain(CompositionParts parts, AlertColor color)
    {
        var fill = new LinearGradientBrush(Color.FromArgb(0, color.R, color.G, color.B), Color.FromRgb(color.R, color.G, color.B), new Point(0, 0), new Point(0, 1));
        // One picture, stretched to each streak's length: a smooth run of one colour.
        var picture = parts.Picture(2, parts.Height * 0.16, x => x.DrawRectangle(fill, null, new Rect(0, 0, 2, Math.Ceiling(parts.Height * 0.16))));
        foreach (var (left, length, seconds, offset) in RainStreaks(parts.Width, parts.Height))
        {
            var streak = parts.Add(picture, left, -length, height: length);
            streak.Opacity = 0.6f;
            parts.Loop(streak, "Offset.Y", seconds, offset, p => -length + (parts.Height + length) * p, steps: 1);
        }
    }
}
