using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Shows banners styled like the game's own notifier: a wide dark semi-transparent rounded panel with a thin lighter
/// border, an optional icon in a small rounded frame on the left and large bold white text centred in the rest.
/// Banners stack (oldest first, a small gap apart) in one click-through, never-activated window at the configured
/// place inside <c>area</c> (the game's client area), sized from the client-area height (<see cref="BannerMetrics"/>).
/// One banner per key (<see cref="BannerStack{T}"/>): showing a key again replaces that banner and restarts its time;
/// each banner disappears after the configured seconds. Must be created on, and is used from, the UI thread; calls
/// from other threads are marshalled.
/// </summary>
internal sealed class BannerService(ISettingsSection settings, Func<PixelRect> area, Dispatcher dispatcher) : IBannerService
{
    private readonly BannerStack<Shown> _stack = new();
    private AlertWindow? _window;
    private StackPanel? _panel;

    public void Show(string text) => Show(text, icon: null, key: null);

    public void Show(string text, TemplateImageData? icon, string? key)
    {
        ArgumentNullException.ThrowIfNull(text);
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                ShowCore(text, icon, key);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Banner failed: {ex.Message}");
            }
        });
    }

    private void ShowCore(string text, TemplateImageData? icon, string? key)
    {
        var current = settings.Get<AlertSettings>();
        var bounds = area();
        EnsureWindow(bounds);
        var scale = _window!.PixelScale is > 0 and var s && double.IsFinite(s) ? s : 1;

        var shown = new Shown(BuildContent(text, icon, BannerMetrics.For(bounds.Height), scale));
        if (_stack.Put(key, shown) is { } replaced)
        {
            replaced.Timer?.Stop();
        }
        shown.Timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromSeconds(current.BannerSeconds) };
        shown.Timer.Tick += (_, _) =>
        {
            shown.Timer.Stop();
            if (_stack.Remove(shown))
            {
                Relayout();
            }
        };
        shown.Timer.Start();
        Relayout();
    }

    private void EnsureWindow(PixelRect bounds)
    {
        if (_window is not null)
        {
            return;
        }
        _panel = new StackPanel { IsHitTestVisible = false };
        _window = new AlertWindow { SizeToContent = SizeToContent.WidthAndHeight, Content = _panel };
        _window.PlaceInPixels(new PixelRect(bounds.X, bounds.Y, 1, 1)); // lands the window on the game's monitor, so DPI is right
        _window.Show();
    }

    /// <summary>Puts the stack's banners in the window in order and moves the window to the configured place; closes it when empty.</summary>
    private void Relayout()
    {
        if (_window is null || _panel is null)
        {
            return;
        }
        if (_stack.Count == 0)
        {
            _window.Close();
            _window = null;
            _panel = null;
            return;
        }

        var current = settings.Get<AlertSettings>();
        var bounds = area();
        var scale = _window.PixelScale is > 0 and var s && double.IsFinite(s) ? s : 1;
        var metrics = BannerMetrics.For(bounds.Height);
        var alignment = BannerLayout.Column(current.BannerPlacement) switch
        {
            0 => HorizontalAlignment.Left,
            2 => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center,
        };

        _panel.Children.Clear();
        for (var i = 0; i < _stack.Count; i++)
        {
            var element = _stack.Items[i].Item.Element;
            element.HorizontalAlignment = alignment;
            element.Margin = new Thickness(0, i == 0 ? 0 : metrics.Gap / scale, 0, 0);
            _panel.Children.Add(element);
        }
        _window.UpdateLayout();

        var width = (int)Math.Ceiling(_window.ActualWidth * scale);
        var height = (int)Math.Ceiling(_window.ActualHeight * scale);
        var position = BannerLayout.Position(bounds, width, height, current.BannerPlacement, scale);
        _window.PlaceInPixels(new PixelRect(position.X, position.Y, width, height));
    }

    /// <summary>
    /// One banner's look, sized from <paramref name="metrics"/> (physical pixels) for a window <paramref name="scale"/>
    /// pixels per unit. Plain WPF shapes; the icon is the player's own calibrated template, never shipped art.
    /// </summary>
    internal static FrameworkElement BuildContent(string text, TemplateImageData? icon, BannerMetrics metrics, double scale = 1)
    {
        double U(double pixels) => pixels / scale;
        var h = U(metrics.Height);
        var border = U(metrics.Border);
        var pad = (h - U(metrics.IconSize)) / 2;

        var label = new TextBlock
        {
            Text = text,
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = U(metrics.FontSize),
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(pad * 2, 0, pad * 2, 0),
        };

        var grid = new Grid { MinHeight = h - 2 * border };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (ToImage(icon) is { } image)
        {
            var frame = new Border
            {
                Width = U(metrics.IconSize),
                Height = U(metrics.IconSize),
                Margin = new Thickness(pad - border, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(U(metrics.CornerRadius) * 0.6),
                BorderThickness = new Thickness(border),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0xC8, 0xD4, 0xE0)),
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x10, 0x14, 0x1A)),
                ClipToBounds = true,
                Child = new Image { Source = image, Stretch = Stretch.UniformToFill },
            };
            RenderOptions.SetBitmapScalingMode(frame.Child, BitmapScalingMode.HighQuality);
            grid.Children.Add(frame);
        }
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        var plate = new Border
        {
            MinWidth = U(metrics.MinWidth),
            MaxWidth = U(metrics.MaxWidth),
            MinHeight = h,
            CornerRadius = new CornerRadius(U(metrics.CornerRadius)),
            BorderThickness = new Thickness(border),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0xB4, 0xC0, 0xCC)),
            Background = new LinearGradientBrush(Color.FromArgb(0xC8, 0x2A, 0x30, 0x38), Color.FromArgb(0xC8, 0x14, 0x18, 0x1E), 90),
            Child = grid,
            IsHitTestVisible = false,
        };
        plate.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        return plate;
    }

    /// <summary>The calibrated icon as a WPF image, or null without one (or an unusable one).</summary>
    internal static BitmapSource? ToImage(TemplateImageData? icon)
    {
        if (icon is null || icon.Width <= 0 || icon.Height <= 0 || icon.Bgra.Length < icon.Width * icon.Height * 4)
        {
            return null;
        }
        var bitmap = BitmapSource.Create(
            icon.Width, icon.Height, 96, 96, PixelFormats.Bgra32, null, icon.Bgra.ToArray(), icon.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private sealed class Shown(FrameworkElement element)
    {
        public FrameworkElement Element { get; } = element;

        public DispatcherTimer? Timer { get; set; }
    }
}
