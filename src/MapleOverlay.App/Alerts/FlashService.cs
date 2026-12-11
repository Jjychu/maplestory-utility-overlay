using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>Where a glow window goes and how thick its ring is, in physical pixels.</summary>
/// <param name="Bounds">The glow window: the target box grown by <paramref name="Spread"/> on every side, on screen.</param>
/// <param name="Spread">How far the glow reaches outside the target box.</param>
/// <param name="Ring">Thickness of the solid coloured ring hugging the target box.</param>
internal readonly record struct GlowGeometry(PixelRect Bounds, int Spread, int Ring);

/// <summary>Works out the glow around a box (pure arithmetic, so it is testable without windows).</summary>
internal static class GlowLayout
{
    public const int MinSpread = 8;
    public const int MaxSpread = 64;
    public const int MinRing = 2;
    public const int MaxRing = 8;

    /// <summary>
    /// The glow for <paramref name="target"/> (client-area pixels) inside <paramref name="area"/> (the client area on
    /// screen). The glow reaches half the box's shorter side outside it (8-64 px); the ring is a tenth of it (2-8 px).
    /// Null for an empty box.
    /// </summary>
    public static GlowGeometry? For(PixelRect area, ClientRect target)
    {
        if (target.IsEmpty)
        {
            return null;
        }
        var side = Math.Min(target.Width, target.Height);
        var spread = Math.Clamp((int)Math.Round(side * 0.5), MinSpread, MaxSpread);
        var ring = Math.Clamp((int)Math.Round(side / 10.0), MinRing, MaxRing);
        var bounds = new PixelRect(
            area.X + target.X - spread, area.Y + target.Y - spread, target.Width + 2 * spread, target.Height + 2 * spread);
        return new GlowGeometry(bounds, spread, ring);
    }
}

/// <summary>
/// A coloured glow around a box of the game's client area (a watched skill's quickslot cell), like the Kanna skip
/// effect: a ring hugging the box with a soft halo, pulsing twice over the configured length at the configured
/// strength, then gone. Each glow is its own click-through, never-activated window; a new glow on the same box
/// restarts it, glows on other boxes stay. Calls from other threads are marshalled to the UI thread.
/// </summary>
internal sealed class FlashService(ISettingsSection settings, Func<PixelRect> area, Dispatcher dispatcher) : IFlashService
{
    private readonly Dictionary<ClientRect, AlertWindow> _windows = [];

    public void Flash(ClientRect target, AlertColor color)
    {
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                FlashCore(target, color);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Glow failed: {ex.Message}");
            }
        });
    }

    private void FlashCore(ClientRect target, AlertColor color)
    {
        if (_windows.Remove(target, out var previous))
        {
            previous.Close();
        }
        var bounds = area();
        if (bounds.IsEmpty || GlowLayout.For(bounds, target) is not { } glow)
        {
            return;
        }
        var current = settings.Get<AlertSettings>();

        var root = new Grid { Opacity = 0 };
        var window = new AlertWindow { Content = root };
        window.PlaceInPixels(glow.Bounds);
        window.Show();
        window.PlaceInPixels(glow.Bounds); // again after Show, in case the DPI change resized it
        _windows[target] = window;

        var scale = window.PixelScale is > 0 and var s && double.IsFinite(s) ? s : 1;
        root.Children.Add(BuildGlow(color, glow, scale));

        var intensity = current.FlashIntensity;
        var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(current.FlashMilliseconds) };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(intensity, KeyTime.FromPercent(0.1)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(intensity * 0.35, KeyTime.FromPercent(0.35)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(intensity, KeyTime.FromPercent(0.5)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        animation.Completed += (_, _) =>
        {
            window.Close();
            if (_windows.TryGetValue(target, out var shown) && ReferenceEquals(shown, window))
            {
                _windows.Remove(target);
            }
        };
        root.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    /// <summary>The ring and halo, sized in device-independent units for a window <paramref name="scale"/> pixels per unit.</summary>
    internal static UIElement BuildGlow(AlertColor color, GlowGeometry glow, double scale)
    {
        var wpfColor = Color.FromRgb(color.R, color.G, color.B);
        var ring = glow.Ring / scale;
        return new Border
        {
            Margin = new Thickness((glow.Spread - glow.Ring) / scale),
            BorderThickness = new Thickness(ring),
            CornerRadius = new CornerRadius(ring * 1.5),
            BorderBrush = new SolidColorBrush(wpfColor),
            Effect = new DropShadowEffect
            {
                Color = wpfColor,
                ShadowDepth = 0,
                BlurRadius = Math.Max(4, glow.Spread / scale),
                Opacity = 1,
            },
        };
    }
}
