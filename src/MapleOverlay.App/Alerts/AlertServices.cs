using System.Windows;
using System.Windows.Forms;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>The App's <see cref="IAlertServices"/>, shared by every module.</summary>
internal sealed class AlertServices(IBannerService banner, IFlashService flash, ISoundService sound) : IAlertServices
{
    public IBannerService Banner { get; } = banner ?? throw new ArgumentNullException(nameof(banner));

    public IFlashService Flash { get; } = flash ?? throw new ArgumentNullException(nameof(flash));

    public ISoundService Sound { get; } = sound ?? throw new ArgumentNullException(nameof(sound));

    /// <summary>
    /// Builds the real services and registers the "Alerts" settings page (with its test buttons). Call once on
    /// the UI thread. <paramref name="gameWindow"/> gives the area alerts cover; without a visible game window
    /// they use the primary monitor.
    /// </summary>
    public static AlertServices Create(ISettingsSection settings, IGameWindowTracker gameWindow, AppSettingsPages pages)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(gameWindow);
        ArgumentNullException.ThrowIfNull(pages);

        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        PixelRect Area() => gameWindow.State.CanOverlay ? gameWindow.State.ClientBounds : PrimaryMonitor();
        var services = new AlertServices(
            new BannerService(settings, Area, dispatcher),
            new FlashService(settings, Area, dispatcher),
            new SoundService(settings, new SystemSoundBackend()));
        pages.Register("Alerts", () => new AlertsSettingsView(settings, services, () => TestGlowTarget(Area())));
        return services;
    }

    /// <summary>Where the "Test glow" button glows: an icon-sized box (48 px) in the middle of the area, in client-area pixels.</summary>
    internal static ClientRect TestGlowTarget(PixelRect area)
    {
        const int size = 48;
        return new ClientRect(Math.Max(0, (area.Width - size) / 2), Math.Max(0, (area.Height - size) / 2), size, size);
    }

    private static PixelRect PrimaryMonitor()
    {
        var bounds = Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1280, 720);
        return new PixelRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }
}
