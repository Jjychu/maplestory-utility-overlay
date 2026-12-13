using System.Windows;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Debug;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Quickslots;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Tray;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.SkillNotifier;

namespace MapleOverlay.App;

public partial class App : Application
{
    private ModuleRegistry? _modules;
    private IGameWindowTracker? _gameWindow;
    private FocusGatedGameWindowTracker? _overlayGate;
    private OverlayController? _overlay;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private CalibrationWizardWindow? _calibrationWindow;
    private CalibrationProfileStore? _profiles;
    private RecalibrationPrompt? _recalibration;
    private IClock? _clock;
    private LivePipeline? _pipeline;
    private ProfileTemplateImages? _templateImages;
    private DebugWindow? _debugWindow;
    private QuickslotService? _quickslots;
    private CharacterStore? _characters;
    private QuickslotSetupWindow? _quickslotWindow;
    private QuickMenuHotkey? _hotkey;
    private QuickMenuWindow? _quickMenu;

    /// <summary>The settings file (global sections for the App, one section per module).</summary>
    internal SettingsStore? Settings { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var clock = new SystemClock();
        _clock = clock;
        Settings = new SettingsStore(SettingsStore.DefaultPath, clock);

        // Before anything starts, so the copy that is about to quit never captures or takes the hotkey.
        var elevation = new Win32Elevation();
        var elevationAtStart = Elevation.AtStart(
            Settings.Global(QuickMenuSettings.SectionKey).Get<QuickMenuSettings>(), elevation,
            () => TopmostMessageBox.Show(
                "Start MapleOverlay as administrator?\n\nMapleStory blocks most keys from apps without administrator "
                + "rights, so your quick menu hotkey may not work in game without it. Ctrl + / and everything else "
                + "work either way.\n\nYou can turn this question off under Settings > General > Quick menu.",
                "MapleOverlay", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        if (elevationAtStart == ElevationAtStart.Restarted)
        {
            Shutdown();
            return;
        }

        // Created on the UI thread, so the bus delivers events there.
        var ui = SynchronizationContextUiDispatcher.FromCurrent();
        var bus = new EventBus(ui);

        _modules = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(_modules);
        var watchers = _modules.Modules.OfType<IQuickslotWatcher>().ToArray();
        IReadOnlyList<QuickslotWatch> Watches() => watchers.SelectMany(w => w.QuickslotWatches).ToList();
        var barSettings = Settings.Global(QuickslotBarSettings.SectionKey);
        Updates.UpdateCheck.Start(Settings.Global(Updates.UpdateCheck.SettingsKey));

        // Capture -> detectors -> event bus -> modules. The pipeline's tracker follows the real game window
        // (polled every 250 ms) and reports on the UI thread; capture starts once the game is visible and calibrated.
        _profiles = new CalibrationProfileStore(CalibrationProfileStore.DefaultRootDirectory);
        _pipeline = LivePipeline.Create(
            clock, bus, ui, _profiles, Settings.Global(CalibrationSettings.SectionKey),
            () => barSettings.Get<QuickslotBarSettings>().Setup(), Watches);
        _gameWindow = _pipeline.GameWindow;
        var screenshots = new GameScreenshotSource(clock);
        _quickslots = new QuickslotService(
            barSettings, Settings.Global(CalibrationSettings.SectionKey), _profiles, _gameWindow, screenshots);
        _quickslots.SetupRequested = () => ShowQuickslotSetup(screenshots);
        var layout = new WidgetLayout(Settings.Global(WidgetLayout.SectionKey));
        var overlaySettings = Settings.Global(OverlaySettings.SectionKey);
        // Widgets and the debug view follow focus; alerts, calibration and capture keep the plain tracker. The gate
        // also reports the game's focus (ignoring the hide setting), which glows use to stop when it is lost.
        _overlayGate = new FocusGatedGameWindowTracker(
            _gameWindow,
            new Win32ForegroundWindowReader(),
            Environment.ProcessId,
            () => overlaySettings.Get<OverlaySettings>().HideWhenGameNotFocused,
            () => _overlay?.IsEditingLayout ?? false);
        var alerts = AlertServices.Create(Settings.Global(AlertSettings.SectionKey), _gameWindow, AppSettingsPages.Shared, layout, _overlayGate);
        var calibrationSettings = Settings.Global(CalibrationSettings.SectionKey);
        _templateImages = new ProfileTemplateImages(_profiles, () => calibrationSettings.Get<CalibrationSettings>().ValidUiScale, _gameWindow);
        var quickMenuSettings = Settings.Global(QuickMenuSettings.SectionKey);
        var updateSettings = Settings.Global(Updates.UpdateCheck.SettingsKey);
        var promptSettings = Settings.Global(RecalibrationPromptSettings.SectionKey);
        AppSettingsPages.Shared.Register(GeneralSettingsView.Title, () => new GeneralSettingsView(
            new OverlaySettingsView(overlaySettings),
            new CalibrationPromptSettingsView(promptSettings),
            new Updates.UpdatesSettingsView(updateSettings, Updates.UpdateCheck.CurrentVersion),
            new QuickMenuSettingsView(quickMenuSettings, elevation, Shutdown)));
        // Before the modules start: skills saved before characters existed become the first character's.
        _characters = new CharacterStore(Settings, [SkillNotifierModule.ModuleId]);
        _overlay = StartOverlay(Settings, layout, alerts.BannerEditItem, _overlayGate, module => new ModuleContext(
            bus, clock, Settings.Module(module.Id), alerts, _templateImages, _quickslots, _characters.DataFor(module.Id)));
        ReloadWhenCellsChange(watchers, Watches, barSettings);
        _overlay.EditLayoutChanged += (_, _) => _overlayGate.Reevaluate();
        _tray = new TrayIcon(
            () => TrayMenu.Build(_overlay, ShowSettings, ShowCalibration, Shutdown, PipelineMenu(), CharacterMenu()), ShowSettings);
        _hotkey = new QuickMenuHotkey(
            new Win32HotkeyApi(), new Win32ForegroundWindowReader(), _gameWindow,
            () => quickMenuSettings.Get<QuickMenuSettings>());
        _hotkey.Pressed += (_, _) => ShowQuickMenu(quickMenuSettings.Get<QuickMenuSettings>(), screenshots);
        StartRecalibrationPrompt(Settings, _gameWindow);
        _pipeline.Start();
        if (elevationAtStart == ElevationAtStart.Declined)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => TopmostMessageBox.Show(
                "MapleOverlay is running without administrator rights. MapleStory blocks most keys from it, so your quick "
                + "menu hotkey may not work in game this time. Ctrl + / still does, and so does everything else in the app.",
                "MapleOverlay", MessageBoxButton.OK, MessageBoxImage.Information));
        }
    }

