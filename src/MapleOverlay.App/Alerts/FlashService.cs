using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// A brief white flash over the whole game area: quick rise to the configured intensity, then a fade out.
/// The window is click-through and never activated. A new flash restarts the effect.
/// </summary>
internal sealed class FlashService(ISettingsSection settings, Func<PixelRect> area, Dispatcher dispatcher) : IFlashService
{
    private AlertWindow? _window;

    public void Flash()
    {
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                FlashCore();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Flash failed: {ex.Message}");
            }
        });
    }

    private void FlashCore()
    {
        _window?.Close();
        var current = settings.Get<AlertSettings>();
        var bounds = area();
        if (bounds.IsEmpty)
        {
            return;
        }

        var fill = new Border { Background = Brushes.White, Opacity = 0 };
        var window = new AlertWindow { Content = fill };
        window.PlaceInPixels(bounds);
        window.Show();
        window.PlaceInPixels(bounds); // again after Show, in case the DPI change resized it
        _window = window;

        var total = TimeSpan.FromMilliseconds(current.FlashMilliseconds);
        var animation = new DoubleAnimationUsingKeyFrames();
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(current.FlashIntensity, KeyTime.FromPercent(0.15)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        animation.Duration = total;
        animation.Completed += (_, _) =>
        {
            window.Close();
            if (ReferenceEquals(_window, window))
            {
                _window = null;
            }
        };
        fill.BeginAnimation(UIElement.OpacityProperty, animation);
    }
}
