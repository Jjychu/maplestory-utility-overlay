using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using FlowDirection = System.Windows.FlowDirection;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// A small picture of the screen, showing where one layer sits: a click on a side or a corner switches it on or off, and
/// dragging inwards makes the layer thicker. Only what the pattern can change reacts. As on the timeline, a drag is
/// written to the layer when the button is let go.
/// </summary>
internal sealed class ScreenGlowPlacement : FrameworkElement
{
    internal const double ScreenWidth = 160;
    internal const double ScreenHeight = 90;
    private const double Frame = 12;
    private const double Corner = 20;
    private const double ClickSlack = 3;

    private IScreenGlowChoice? _layer;
    private Point? _from;
    private int? _dragged;
    private int _hover;

    /// <summary>A click or a drag has changed the layer.</summary>
    public event Action? Edited;

    public void Show(IScreenGlowChoice? layer)
    {
        if (!ReferenceEquals(layer, _layer))
        {
            (_from, _dragged) = (null, null);
        }
        _layer = layer;
        ToolTip = layer is null ? null : Hint(layer.Pattern);
        Cursor = layer is not null && ToolTip is not null ? Cursors.Hand : null;
        InvalidateVisual();
    }

    /// <summary>What can be done to this pattern here, or null for one that is the same all over.</summary>
    internal static string? Hint(ScreenGlowPattern pattern)
    {
        var part = ScreenGlowLimits.HasSides(pattern) ? "Click a side to switch it on or off." : ScreenGlowLimits.HasCorners(pattern) ? "Click a corner to switch it on or off." : null;
        var size = Sizes(pattern) ? "Drag inwards to make it bigger, outwards to make it smaller." : null;
        return part is null && size is null ? null : string.Join(" ", new[] { part, size }.OfType<string>());
    }

    private static bool Sizes(ScreenGlowPattern pattern) => ScreenGlowLimits.HasSize(pattern) || pattern == ScreenGlowPattern.CinemaBars;

    private int SizeOf(IScreenGlowChoice layer) => _dragged ?? (layer.Pattern == ScreenGlowPattern.CinemaBars ? layer.BarPercent : layer.SizePercent);

    // The bit of the side or corner the point is nearest to.
    private static int PartAt(ScreenGlowPattern pattern, Point at)
    {
        if (ScreenGlowLimits.HasCorners(pattern))
        {
            return (int)((at.X < ScreenWidth / 2, at.Y < ScreenHeight / 2) switch
            {
                (true, true) => ScreenCorners.TopLeft,
                (false, true) => ScreenCorners.TopRight,
                (false, false) => ScreenCorners.BottomRight,
                _ => ScreenCorners.BottomLeft,
            });
        }
        return ScreenGlowLimits.HasSides(pattern)
            ? (int)new[] { (ScreenSides.Top, at.Y), (ScreenSides.Right, ScreenWidth - at.X), (ScreenSides.Bottom, ScreenHeight - at.Y), (ScreenSides.Left, at.X) }.MinBy(s => s.Item2).Item1
            : 0;
    }

    // How far in from the edge the drag started at a point is.
    private static double Depth(ScreenGlowPattern pattern, Point from, Point at)
    {
        var across = from.X < ScreenWidth / 2 ? at.X : ScreenWidth - at.X;
        var down = from.Y < ScreenHeight / 2 ? at.Y : ScreenHeight - at.Y;
        if (pattern == ScreenGlowPattern.CinemaBars)
        {
            return down;
        }
        if (pattern == ScreenGlowPattern.CornerMarks)
        {
            return (across + down) / 2;
        }
        return Math.Min(from.X, ScreenWidth - from.X) < Math.Min(from.Y, ScreenHeight - from.Y) ? across : down;
    }

    internal void Press(Point at) => _from = _layer is { } layer && Hint(layer.Pattern) is not null ? at : null;

    internal void DragTo(Point at)
    {
        if (_from is not { } from || _layer is not { } layer || !Sizes(layer.Pattern) || (_dragged is null && (at - from).Length < ClickSlack))
        {
            return;
        }
        var moved = Depth(layer.Pattern, from, at) - Depth(layer.Pattern, from, from);
        _dragged = layer.Pattern == ScreenGlowPattern.CinemaBars
            ? Math.Clamp((int)Math.Round(layer.BarPercent + moved / ScreenHeight * 100), ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent)
            : Math.Clamp((int)Math.Round((layer.SizePercent + moved / (layer.Pattern == ScreenGlowPattern.CornerMarks ? Corner : Frame) * 100) / 5) * 5,
                ScreenGlowLimits.MinSizePercent, ScreenGlowLimits.MaxSizePercent);
        InvalidateVisual();
    }

    internal void Release()
    {
        if (_from is not { } from || _layer is not { } layer)
        {
            return;
        }
        var size = _dragged;
        (_from, _dragged) = (null, null);
        if (size is { } dragged && layer.Pattern == ScreenGlowPattern.CinemaBars)
        {
            layer.BarPercent = dragged;
        }
        else if (size is not null)
        {
            layer.SizePercent = size.Value;
        }
        else if (ScreenGlowLimits.HasCorners(layer.Pattern))
        {
            layer.Corners = Toggled(layer.Corners, PartAt(layer.Pattern, from));
        }
        else if (ScreenGlowLimits.HasSides(layer.Pattern))
        {
            layer.Sides = Toggled(layer.Sides, PartAt(layer.Pattern, from));
        }
        InvalidateVisual();
        Edited?.Invoke();
    }

