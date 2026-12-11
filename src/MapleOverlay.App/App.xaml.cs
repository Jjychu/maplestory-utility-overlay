using System.Windows;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Tray;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;

namespace MapleOverlay.App;

public partial class App : Application
{
    private ModuleRegistry? _modules;
    private IGameWindowTracker? _gameWindow;
    private OverlayController? _overlay;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;

    /// <summary>The settings file (global sections for the App, one section per module).</summary>
    internal SettingsStore? Settings { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var clock = new SystemClock();
        Settings = new SettingsStore(SettingsStore.DefaultPath, clock);

        // Created on the UI thread, so the bus delivers events there.
        var bus = new EventBus(SynchronizationContextUiDispatcher.FromCurrent());

        _modules = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(_modules);
        Updates.UpdateCheck.Start(Settings.Global(Updates.UpdateCheck.SettingsKey));

        // Stub until T9 wires the capture service's tracker; covers the primary monitor.
        _gameWindow = StubGameWindowTracker.PrimaryMonitor();
        var alerts = AlertServices.Create(Settings.Global(AlertSettings.SectionKey), _gameWindow, AppSettingsPages.Shared);
        _overlay = StartOverlay(Settings, _gameWindow, module => new ModuleContext(bus, clock, Settings.Module(module.Id), alerts));
        _tray = new TrayIcon(() => TrayMenu.Build(_overlay, ShowSettings, Shutdown), ShowSettings);
    }

    private OverlayController StartOverlay(SettingsStore settings, IGameWindowTracker gameWindow, Func<IFeatureModule, IModuleContext> contextFor)
    {
        var window = new OverlayWindow();
        MainWindow = window;
        var overlay = new OverlayController(
            _modules!,
            contextFor,
            new ModuleEnablement(settings.Global(ModuleEnablement.SectionKey)),
            new WidgetLayout(settings.Global(WidgetLayout.SectionKey)),
            gameWindow,
            window);
        overlay.Start();
        return overlay;
    }

    /// <summary>Opens the settings window, or brings it to the front if it is already open.</summary>
    internal void ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(SettingsPage.FromModules(_modules?.Modules ?? []));
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _overlay?.Dispose(); // stops every module
        _gameWindow?.Dispose();
        base.OnExit(e);
    }
}