    /// <summary>
    /// Rebuilds the detectors when the watched cells or the bar change. A rename or another colour changes neither,
    /// and must not rebuild: that would stop running glows.
    /// </summary>
    private void ReloadWhenCellsChange(
        IReadOnlyList<IQuickslotWatcher> watchers, Func<IReadOnlyList<QuickslotWatch>> watches, ISettingsSection barSettings)
    {
        string Signature() =>
            $"{barSettings.Get<QuickslotBarSettings>().Setup()}|"
            + string.Join(";", watches().Select(w => $"{w.SkillId}:{w.Slot}:{w.Icon?.Width}"));
        var last = Signature();
        void Check()
        {
            var next = Signature();
            if (next != last)
            {
                last = next;
                _pipeline?.Controller.Reload();
            }
        }
        foreach (var watcher in watchers)
        {
            watcher.QuickslotWatchesChanged += (_, _) => Check();
        }
        _quickslots!.Changed += (_, _) => Check();
    }

    private void ShowQuickslotSetup(IScreenshotSource screenshots)
    {
        if (_quickslotWindow is not null)
        {
            WindowOrder.BringToFront(_quickslotWindow);
            return;
        }
        var uiScale = Settings!.Global(CalibrationSettings.SectionKey).Get<CalibrationSettings>().ValidUiScale;
        var current = Settings.Global(QuickslotBarSettings.SectionKey).Get<QuickslotBarSettings>().Setup();
        _quickslotWindow = new QuickslotSetupWindow(_quickslots!, _gameWindow!, screenshots, uiScale, current);
        WindowOrder.Track(_quickslotWindow);
        _quickslotWindow.Closed += (_, _) => _quickslotWindow = null;
        _quickslotWindow.Show();
        WindowOrder.BringToFront(_quickslotWindow);
    }

    private void ShowQuickMenu(QuickMenuSettings hotkey, IScreenshotSource screenshots)
    {
        if (_quickMenu is not null)
        {
            // Only reachable if the menu couldn't take focus (the hotkey is released once it does).
            _quickMenu.CloseOnce();
            return;
        }
        if (!_gameWindow!.State.CanOverlay)
        {
            return;
        }
        var skillsPage = _modules!.Modules.First(m => m.Id == SkillNotifierModule.ModuleId).DisplayName;
        var entries = QuickMenuContents.Build(
            CharacterMenu(), _overlay!, PipelineMenu(),
            characterSkills: () => ShowSettings(skillsPage),
            settings: () => ShowSettings(),
            barSetup: () => ShowQuickslotSetup(screenshots),
            calibrate: ShowCalibration);
        _quickMenu = new QuickMenuWindow(entries, hotkey, _gameWindow.State.ClientBounds);
        _quickMenu.Closed += (_, _) => _quickMenu = null;
        _quickMenu.Open();
    }