    // The last one stays on.
    private static int Toggled(int parts, int part) => (parts ^ part) is var left and not 0 ? left : parts;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Press(e.GetPosition(this));
        if (_from is not null)
        {
            CaptureMouse();
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        DragTo(e.GetPosition(this));
        var part = _layer is { } layer ? PartAt(layer.Pattern, e.GetPosition(this)) : 0;
        if (part != _hover)
        {
            _hover = part;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = 0;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Release();
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        (_from, _dragged) = (null, null);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(ScreenWidth, ScreenHeight);

    protected override void OnRender(DrawingContext dc)
    {
        var text = TryFindResource("Theme.Text") as Brush ?? Brushes.Gray;
        var muted = TryFindResource("Theme.Muted") as Brush ?? Brushes.Gray;
        var line = TryFindResource("Theme.Control") as Brush ?? Brushes.Gray;
        var back = TryFindResource("Theme.Bg") as Brush ?? Brushes.Black;
        var screen = new Rect(0, 0, ScreenWidth, ScreenHeight);
        dc.DrawRoundedRectangle(back, new Pen(line, 1), screen, 4, 4);
        if (_layer is not { } layer)
        {
            return;
        }
        var parsed = AlertColor.ParseOr(layer.GlowColor, AlertColor.DefaultGlow);
        var colour = Color.FromRgb(parsed.R, parsed.G, parsed.B);
        var on = new SolidColorBrush(colour) { Opacity = 0.35 + 0.65 * layer.Intensity };
        var pattern = layer.Pattern;
        var size = SizeOf(layer);

        dc.PushClip(new RectangleGeometry(screen, 4, 4));
        if (ScreenGlowLimits.HasCorners(pattern))
        {
            var reach = pattern == ScreenGlowPattern.CornerMarks ? Corner * size / 100 : Corner * 1.3;
            foreach (var (bit, at, x, y) in new[]
                     {
                         (ScreenCorners.TopLeft, new Point(0, 0), 1, 1), (ScreenCorners.TopRight, new Point(ScreenWidth, 0), -1, 1),
                         (ScreenCorners.BottomRight, new Point(ScreenWidth, ScreenHeight), -1, -1), (ScreenCorners.BottomLeft, new Point(0, ScreenHeight), 1, -1),
                     })
            {
                var brush = PartBrush(on, text, (layer.Corners & (int)bit) != 0, _hover == (int)bit);
                if (pattern == ScreenGlowPattern.CornerMarks)
                {
                    var thick = Math.Max(2, reach / 5);
                    dc.DrawRectangle(brush, null, new Rect(at, at + new Vector(x * reach, y * thick)));
                    dc.DrawRectangle(brush, null, new Rect(at + new Vector(0, y * thick), at + new Vector(x * thick, y * reach)));
                }
                else
                {
                    dc.DrawEllipse(brush, null, at, reach, reach);
                }
            }
        }
        else if (pattern == ScreenGlowPattern.CinemaBars)
        {
            var bar = ScreenHeight * size / 100;
            dc.DrawRectangle(on, null, new Rect(0, 0, ScreenWidth, bar));
            dc.DrawRectangle(on, null, new Rect(0, ScreenHeight - bar, ScreenWidth, bar));
        }
        else if (ScreenGlowLimits.HasSize(pattern))
        {
            var depth = Math.Min(Frame * size / 100, ScreenHeight / 2);
            var soft = pattern is ScreenGlowPattern.Edges or ScreenGlowPattern.Vignette;
            foreach (var (bit, box, away) in new[]
                     {
                         (ScreenSides.Top, new Rect(0, 0, ScreenWidth, depth), new Point(0, 1)),
                         (ScreenSides.Right, new Rect(ScreenWidth - depth, 0, depth, ScreenHeight), new Point(-1, 0)),
                         (ScreenSides.Bottom, new Rect(0, ScreenHeight - depth, ScreenWidth, depth), new Point(0, -1)),
                         (ScreenSides.Left, new Rect(0, 0, depth, ScreenHeight), new Point(1, 0)),
                     })
            {
                var shown = !ScreenGlowLimits.HasSides(pattern) || (layer.Sides & (int)bit) != 0;
                Brush brush = on;
                if (soft)
                {
                    var from = new Point(away.X < 0 ? 1 : 0, away.Y < 0 ? 1 : 0);
                    brush = new LinearGradientBrush(colour, Color.FromArgb(0, colour.R, colour.G, colour.B), from, from + (Vector)away) { Opacity = on.Opacity };
                }
                dc.DrawRectangle(PartBrush(brush, text, shown, ScreenGlowLimits.HasSides(pattern) && _hover == (int)bit), null, box);
            }
        }
        else
        {
            on.Opacity *= 0.35;
            dc.DrawRectangle(on, null, screen);
        }
        dc.Pop();

        var words = new FormattedText(
            Sizes(pattern) ? $"Size {size}%" : Hint(pattern) is null ? "Whole screen" : "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, _dragged is null ? muted : text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(words, new Point((ScreenWidth - words.Width) / 2, (ScreenHeight - words.Height) / 2));
    }

    // One that is off is a faint grey, so there is something to click; the one under the pointer stands out.
    private static Brush PartBrush(Brush on, Brush off, bool shown, bool hover)
    {
        var brush = (shown ? on : off).Clone();
        brush.Opacity = shown ? brush.Opacity * (hover ? 0.75 : 1) : hover ? 0.3 : 0.12;
        return brush;
    }
}
