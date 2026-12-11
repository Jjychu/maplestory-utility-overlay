using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Shows a banner styled like the in-game notifier (dark rounded plate, soft gold border, white text) in its
/// own click-through window at the configured place inside <c>area</c> (the game's client area). One banner
/// at a time: a new one replaces the old. Must be created on, and is used from, the UI thread; calls from
/// other threads are marshalled.
/// </summary>
internal sealed class BannerService(ISettingsSection settings, Func<PixelRect> area, Dispatcher dispatcher) : IBannerService
{
    private AlertWindow? _window;
    private DispatcherTimer? _timer;

    public void Show(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                ShowCore(text);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Banner failed: {ex.Message}");
            }
        });
    }

    private void ShowCore(string text)
    {
        Dismiss();
        var current = settings.Get<AlertSettings>();
        var bounds = area();

        var window = new AlertWindow { SizeToContent = SizeToContent.WidthAndHeight, Content = BuildContent(text) };
        window.PlaceInPixels(new PixelRect(bounds.X, bounds.Y, 1, 1)); // lands the window on the game's monitor, so DPI is right
        window.Show();
        window.UpdateLayout();

        var scale = window.PixelScale;
        var width = (int)Math.Ceiling(window.ActualWidth * scale);
        var height = (int)Math.Ceiling(window.ActualHeight * scale);
        var position = BannerLayout.Position(bounds, width, height, current.BannerPlacement, scale);
        window.PlaceInPixels(new PixelRect(position.X, position.Y, width, height));
        _window = window;

        _timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromSeconds(current.BannerSeconds) };
        _timer.Tick += (_, _) => Dismiss();
        _timer.Start();
    }

    private void Dismiss()
    {
        _timer?.Stop();
        _timer = null;
        _window?.Close();
        _window = null;
    }

    /// <summary>The banner's look; public to the assembly so the settings preview and tests can reuse it.</summary>
    internal static UIElement BuildContent(string text)
    {
        var plate = new Border
        {
            Margin = new Thickness(12), // room for the shadow
            Padding = new Thickness(26, 12, 26, 12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(2),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xB8, 0x59)),
            Background = new LinearGradientBrush(Color.FromArgb(0xEE, 0x3A, 0x4A, 0x6B), Color.FromArgb(0xEE, 0x14, 0x1C, 0x30), 90),
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.6 },
            Child = new TextBlock
            {
                Text = text,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 640,
                TextAlignment = TextAlignment.Center,
            },
        };
        plate.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        return plate;
    }
}
