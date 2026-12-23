using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The plain screen glows drawn as lines: the solid frame, the neon frame and the corner marks. Their thickness is a share
/// of the screen's height, so they look the same at every resolution. Nothing moves, so each is one still picture.
/// </summary>
internal sealed class PlainFrame(AlertColor color, ScreenGlowPattern pattern, double size, int sides, int corners) : FrameworkElement
{
    /// <summary>The solid frame's thickness at normal size, as a share of the height.</summary>
    internal const double SolidShare = 0.022;

    /// <summary>The neon frame's line and how far its halo reaches, as shares of the height.</summary>
    internal const double NeonLineShare = 0.01, NeonHaloShare = 0.07;

    /// <summary>A corner mark's thickness, as a share of the height; its arm is this share plus the part that grows with size.</summary>
    internal const double MarkShare = 0.028, MarkArmShare = 0.19, MarkArmGrowth = 0.08;

    private readonly Color _color = Color.FromRgb(color.R, color.G, color.B);

    protected override void OnRender(DrawingContext drawing)
    {
        var (width, height) = (ActualWidth, ActualHeight);
        if (width <= 0 || height <= 0)
        {
            return;
        }
        switch (pattern)
        {
            case ScreenGlowPattern.SolidFrame:
                Solid(drawing, width, height);
                break;
            case ScreenGlowPattern.NeonFrame:
                Neon(drawing, width, height);
                break;
            default:
                Marks(drawing, width, height);
                break;
        }
    }

    private void Solid(DrawingContext drawing, double width, double height)
    {
        var thick = Math.Max(1, height * SolidShare * size);
        var brush = Frozen(new SolidColorBrush(_color));
        bool Has(ScreenSides side) => (sides & (int)side) != 0;
        if (Has(ScreenSides.Top))
        {
            drawing.DrawRectangle(brush, null, new Rect(0, 0, width, thick));
        }
        if (Has(ScreenSides.Bottom))
        {
            drawing.DrawRectangle(brush, null, new Rect(0, height - thick, width, thick));
        }
        // The upright sides stop where a top or bottom line already is.
        var from = Has(ScreenSides.Top) ? thick : 0;
        var tall = Math.Max(0, height - from - (Has(ScreenSides.Bottom) ? thick : 0));
        if (Has(ScreenSides.Left))
        {
            drawing.DrawRectangle(brush, null, new Rect(0, from, thick, tall));
        }
        if (Has(ScreenSides.Right))
        {
            drawing.DrawRectangle(brush, null, new Rect(width - thick, from, thick, tall));
        }
    }

    private void Neon(DrawingContext drawing, double width, double height)
    {
        var halo = height * NeonHaloShare * size;
        var line = Math.Max(1, height * NeonLineShare * size);
        Wash(new Rect(0, 0, width, halo), new Point(0, 0), new Point(0, 1));
        Wash(new Rect(0, height - halo, width, halo), new Point(0, 1), new Point(0, 0));
        Wash(new Rect(0, 0, halo, height), new Point(0, 0), new Point(1, 0));
        Wash(new Rect(width - halo, 0, halo, height), new Point(1, 0), new Point(0, 0));
        Ring(0, line, GlowVisuals.Lighten(_color, 0.7));
        Ring(line, line, _color);

        void Wash(Rect area, Point from, Point to)
        {
            var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(200, _color.R, _color.G, _color.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(60, _color.R, _color.G, _color.B), 0.4));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, _color.R, _color.G, _color.B), 1));
            drawing.DrawRectangle(Frozen(brush), null, area);
        }

        void Ring(double inset, double thick, Color tint)
        {
            var at = inset + thick / 2;
            var pen = new Pen(Frozen(new SolidColorBrush(tint)), thick);
            pen.Freeze();
            drawing.DrawRectangle(null, pen, new Rect(at, at, Math.Max(0, width - 2 * at), Math.Max(0, height - 2 * at)));
        }
    }

    private void Marks(DrawingContext drawing, double width, double height)
    {
        var thick = Math.Max(1, height * MarkShare * size);
        var arm = height * (MarkArmShare + MarkArmGrowth * size);
        var core = Frozen(new SolidColorBrush(_color));
        var soft = Frozen(new SolidColorBrush(Color.FromArgb(45, _color.R, _color.G, _color.B)));
        foreach (var (corner, right, bottom) in new[]
        {
            (ScreenCorners.TopLeft, false, false), (ScreenCorners.TopRight, true, false),
            (ScreenCorners.BottomRight, true, true), (ScreenCorners.BottomLeft, false, true),
        })
        {
            if ((corners & (int)corner) == 0)
            {
                continue;
            }
            var shape = new StreamGeometry();
            using (var path = shape.Open())
            {
                Point At(double x, double y) => new(right ? width - x : x, bottom ? height - y : y);
                path.BeginFigure(At(0, 0), isFilled: true, isClosed: true);
                path.PolyLineTo([At(arm, 0), At(arm, thick), At(thick, thick), At(thick, arm), At(0, arm)], isStroked: true, isSmoothJoin: false);
            }
            shape.Freeze();
            // A few widening see-through outlines make the halo.
            for (var step = 3; step >= 1; step--)
            {
                var pen = new Pen(soft, thick * step * 0.8) { LineJoin = PenLineJoin.Round };
                pen.Freeze();
                drawing.DrawGeometry(null, pen, shape);
            }
            drawing.DrawGeometry(core, null, shape);
        }
    }

    private static T Frozen<T>(T brush)
        where T : Brush
    {
        brush.Freeze();
        return brush;
    }
}
