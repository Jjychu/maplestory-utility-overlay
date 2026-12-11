using System.Windows;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Tray;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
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
    private CalibrationWizardWindow? _calibrationWindow;
    private CalibrationProfileStore? _profiles;
    private RecalibrationPrompt? _recalibration;
    private IClock? _clock;

    /// <summary>The settings file (global sections for the App, one section per module).</summary>
    internal SettingsStore? Settings { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var clock = new SystemClock();
        _clock = clock;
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
        _tray = new TrayIcon(() => TrayMenu.Build(_overlay, ShowSettings, ShowCalibration, Shutdown), ShowSettings);
        StartRecalibrationPrompt(Settings, _gameWindow);
    }

    /// <summary>
    /// Asks the player to calibrate at startup and whenever the game's client size changes and has no usable
    /// profile. Deferred until the app is idle so the question doesn't block startup.
    /// </summary>
    private void StartRecalibrationPrompt(SettingsStore settings, IGameWindowTracker gameWindow)
    {
        _profiles = new CalibrationProfileStore(CalibrationProfileStore.DefaultRootDirectory);
        _recalibration = new RecalibrationPrompt(
            _profiles,
            settings.Global(CalibrationSettings.SectionKey),
            EnabledRequirements,
            question => MessageBox.Show(question, "MapleOverlay calibration", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes,
            ShowCalibration);

        void Check(GameWindowState state)
        {
            if (state.CanOverlay)
            {
                _recalibration.Check(new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height));
            }
        }

        gameWindow.Changed += (_, state) => Dispatcher.BeginInvoke(() => Check(state));
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => Check(gameWindow.State));
    }

    /// <summary>What the enabled modules need from calibration, merged.</summary>
    private CalibrationRequirements EnabledRequirements() =>
        CalibrationRequirementsCollector.Collect(
            (_modules?.Modules ?? []).Where(m => _overlay?.IsEnabled(m.Id) ?? true));

    /// <summary>Opens the calibration wizard, or brings it to the front if it is already open.</summary>
    internal void ShowCalibration()
    {
        if (_calibrationWindow is not null)
        {
            _calibrationWindow.Activate();
            return;
        }
        _calibrationWindow = new CalibrationWizardWindow(
            _profiles ??= new CalibrationProfileStore(CalibrationProfileStore.DefaultRootDirectory),
            Settings!.Global(CalibrationSettings.SectionKey),
            EnabledRequirements,
            new GameScreenshotSource(_clock ?? new SystemClock()));
        _calibrationWindow.Closed += (_, _) => _calibrationWindow = null;
        _calibrationWindow.Show();
        _calibrationWindow.Activate();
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
