using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Debug;

/// <summary>
/// Saves a game frame as two PNGs on the player's PC: as captured, and with the debug view's boxes and status drawn
/// on. The app draws them itself because a capture of the game window never contains the overlay. Nothing is uploaded.
/// </summary>
internal static class DebugScreenshot
{
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "MapleOverlay");

    /// <summary>Returns the folder the two files were written to.</summary>
    public static string Save(TemplateImage frame, DebugSnapshot snapshot, string folder, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(snapshot);
        Directory.CreateDirectory(folder);
        var name = Path.Combine(folder, "maple-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        var clean = Calibration.BitmapConversion.ToBitmapSource(frame);
        Write(clean, name + ".png");
        Write(Mark(clean, snapshot), name + "-marked.png");
        return folder;
    }

    private static RenderTargetBitmap Mark(BitmapSource clean, DebugSnapshot snapshot)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawImage(clean, new Rect(0, 0, clean.PixelWidth, clean.PixelHeight));
            foreach (var box in snapshot.Boxes)
            {
                var brush = DebugWindow.BrushFor(box.Kind);
                drawing.DrawRectangle(null, new Pen(brush, box.Kind == DebugBoxKind.Region ? 1 : 2), new Rect(box.X, box.Y, box.Width, box.Height));
                if (box.Label.Length > 0)
                {
                    DrawText(drawing, box.Label, brush, new Point(box.X, Math.Max(0, box.Y - 15)));
                }
            }
            DrawText(drawing, string.Join(Environment.NewLine, snapshot.Lines), Brushes.White, new Point(8, 8));
        }
        var target = new RenderTargetBitmap(clean.PixelWidth, clean.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }

    private static void DrawText(DrawingContext drawing, string text, Brush brush, Point at)
    {
        var formatted = new FormattedText(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 11, brush, 1);
        drawing.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), null,
            new Rect(at.X, at.Y, formatted.Width + 6, formatted.Height));
        drawing.DrawText(formatted, new Point(at.X + 3, at.Y));
    }

    private static void Write(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
