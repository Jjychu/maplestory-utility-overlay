using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// A banner's style and colour as the player set them (no colour: the style's own), and whether it appears at once
/// instead of with its entry animation.
/// </summary>
internal readonly record struct BannerLook(BannerStyle Style = BannerStyle.Classic, string? Color = null, bool SkipEntry = false)
{
    /// <summary>The look set for a banner source; the character detection note has no settings, so the usual one.</summary>
    public static BannerLook Of(AlertSettings s, BannerKind kind)
    {
        var source = kind switch
        {
            BannerKind.Burst => s.BurstBanner,
            BannerKind.Summon => s.SummonBanner,
            BannerKind.BossBind => s.BossBindBanner,
            BannerKind.Fight => s.FightBanner,
            _ => null,
        };
        return kind switch
        {
            BannerKind.Character => default,
            BannerKind.Skill => new(s.BannerStyle, s.BannerColor, s.BannerSkipEntry),
            _ => new(source!.Style, source.Color, source.SkipEntry),
        };
    }
}

/// <summary>Where a styled banner's solid part is inside its own size, in units: the "2x" counter goes beside that.</summary>
internal readonly record struct BannerSolidPart(double Left, double Right, double Top);

/// <summary>
/// The banner styles other than <see cref="BannerStyle.Classic"/> (which <see cref="BannerService.BuildContent"/> draws). Every
/// size is a share of the banner's height, so they follow the game window and the player's banner scale. Each is a
/// backdrop drawn once (<see cref="Backdrop"/>) with the icon and outlined text over it; only its short entrance
/// (<see cref="EntranceTime"/>) is animated, so a banner that is up costs nothing to keep there.
/// </summary>
internal static class BannerLooks
{
    public static readonly TimeSpan EntranceTime = TimeSpan.FromMilliseconds(220);

    /// <summary>The choices of a banner card's "Style" box, in order.</summary>
    public static readonly IReadOnlyList<KeyValuePair<BannerStyle, string>> Choices =
    [
        new(BannerStyle.Classic, "Classic"),
        new(BannerStyle.Ribbon, "Ribbon"),
        new(BannerStyle.ColorRibbon, "Colour ribbon"),
        new(BannerStyle.CrestRibbon, "Crest ribbon"),
        new(BannerStyle.SideFade, "Side fade"),
        new(BannerStyle.Medallion, "Medallion"),
        new(BannerStyle.Underline, "Underline"),
        new(BannerStyle.LightStreak, "Light streak"),
        new(BannerStyle.ColorHaze, "Colour haze"),
    ];

    private static readonly Color Dark = Color.FromRgb(0x0A, 0x0D, 0x12);
    private static readonly Color Urgent = Color.FromRgb(0xFF, 0x5A, 0x3C);

    /// <summary>How far above the band the crest ribbon's icon reaches, in banner heights.</summary>
    internal const double CrestRise = 0.7;

    /// <summary>A style's colour until the player picks one.</summary>
    public static Color DefaultColor(BannerStyle style) => style switch
    {
        BannerStyle.Classic => Color.FromRgb(0x2A, 0x30, 0x38),
        BannerStyle.ColorRibbon or BannerStyle.ColorHaze => Color.FromRgb(0x3D, 0x9B, 0xFF),
        _ => Color.FromRgb(0xFF, 0xD5, 0x4A),
    };

    private static Color Accent(BannerLook look, bool urgent) =>
        urgent ? Urgent : AlertColor.TryParse(look.Color, out var c) ? Color.FromRgb(c.R, c.G, c.B) : DefaultColor(look.Style);

    // Narrowest width, and the room kept free left and right of the icon and text (where the band fades), in banner heights.
    private static (double Min, double Left, double Right) Shape(BannerStyle style) => style switch
    {
        BannerStyle.Ribbon or BannerStyle.ColorRibbon => (7, 1.4, 1.4),
        BannerStyle.CrestRibbon => (6.5, 1.3, 1.3),
        BannerStyle.SideFade => (5.5, 0.2, 1.4),
        BannerStyle.Medallion => (4.8, 0, 0.3),
        BannerStyle.Underline => (5, 0.5, 0.5),
        BannerStyle.LightStreak => (7, 1, 1),
        _ => (6, 1.1, 1.1),
    };

