using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>Hue around the circle, saturation outwards, brightness on a slider, and the colour as <c>#RRGGBB</c>.</summary>
internal sealed class ColorWheel : StackPanel
{
    private const int Size = 140;

    private readonly Ellipse _marker = new() { Width = 10, Height = 10, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Canvas _wheel = new() { Width = Size, Height = Size, Cursor = Cursors.Cross };
    private readonly Slider _brightness = new() { Minimum = 0.2, Maximum = 1, Width = Size, Margin = new Thickness(0, 6, 0, 4) };
    private readonly TextBox _hex = new() { Width = 90, HorizontalAlignment = HorizontalAlignment.Center };
    private double _hue;
    private double _saturation;
    private bool _showing;

    public ColorWheel()
    {
        _wheel.Children.Add(new Image { Source = Disc(), Width = Size, Height = Size });
        _wheel.Children.Add(_marker);
        _wheel.MouseLeftButtonDown += (_, e) =>
        {
            _wheel.CaptureMouse();
            PickAt(e.GetPosition(_wheel));
        };
        _wheel.MouseMove += (_, e) =>
        {
            if (_wheel.IsMouseCaptured)
            {
                PickAt(e.GetPosition(_wheel));
            }
        };
        _wheel.MouseLeftButtonUp += (_, _) => _wheel.ReleaseMouseCapture();
        _brightness.ValueChanged += (_, _) =>
        {
            if (!_showing)
            {
                Publish();
            }
        };
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                TakeHex();
                e.Handled = true;
            }
        };
        _hex.LostKeyboardFocus += (_, _) => TakeHex();
        Children.Add(_wheel);
        Children.Add(_brightness);
        Children.Add(_hex);
    }

    /// <summary>The player picked a colour, as <c>#RRGGBB</c>.</summary>
    public event Action<string>? Picked;

    /// <summary>Shows <paramref name="color"/> without raising <see cref="Picked"/>.</summary>
    public void Show(AlertColor color)
    {
        _showing = true;
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var span = max - Math.Min(r, Math.Min(g, b));
        _hue = span == 0 ? 0
            : max == r ? 60 * (((g - b) / span + 6) % 6)
            : max == g ? 60 * ((b - r) / span + 2)
            : 60 * ((r - g) / span + 4);
        _saturation = max == 0 ? 0 : span / max;
        _brightness.Value = max;
        _hex.Text = color.ToHex();
        PlaceMarker();
        _showing = false;
    }

    private void PickAt(Point at)
    {
        double dx = at.X - Size / 2.0, dy = at.Y - Size / 2.0;
        _hue = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
        _saturation = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / (Size / 2.0));
        PlaceMarker();
        Publish();
    }

    private void Publish()
    {
        var (r, g, b) = FromHsv(_hue, _saturation, _brightness.Value);
        var hex = $"#{r:X2}{g:X2}{b:X2}";
        _hex.Text = hex;
        Picked?.Invoke(hex);
    }

    private void TakeHex()
    {
        if (AlertColor.TryParse(_hex.Text, out var color) && color.ToHex() != _hex.Tag as string)
        {
            _hex.Tag = color.ToHex();
            Show(color);
            Picked?.Invoke(color.ToHex());
        }
    }

    private void PlaceMarker()
    {
        var radius = _saturation * Size / 2.0;
        var angle = _hue * Math.PI / 180;
        Canvas.SetLeft(_marker, Size / 2.0 + radius * Math.Cos(angle) - _marker.Width / 2);
        Canvas.SetTop(_marker, Size / 2.0 + radius * Math.Sin(angle) - _marker.Height / 2);
    }

    internal static (byte R, byte G, byte B) FromHsv(double hue, double saturation, double value)
    {
        double Channel(double n)
        {
            var k = (n + hue / 60) % 6;
            return value - value * saturation * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1)));
        }
        return ((byte)Math.Round(Channel(5) * 255), (byte)Math.Round(Channel(3) * 255), (byte)Math.Round(Channel(1) * 255));
    }

    private static BitmapSource Disc()
    {
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                double dx = x + 0.5 - Size / 2.0, dy = y + 0.5 - Size / 2.0;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                var alpha = Math.Clamp(Size / 2.0 - distance, 0, 1);
                if (alpha <= 0)
                {
                    continue;
                }
                var (r, g, b) = FromHsv(
                    (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360, Math.Min(1, distance / (Size / 2.0)), 1);
                var i = (y * Size + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (b, g, r, (byte)(alpha * 255));
            }
        }
        var bitmap = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Bgra32, null, pixels, Size * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
