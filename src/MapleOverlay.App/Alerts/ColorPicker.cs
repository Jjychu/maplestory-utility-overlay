using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.Core.Alerts;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Ready-made swatches beside a saturation and brightness square with a hue slider under it, and the colour as
/// <c>#RRGGBB</c>.
/// </summary>
internal sealed class ColorPicker : StackPanel
{
    private const int Columns = 3;
    private const double SwatchSize = 24;
    private const double SwatchGap = 4;
    private const double Square = 188;
    private const double BarHeight = 16;
    private const double BarGap = 8;
    private const double RowHeight = 28;

    /// <summary>The height of the right side, which the swatch grid fills with whole rows.</summary>
    private const double SideHeight = Square + BarGap + BarHeight + BarGap + RowHeight;

    /// <summary>The darkest the square goes: a darker glow can hardly be seen over the game.</summary>
    private const double MinValue = 0.2;

    /// <summary>A row for each hue, light to deep, all bright enough to show over the game.</summary>
    private static readonly string[] Palette =
    [
        "#FFFFFF", "#FFF3B0", "#D6F6FF",
        "#FF8A8A", "#FF3B3B", "#E8002A",
        "#FFC285", "#FF9A1F", "#FF6A00",
        "#FFF56B", "#FFEA00", "#FFC800",
        "#C6FF4D", "#3BFF3B", "#00E676",
        "#8CFBFF", "#00F0FF", "#00FFC3",
        "#8CC8FF", "#33B5FF", "#3D6BFF",
        "#D0A6FF", "#A855FF", "#7B3DFF",
        "#FFA6E7", "#FF4FD8", "#FF1F8F",
    ];