    /// <summary>
    /// The banner in <paramref name="look"/>'s style. <paramref name="compact"/> is for the edit layout placeholder: a box of
    /// exactly <see cref="BannerMetrics.MinWidth"/> x <see cref="BannerMetrics.Height"/>, with less room at the
    /// sides and the text made smaller if need be.
    /// </summary>
    public static FrameworkElement Build(string text, ImageSource? icon, BannerMetrics metrics, double scale, BannerLook look, bool urgent, bool compact, out BannerSolidPart solid)
    {
        var h = metrics.Height / scale;
        var accent = Accent(look, urgent);
        var (min, left, right) = Shape(look.Style);
        if (icon is null)
        {
            left = Math.Max(left, 0.3); // the medallion's text starts where its icon would be
        }
        if (compact)
        {
            (left, right) = (Math.Min(left, 0.3), Math.Min(right, 0.3));
        }
        var crest = look.Style == BannerStyle.CrestRibbon && icon is not null;
        var rise = crest ? CrestRise * h : 0;
        solid = new(left * h * 0.7, right * h * 0.7, rise);

        var inline = icon is not null && !crest;
        var round = inline && look.Style == BannerStyle.Medallion;
        var iconSize = (round ? 1.1 : crest ? 0.86 : 0.8) * h;
        var gap = inline ? 0.16 * h : 0;
        var label = new OutlinedText
        {
            Text = text,
            FontSize = metrics.FontSize / scale,
            Outline = Math.Max(1, h * (look.Style == BannerStyle.LightStreak ? 0.11 : 0.08)),
            Margin = new Thickness(gap, crest ? 0.1 * h : 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        if (compact)
        {
            var room = metrics.MinWidth / scale - (left + right) * h - (inline ? iconSize : 0) - gap;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var wide = label.DesiredSize.Width - gap;
            if (wide > room)
            {
                label.FontSize *= Math.Max(0.1, room / wide) * 0.98;
            }
        }

        var row = new Grid
        {
            MinHeight = h,
            Margin = new Thickness(left * h, rise, right * h, 0),
            HorizontalAlignment = look.Style switch
            {
                BannerStyle.SideFade => HorizontalAlignment.Left,
                BannerStyle.Medallion => HorizontalAlignment.Stretch,
                _ => HorizontalAlignment.Center,
            },
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(label, 1);
        row.Children.Add(label);

        var root = new Grid { MinWidth = min * h, MaxWidth = metrics.MaxWidth / scale, MinHeight = h + rise, IsHitTestVisible = false };
        root.Children.Add(new Backdrop(look.Style, accent, h, rise, left * h, right * h, icon is not null));
        root.Children.Add(row);
        if (icon is not null)
        {
            var edge = look.Style is BannerStyle.ColorRibbon or BannerStyle.ColorHaze ? Colors.White : accent;
            var frame = Icon(icon, iconSize, h, edge, round);
            if (crest)
            {
                frame.VerticalAlignment = VerticalAlignment.Top;
                frame.HorizontalAlignment = HorizontalAlignment.Center;
                root.Children.Add(frame);
            }
            else
            {
                // The round icon is a little taller than the banner and hangs over it.
                frame.Margin = new Thickness(0, Math.Min(0, (h - iconSize) / 2), 0, Math.Min(0, (h - iconSize) / 2));
                row.Children.Add(frame);
            }
        }

        if (!look.SkipEntry)
        {
            Enter(root, look.Style, h);
        }
        if (!compact)
        {
            return root;
        }
        // The crest is taller than the box: it hangs over the box evenly at the top and bottom.
        (root.MinWidth, root.Margin) = (0, new Thickness(0, -rise / 2, 0, -rise / 2));
        return new Grid { Width = metrics.MinWidth / scale, Height = h, IsHitTestVisible = false, Children = { root } };
    }

    /// <summary>The "Nx" counter in these styles: outlined text in the banner's colour, with no panel, as tall as the banner.</summary>
    public static FrameworkElement BuildCounter(int count, BannerMetrics metrics, double scale, BannerLook look, bool urgent)
    {
        var h = metrics.Height / scale;
        var accent = Accent(look, urgent);
        var counter = new Grid
        {
            Height = h,
            IsHitTestVisible = false,
            Children =
            {
                new OutlinedText
                {
                    Text = $"{count}x", FontSize = metrics.FontSize / scale * 1.1, Outline = h * 0.11, Fill = Frozen(Mix(accent, Colors.White, 0.6)),
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };
        if (!look.SkipEntry)
        {
            counter.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, BannerService.FadeInTime));
        }
        return counter;
    }

    private static FrameworkElement Icon(ImageSource image, double size, double h, Color edge, bool round)
    {
        var picture = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        FrameworkElement Ring(double inset, Brush? fill, Color line, double thickness) => round
            ? new Ellipse { Margin = new Thickness(inset), Fill = fill, Stroke = Frozen(line), StrokeThickness = thickness }
            : new Border { Margin = new Thickness(inset), Background = fill, BorderBrush = Frozen(line), BorderThickness = new Thickness(thickness), CornerRadius = new CornerRadius(h * 0.1) };
        var line = h * (round ? 0.05 : 0.035);
        var frame = Ring(h * 0.025, picture, edge, line);
        RenderOptions.SetBitmapScalingMode(frame, BitmapScalingMode.HighQuality);
        return new Grid
        {
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Ring(0, Frozen(Dark), Dark, h * 0.03), frame },
        };
    }

    // Each style's way in: opening from the middle, wiping in from the left, settling from slightly large, or just fading.
    private static void Enter(FrameworkElement root, BannerStyle style, double h)
    {
        root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, BannerService.FadeInTime));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        DoubleAnimation From(double from, double to) => new(from, to, EntranceTime) { EasingFunction = ease };
        void Scale(double x, double y)
        {
            var scale = new ScaleTransform();
            root.RenderTransformOrigin = new Point(0.5, 0.5);
            root.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, From(x, 1));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, From(y, 1));
        }
        switch (style)
        {
            case BannerStyle.Ribbon or BannerStyle.ColorRibbon or BannerStyle.CrestRibbon:
                Scale(0.15, 1);
                break;
            case BannerStyle.LightStreak:
                Scale(1.4, 0.1);
                break;
            case BannerStyle.Medallion or BannerStyle.Underline:
                Scale(1.25, 1.25);
                break;
            case BannerStyle.SideFade:
                var slide = new TranslateTransform();
                root.RenderTransform = slide;
                slide.BeginAnimation(TranslateTransform.XProperty, From(-h, 0));
                break;
        }
    }

    internal static Color Mix(Color a, Color b, double part, byte alpha = 0xFF) => Color.FromArgb(
        alpha, (byte)(a.R * part + b.R * (1 - part)), (byte)(a.G * part + b.G * (1 - part)), (byte)(a.B * part + b.B * (1 - part)));

    private static Color Alpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>Everything behind a banner's icon and text, drawn once for its size.</summary>
    private sealed class Backdrop(BannerStyle style, Color accent, double h, double top, double fadeLeft, double fadeRight, bool hasIcon) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var height = ActualHeight - top;
            if (w <= 0 || height <= 0)
            {
                return;
            }
            var band = new Rect(0, top, w, height);
            var thin = Math.Max(1, h / 32);
            switch (style)
            {
                case BannerStyle.Ribbon:
                    dc.DrawRectangle(Fade(w, Alpha(Dark, 0xE8)), null, band);
                    dc.DrawRectangle(Line(w), null, new Rect(0, top, w, thin));
                    dc.DrawRectangle(Line(w), null, new Rect(0, top + height - thin, w, thin));
                    break;
                case BannerStyle.ColorRibbon:
                    dc.DrawRectangle(Fade(w, Mix(accent, Dark, 0.42, 0xF0)), null, band);
                    var white = Fade(w, Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF));
                    dc.DrawRectangle(white, null, new Rect(0, top + h * 0.07, w, thin * 0.75));
                    dc.DrawRectangle(white, null, new Rect(0, top + height - h * 0.07 - thin * 0.75, w, thin * 0.75));
                    break;
                case BannerStyle.CrestRibbon:
                    dc.DrawRectangle(Fade(w, Alpha(Dark, 0xE8)), null, band);
                    dc.DrawRectangle(Line(w), null, new Rect(0, top + height - thin, w, thin));
                    var hole = hasIcon ? h * 0.56 : 0; // the line stops short of the icon
                    dc.PushClip(new GeometryGroup
                    {
                        Children = { new RectangleGeometry(new Rect(0, top, w / 2 - hole, thin)), new RectangleGeometry(new Rect(w / 2 + hole, top, w / 2 - hole, thin)) },
                    });
                    dc.DrawRectangle(Line(w), null, new Rect(0, top, w, thin));
                    dc.Pop();
                    break;
                case BannerStyle.SideFade:
                    var end = Math.Clamp(1 - fadeRight / w, 0, 1);
                    dc.DrawRectangle(Across((0, Alpha(Dark, 0xF0)), (end, Alpha(Dark, 0xE8)), (1, Alpha(Dark, 0))), null, band);
                    dc.DrawRectangle(Across((0, accent), (1, Alpha(accent, 0))), null, new Rect(0, top + height - thin, w, thin));
                    dc.DrawRectangle(Frozen(accent), null, new Rect(0, top, h * 0.1, height));
                    break;
                case BannerStyle.Medallion:
                    var start = hasIcon ? h * 0.5 : 0; // the bar begins behind the round icon
                    var bar = new Rect(start, top + h * 0.09, w - start, height - h * 0.18);
                    var round = h * 0.41;
                    dc.DrawRoundedRectangle(Down(Color.FromArgb(0xF0, 0x26, 0x2C, 0x36), Color.FromArgb(0xF0, 0x10, 0x14, 0x1B)), new Pen(Frozen(accent), h * 0.045),
                        Rect.Inflate(bar, -h * 0.0225, -h * 0.0225), round, round);
                    break;
                case BannerStyle.Underline:
                    dc.DrawRectangle(Cloud(Alpha(Dark, 0xD8), 0.45), null, band);
                    var (y, half) = (top + height - h * 0.045, h * 0.04);
                    var taper = new StreamGeometry();
                    using (var g = taper.Open())
                    {
                        g.BeginFigure(new Point(0, y), true, true);
                        g.PolyLineTo([new Point(w / 2, y - half), new Point(w, y), new Point(w / 2, y + half)], true, false);
                    }
                    dc.DrawGeometry(Frozen(accent), null, taper);
                    break;
                case BannerStyle.LightStreak:
                    dc.DrawRectangle(Cloud(Alpha(Dark, 0xE0), 0.45), null, band);
                    var middle = top + height / 2;
                    dc.DrawRectangle(Glow(), null, new Rect(0, middle - h * 0.13, w, h * 0.26));
                    dc.DrawRectangle(Fade(w, Colors.White), null, new Rect(0, middle - thin / 2, w, thin));
                    break;
                case BannerStyle.ColorHaze:
                    dc.DrawRectangle(Cloud(Mix(accent, Dark, 0.48, 0xF0), 0.55), null, Rect.Inflate(band, 0, h * 0.2));
                    break;
            }
        }

        // Solid between the two ends, which fade out over a length that doesn't grow with the text.
        private Brush Fade(double w, Color color)
        {
            var (a, b) = Ends(w);
            return Across((0, Alpha(color, 0)), (a, color), (b, color), (1, Alpha(color, 0)));
        }

        private Brush Line(double w)
        {
            var (a, b) = Ends(w);
            return Across((0, Alpha(accent, 0)), (a, accent), (0.5, Colors.White), (b, accent), (1, Alpha(accent, 0)));
        }

        private (double A, double B) Ends(double w) => (Math.Min(0.5, fadeLeft / w), Math.Max(0.5, 1 - fadeRight / w));

        private Brush Glow() => Radial((0, Colors.White), (0.35, Alpha(accent, 0xE0)), (1, Alpha(accent, 0)));

        private static Brush Cloud(Color color, double solid) => Radial((0, color), (solid, color), (1, Alpha(color, 0)));

        private static Brush Radial(params (double At, Color Color)[] stops) => Done(new RadialGradientBrush(Stops(stops)));

        private static Brush Across(params (double At, Color Color)[] stops) => Done(new LinearGradientBrush(Stops(stops), 0));

        private static Brush Down(Color from, Color to) => Done(new LinearGradientBrush(from, to, 90));

        private static GradientStopCollection Stops((double At, Color Color)[] stops) => new(stops.Select(s => new GradientStop(s.Color, s.At)));

        private static Brush Done(Brush brush)
        {
            brush.Freeze();
            return brush;
        }
    }
}