    private CharacterMenu CharacterMenu()
    {
        var characters = _characters!;
        void New(bool copy)
        {
            if (NameDialog.Ask(copy ? "New character (copy)" : "New character", "") is { } name)
            {
                characters.Create(name, copy);
            }
        }

        return new CharacterMenu(
            characters.Characters.Select(c => (c.Id, c.Name)).ToList(),
            characters.Active.Id,
            characters.Select,
            () => New(copy: false),
            () => New(copy: true),
            () =>
            {
                var active = characters.Active;
                if (NameDialog.Ask("Rename character", active.Name) is { } name)
                {
                    characters.Rename(active.Id, name);
                }
            },
            () =>
            {
                var active = characters.Active;
                if (TopmostMessageBox.Show(
                        $"Delete \"{active.Name}\" and its watched skills? This can't be undone.", "MapleOverlay",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    characters.Delete(active.Id);
                }
            });
    }

    private PipelineMenu PipelineMenu()
    {
        var controller = _pipeline!.Controller;
        return new PipelineMenu(
            controller.StatusText,
            controller.IsEnabled,
            () => controller.SetEnabled(!controller.IsEnabled),
            _debugWindow?.IsShown ?? false,
            ToggleDebugView);
    }

    /// <summary>Shows or hides the debug view (region boxes and detector hits over the game).</summary>
    private void ToggleDebugView()
    {
        _debugWindow ??= new DebugWindow(_overlayGate!, () => DebugSnapshot.Create(_pipeline!.Controller));
        _debugWindow.SetActive(!_debugWindow.IsShown);
    }

    /// <summary>
    /// Asks the player to calibrate at startup and whenever the game's client size changes and has no usable
    /// profile. Deferred until the app is idle so the question doesn't block startup.
    /// </summary>
    private void StartRecalibrationPrompt(SettingsStore settings, IGameWindowTracker gameWindow)
    {
        _recalibration = new RecalibrationPrompt(
            _profiles!,
            settings.Global(CalibrationSettings.SectionKey),
            settings.Global(RecalibrationPromptSettings.SectionKey),
            EnabledRequirements,
            CalibrationPromptDialog.Ask,
            ShowCalibration);

        // Only when the client size changes (or the game comes back): the check reads the profile from disk, and
        // the tracker also reports every move of the game window.
        PixelSize? lastSize = null;
        void Check(GameWindowState state)
        {
            if (state.Status == GameWindowStatus.NotFound)
            {
                lastSize = null;
            }
            if (!state.CanOverlay)
            {
                return;
            }
            var size = new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height);
            if (size != lastSize)
            {
                lastSize = size;
                _recalibration.Check(size);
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
            WindowOrder.BringToFront(_calibrationWindow);
            return;
        }
        _calibrationWindow = new CalibrationWizardWindow(
            _profiles ??= new CalibrationProfileStore(CalibrationProfileStore.DefaultRootDirectory),
            Settings!.Global(CalibrationSettings.SectionKey),
            EnabledRequirements,
            new GameScreenshotSource(_clock ?? new SystemClock()));
        WindowOrder.Track(_calibrationWindow);
        _calibrationWindow.Closed += (_, _) => _calibrationWindow = null;
        _calibrationWindow.Saved += (_, _) =>
        {
            _pipeline?.Controller.Reload(); // use the new calibration right away
            _templateImages?.NotifyProfileChanged();
            _quickslots?.NotifyChanged();
        };
        _calibrationWindow.Show();
        WindowOrder.BringToFront(_calibrationWindow);
    }

    private OverlayController StartOverlay(
        SettingsStore settings, WidgetLayout layout, IEditLayoutItem? bannerItem, IGameWindowTracker gameWindow,
        Func<IFeatureModule, IModuleContext> contextFor)
    {
        var window = new OverlayWindow();
        MainWindow = window;
        var enablement = new ModuleEnablement(settings.Global(ModuleEnablement.SectionKey));
        // Before the modules start: an old "Show the Fatal tracker" off becomes the tray's module toggle.
        FatalOffSwitchMigration.Run(settings.Module(FatalOffSwitchMigration.ModuleId), enablement);
        var overlay = new OverlayController(
            _modules!,
            contextFor,
            enablement,
            layout,
            gameWindow,
            window,
            bannerItem is null ? [] : [bannerItem]);
        overlay.Start();
        return overlay;
    }

    /// <summary>Opens the settings window, or brings it to the front if it is already open.</summary>
    internal void ShowSettings() => ShowSettings(null);

    /// <summary>As <see cref="ShowSettings()"/>, opened on the page with this title.</summary>
    private void ShowSettings(string? page)
    {
        if (_settingsWindow is not null)
        {
            if (page is not null)
            {
                _settingsWindow.SelectPage(page);
            }
            WindowOrder.BringToFront(_settingsWindow);
            return;
        }
        _settingsWindow = new SettingsWindow(SettingsPage.FromModules(_modules?.Modules ?? []));
        WindowOrder.Track(_settingsWindow);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        if (page is not null)
        {
            _settingsWindow.SelectPage(page);
        }
        _settingsWindow.Show();
        WindowOrder.BringToFront(_settingsWindow);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _hotkey?.Dispose();
        _quickMenu?.CloseOnce();
        _debugWindow?.Close();
        _quickslotWindow?.Close();
        _quickslots?.Dispose();
        _overlayGate?.Dispose();
        _pipeline?.Dispose(); // stops capture and the game window tracker
        _overlay?.Dispose(); // stops every module
        base.OnExit(e);
    }
}