    private readonly List<Button> _swatches = [];
    private readonly Rectangle _hueLayer = new() { Width = Square, Height = Square };
    private readonly Canvas _square = new() { Width = Square, Height = Square, Cursor = Cursors.Cross };
    private readonly Canvas _bar = new() { Width = Square, Height = BarHeight, Cursor = Cursors.Hand, Margin = new Thickness(0, BarGap, 0, BarGap) };
    private readonly Border _marker = Ring(12, 12, 6);
    private readonly Border _thumb = Ring(8, BarHeight + 4, 3);
    private readonly TextBox _hex = new() { Width = 90, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _preview = new()
    {
        Height = 24,
        Margin = new Thickness(8, 0, 8, 0),
        CornerRadius = new CornerRadius(5),
        BorderThickness = new Thickness(1),
        VerticalAlignment = VerticalAlignment.Center,
    };
    private double _hue;
    private double _saturation;
    private double _value = 1;
    private string _shown = "";

    public ColorPicker()
    {
        Orientation = System.Windows.Controls.Orientation.Horizontal;

        var grid = new UniformGrid
        {
            Columns = Columns,
            Rows = (int)((SideHeight + SwatchGap) / (SwatchSize + SwatchGap)),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 12 - SwatchGap, -SwatchGap),
        };
        foreach (var color in Palette.Take(grid.Rows * Columns))
        {
            grid.Children.Add(Swatch(color));
        }

        _square.Children.Add(_hueLayer);
        _square.Children.Add(Shade(Colors.White, Color.FromArgb(0, 255, 255, 255), new Point(1, 0)));
        _square.Children.Add(Shade(Color.FromArgb(0, 0, 0, 0), Color.FromArgb((byte)Math.Round((1 - MinValue) * 255), 0, 0, 0), new Point(0, 1)));
        _square.Children.Add(_marker);
        Drag(_square, at =>
        {
            _saturation = Math.Clamp(at.X / Square, 0, 1);
            _value = 1 - Math.Clamp(at.Y / Square, 0, 1) * (1 - MinValue);
            Preview();
        });

        var rainbow = new LinearGradientBrush { EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++)
        {
            var (r, g, b) = FromHsv(i * 60 % 360, 1, 1);
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(r, g, b), i / 6.0));
        }
        _bar.Children.Add(new Border { Width = Square, Height = BarHeight, CornerRadius = new CornerRadius(4), Background = rainbow });
        _bar.Children.Add(_thumb);
        Drag(_bar, at =>
        {
            _hue = Math.Clamp(at.X / Square, 0, 1) * 359.9;
            Preview();
        });

        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                TakeHex();
                e.Handled = true;
            }
        };
        _hex.LostKeyboardFocus += (_, _) => TakeHex();
        // The label is scaled to the button's box, so it can't be cut off whatever font it ends up with.
        var done = new Button
        {
            Content = new Viewbox { Child = new TextBlock { Text = "Done" } },
            Padding = new Thickness(12, 5, 12, 5),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
        };
        done.Click += (_, _) => Done?.Invoke();
        DockPanel.SetDock(_hex, Dock.Left);
        DockPanel.SetDock(done, Dock.Right);
        _preview.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
        // The preview comes last, so it takes the room between the hex box and Done.
        var row = new DockPanel { Width = Square, Height = RowHeight, Children = { _hex, done, _preview } };

        Children.Add(grid);
        Children.Add(new StackPanel { Children = { _square, _bar, row } });
        Show(new AlertColor(255, 255, 255));
    }

    /// <summary>The player picked a colour, as <c>#RRGGBB</c>.</summary>
    public event Action<string>? Picked;

    /// <summary>The player pressed Done.</summary>
    public event Action? Done;

    /// <summary>Shows <paramref name="color"/> without raising <see cref="Picked"/>.</summary>
    public void Show(AlertColor color)
    {
        var (hue, saturation, value) = ToHsv(color.R, color.G, color.B);
        // A grey has no hue and black no saturation: keep what the player had.
        if (saturation > 0)
        {
            _hue = hue;
        }
        if (value > 0)
        {
            _saturation = saturation;
        }
        _value = value;
        Update(color.ToHex());
    }

    /// <summary>Shows <paramref name="color"/> and picks it.</summary>
    public void Pick(AlertColor color)
    {
        Show(color);
        Picked?.Invoke(color.ToHex());
    }

    /// <summary>Shows the colour under the mouse in the picker only.</summary>
    private void Preview()
    {
        var (r, g, b) = FromHsv(_hue, _saturation, _value);
        Update($"#{r:X2}{g:X2}{b:X2}");
    }

    private void Update(string hex)
    {
        _shown = hex;
        _hex.Text = hex;
        AlertColor.TryParse(hex, out var chosenColor);
        _preview.Background = new SolidColorBrush(Color.FromRgb(chosenColor.R, chosenColor.G, chosenColor.B));
        var (r, g, b) = FromHsv(_hue, 1, 1);
        _hueLayer.Fill = new SolidColorBrush(Color.FromRgb(r, g, b));
        Canvas.SetLeft(_marker, _saturation * Square - _marker.Width / 2);
        Canvas.SetTop(_marker, Math.Clamp((1 - _value) / (1 - MinValue), 0, 1) * Square - _marker.Height / 2);
        Canvas.SetLeft(_thumb, _hue / 360 * Square - _thumb.Width / 2);
        Canvas.SetTop(_thumb, (BarHeight - _thumb.Height) / 2);
        foreach (var swatch in _swatches)
        {
            // Setting the ring again costs, and dragging comes through here on every movement.
            var chosen = (string)swatch.Tag == hex;
            if (swatch.ReadLocalValue(Control.BorderThicknessProperty) is Thickness edge && edge.Left == (chosen ? 2 : 1))
            {
                continue;
            }
            // A thin edge keeps white in sight on a light theme; the chosen one gets the heavy ring.
            swatch.BorderThickness = new Thickness(chosen ? 2 : 1);
            swatch.SetResourceReference(Control.BorderBrushProperty, chosen ? "Theme.Text" : "Theme.Control");
        }
    }

    private void TakeHex()
    {
        if (AlertColor.TryParse(_hex.Text, out var color) && color.ToHex() != _shown)
        {
            Pick(color);
        }
    }

    private Button Swatch(string color)
    {
        var box = new FrameworkElementFactory(typeof(Border));
        box.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        box.SetBinding(Border.BackgroundProperty, Templated(nameof(Button.Background)));
        box.SetBinding(Border.BorderBrushProperty, Templated(nameof(Button.BorderBrush)));
        box.SetBinding(Border.BorderThicknessProperty, Templated(nameof(Button.BorderThickness)));
        AlertColor.TryParse(color, out var parsed);
        var button = new Button
        {
            Width = SwatchSize,
            Height = SwatchSize,
            Margin = new Thickness(0, 0, SwatchGap, SwatchGap),
            Background = new SolidColorBrush(Color.FromRgb(parsed.R, parsed.G, parsed.B)),
            ToolTip = color,
            Tag = color,
            Cursor = Cursors.Hand,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = box },
        };
        button.Click += (_, _) =>
        {
            Pick(parsed);
        };
        _swatches.Add(button);
        return button;
    }

    private static System.Windows.Data.Binding Templated(string path) =>
        new(path) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent };

    /// <summary>
    /// Calls <paramref name="at"/> while the left button is held on <paramref name="surface"/>, and picks the colour
    /// once it is let go. Not on every movement: each pick is saved to the settings file, and a mouse can move a
    /// thousand times a second, each a redraw of the whole pop-up; both cost far too much. The position is read
    /// about 60 times a second instead.
    /// </summary>
    private void Drag(Canvas surface, Action<Point> at)
    {
        var before = "";
        var last = new Point();
        void Follow(Point point)
        {
            if (point != last)
            {
                at(last = point);
            }
        }
        var follow = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        follow.Tick += (_, _) => Follow(Mouse.GetPosition(surface));
        surface.MouseLeftButtonDown += (_, e) =>
        {
            before = _shown;
            surface.CaptureMouse();
            at(last = e.GetPosition(surface));
            follow.Start();
        };
        surface.MouseLeftButtonUp += (_, e) =>
        {
            if (surface.IsMouseCaptured)
            {
                Follow(e.GetPosition(surface));
                surface.ReleaseMouseCapture();
            }
        };
        // Also when the capture is taken away, as by the pop-up closing.
        surface.LostMouseCapture += (_, _) =>
        {
            follow.Stop();
            if (_shown != before)
            {
                before = _shown;
                Picked?.Invoke(_shown);
            }
        };
    }

    private static Rectangle Shade(Color from, Color to, Point end) =>
        new() { Width = Square, Height = Square, Fill = new LinearGradientBrush(from, to, new Point(0, 0), end) };

    /// <summary>A white ring with a dark edge, so it shows on any colour.</summary>
    private static Border Ring(double width, double height, double radius) => new()
    {
        Width = width,
        Height = height,
        CornerRadius = new CornerRadius(radius),
        BorderThickness = new Thickness(1),
        BorderBrush = Brushes.Black,
        IsHitTestVisible = false,
        Child = new Border { CornerRadius = new CornerRadius(radius - 1), BorderThickness = new Thickness(2), BorderBrush = Brushes.White },
    };

    internal static (byte R, byte G, byte B) FromHsv(double hue, double saturation, double value)
    {
        double Channel(double n)
        {
            var k = (n + hue / 60) % 6;
            return value - value * saturation * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1)));
        }
        return ((byte)Math.Round(Channel(5) * 255), (byte)Math.Round(Channel(3) * 255), (byte)Math.Round(Channel(1) * 255));
    }

    internal static (double Hue, double Saturation, double Value) ToHsv(byte red, byte green, byte blue)
    {
        double r = red / 255.0, g = green / 255.0, b = blue / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var span = max - Math.Min(r, Math.Min(g, b));
        var hue = span == 0 ? 0
            : max == r ? 60 * (((g - b) / span + 6) % 6)
            : max == g ? 60 * ((b - r) / span + 2)
            : 60 * ((r - g) / span + 4);
        return (hue, max == 0 ? 0 : span / max, max);
    }
}