/// <summary>Bold text with a dark outline behind it, so it reads over anything; wraps when it is given less room.</summary>
internal sealed class OutlinedText : FrameworkElement
{
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private FormattedText? _text;

    public string Text { get; init; } = "";

    public double FontSize { get; set; } = 12;

    /// <summary>How wide the pen around the letters is: half of it shows outside them.</summary>
    public double Outline { get; init; } = 1;

    public Brush Fill { get; init; } = Brushes.White;

    /// <summary>For tests: whether the text takes one line at the size it was last given.</summary>
    internal bool OneLine => _text is { } t && t.Height < FontSize * 2;

    protected override Size MeasureOverride(Size availableSize)
    {
        _text = new FormattedText(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Bold, FontSize, Fill, 1) { TextAlignment = TextAlignment.Left };
        var natural = _text.WidthIncludingTrailingWhitespace;
        var room = availableSize.Width - Outline;
        // A little over the text's own width, or rounding could wrap it.
        _text.MaxTextWidth = Math.Max(1, double.IsFinite(room) ? Math.Min(natural + 1, room) : natural + 1);
        _text.TextAlignment = TextAlignment.Center;
        return new Size(Math.Min(_text.MaxTextWidth + Outline, availableSize.Width), Math.Min(_text.Height, availableSize.Height));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_text is null)
        {
            return;
        }
        var letters = _text.BuildGeometry(new Point(Outline / 2, 0));
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x11)), Outline) { LineJoin = PenLineJoin.Round };
        drawingContext.DrawGeometry(null, pen, letters);
        drawingContext.DrawGeometry(Fill, null, letters);
    }
}
