using System.Diagnostics;
using System.IO;
using System.Windows;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Debug;
using MapleOverlay.App.Diagnostics;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Quickslots;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Theme;
using MapleOverlay.App.Tray;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using System.Globalization;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;
using MapleOverlay.Vision.CharacterName;

namespace MapleOverlay.App;

public partial class App : Application
{
    private ModuleRegistry? _modules;
    private IGameWindowTracker? _gameWindow;
    private GameAreaStore? _gameArea;
    private FocusGatedGameWindowTracker? _overlayGate;
    private OverlayController? _overlay;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private CalibrationWizardWindow? _calibrationWindow;
    // The settings page a picture was changed from: it opens again when the wizard closes.
    private string? _returnAfterCalibration;
    private CalibrationProfileStore? _profiles;
    private RecalibrationPrompt? _recalibration;
    private IClock? _clock;
    private LivePipeline? _pipeline;
    private LastGameSize? _lastGameSize;
    private ProfileTemplateImages? _templateImages;
    private DebugWindow? _debugWindow;
    private QuickslotService? _quickslots;
    private CharacterBarSection? _barSettings;
    private CharacterStore? _characters;
    private QuickMenuHotkey? _hotkey;
    private QuickMenuHotkey? _detectHotkey;
    private QuickMenuHotkey? _recordHotkey;
    private CharacterDetection? _detection;
    private readonly CharacterNameWatcher _nameWatcher = new();
    private bool _detectAutomatically; // also read on the capture thread
    private QuickMenuWindow? _quickMenu;
    private FightVideos.ReadVideoWindow? _readVideo;
    private IScreenshotSource? _screenshots;
    private IElevation? _elevation;
    private SingleInstance? _instance;

    /// <summary>The window to bring back once edit layout ends, if editing was started from it.</summary>
    private bool _restoreWindow;
    private Diagnostics.PerfReporter? _profile;

    /// <summary>The settings file (global sections for the App, one section per module).</summary>
    internal SettingsStore? Settings { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // First, so a failure anywhere below is in the log.
        Trace.Listeners.Add(new AppLog(Path.GetDirectoryName(SettingsStore.DefaultPath)!));
        var crashes = CrashReporter.ForApp(this);
        crashes.Install(this);
        DarkTheme.Register();
        TrimmedText.Register();
        WindowDrawing.Register(this);
        Trace.TraceInformation(
            $"MapleOverlay {Updates.UpdateCheck.CurrentVersion} starting on {Environment.OSVersion.VersionString}");

        // Before the settings are read or anything is asked: a second copy only says so and quits.
        _instance = SingleInstance.TryAcquire(
            e.Args.Contains(SingleInstance.WaitArgument) ? TimeSpan.FromSeconds(10) : TimeSpan.Zero);
        if (_instance is null)
        {
            AppDialog.Tell("MapleOverlay", "MapleOverlay is already running. Its icon is in the system tray.");
            Shutdown();
            return;
        }

        var clock = new SystemClock();
        _clock = clock;
        Settings = new SettingsStore(SettingsStore.DefaultPath, clock);
        // Before any window is made.
        var appearance = Settings.Global(AppearanceSettings.SectionKey).Get<AppearanceSettings>();
        AppTheme.Apply(
            AppTheme.Parse(appearance.Theme), appearance.AccentColor, appearance.BorderlessPages);

        // Before anything starts, so the copy that is about to quit never captures or takes the hotkey.
        _elevation = new Win32Elevation();
        var elevationAtStart = Elevation.AtStart(
            Settings.Global(QuickMenuSettings.SectionKey).Get<QuickMenuSettings>(), _elevation,
            () => AppDialog.Ask(
                "MapleOverlay",
                "Start MapleOverlay as administrator?\n\nMapleStory blocks most keys from apps without administrator "
                + "rights, so your quick menu hotkey may not work in game without it. Ctrl + / and everything else "
                + "work either way.\n\nYou can turn this question off under General > Quick Menu.",
                "As Administrator", "Start Normally"));
        if (elevationAtStart == ElevationAtStart.Restarted)
        {
            Shutdown();
            return;
        }

        // Opt-in timing (MAPLEOVERLAY_PROFILE=1 or a profile.on file in the settings folder), before anything runs.
        _profile = Diagnostics.PerfReporter.StartIfRequested(Path.GetDirectoryName(SettingsStore.DefaultPath)!, Dispatcher);

        // Created on the UI thread, so the bus delivers events there.
        var ui = SynchronizationContextUiDispatcher.FromCurrent();
        var bus = new EventBus(ui);
        bus.Subscribe<BuffIconPictured>(SaveBurstIconPicture);

        _modules = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(_modules);
        // A feature that is off isn't watched for.
        var watchers = _modules.Modules.OfType<IQuickslotWatcher>().ToArray();
        var watches = new ModuleWatches(_modules.Modules, id => _overlay?.IsEnabled(id) ?? true);
        var countdownWatchers = _modules.Modules.OfType<IBuffCountdownWatcher>().ToArray();
        var chargeWatchers = _modules.Modules.OfType<IChargeWatcher>().ToArray();
        var fightWatchers = _modules.Modules.OfType<IFightReadingsWatcher>().ToArray();
        bool FightReadings() => fightWatchers.Any(w => w is not IFeatureModule module || (_overlay?.IsEnabled(module.Id) ?? false));
        var barSettings = _barSettings = new CharacterBarSection(
            Settings.Global(QuickslotBarSettings.SectionKey), () => _characters?.DataFor(QuickslotBarSettings.SectionKey).Settings);
        Updates.UpdateCheck.Start(Settings.Global(Updates.UpdateCheck.SettingsKey));

        // Capture -> detectors -> event bus -> modules. The pipeline's tracker follows the real game window
        // (polled every 250 ms) and reports on the UI thread; capture starts once the game is visible and calibrated.
        _profiles = new CalibrationProfileStore(CalibrationProfileStore.DefaultRootDirectory);
        _gameArea = new GameAreaStore(Settings.Global(GameAreaSettings.SectionKey));
        _pipeline = LivePipeline.Create(
            clock, bus, ui, _profiles, Settings.Global(CalibrationSettings.SectionKey),
            () => barSettings.Get<QuickslotBarSettings>().Setup(), watches.Quickslots, watches.Countdowns, () => _gameArea!.Current,
            weakMatch: OnScaledIconWeak,
            rates: new DetectionRates(Settings.Global(ReadRateSettings.SectionKey).Get<ReadRateSettings>()),
            charges: watches.Charges, ownsChargeIcon: watches.OwnsCharge,
            fightReadings: FightReadings, character: () => _characters?.Active.Id);
        _gameWindow = _pipeline.GameWindow;
        _pipeline.BossFight.EndAfter = Settings.Global(BossFightSettings.SectionKey).Get<BossFightSettings>().EndAfter;
        _screenshots = new GameScreenshotSource(clock, () => _gameArea!.Current);
        var calibrationSettings = Settings.Global(CalibrationSettings.SectionKey);
        _lastGameSize = new LastGameSize(Settings.Global(LastGameSizeSettings.SectionKey), _gameWindow);
        _quickslots = new QuickslotService(
            barSettings, calibrationSettings, _profiles, _gameWindow, _screenshots, _lastGameSize.AtStart);
        _quickslots.SetupRequested = ShowBarSetup;
        _quickslots.SetupViewFactory = () => new QuickslotSetupPanel(
            _quickslots, _gameWindow, _screenshots,
            () => (
                GameSize() is { } size
                    ? calibrationSettings.Get<CalibrationSettings>().KnownUiScaleFor(size, _profiles)
                    : calibrationSettings.Get<CalibrationSettings>().ValidUiScale,
                barSettings.Get<QuickslotBarSettings>().Setup()));
        var layout = new WidgetLayout(Settings.Global(WidgetLayout.SectionKey));
        var overlaySettings = Settings.Global(OverlaySettings.SectionKey);
        // Widgets and the debug view follow focus; alerts, calibration and capture keep the plain tracker. The gate
        // also reports the game's focus (ignoring the hide setting), which glows use to stop when it is lost.
        _overlayGate = new FocusGatedGameWindowTracker(
            _gameWindow,
            new Win32ForegroundWindowReader(),
            Environment.ProcessId,
            () => overlaySettings.Get<OverlaySettings>().HideWhenGameNotFocused,
            () => _overlay?.IsEditingLayout ?? false,
            () => _settingsWindow?.IsActive == true);
        HiddenEffects.Use(Settings.Global(HiddenEffects.SectionKey));
        var alerts = AlertServices.Create(Settings.Global(AlertSettings.SectionKey), _gameWindow, layout, _overlayGate,
            Settings.Global(ScreenEffectPresets.SectionKey));
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, FlashService.WarmUp);
        alerts.EditLayoutRequested = StartEditLayout;
        _alerts = alerts;
        _templateImages = new ProfileTemplateImages(_profiles, _quickslots.CurrentUiScale, _gameWindow, _lastGameSize.AtStart);
        var quickMenuSettings = Settings.Global(QuickMenuSettings.SectionKey);
        // Before the modules start: skills saved before characters existed become the first character's, and
        // everyone gets the sound that used to be shared.
        _characters = new CharacterStore(Settings, [SkillNotifierModule.ModuleId, SummonTimersModule.ModuleId, Features.Charges.ChargeTrackerModule.ModuleId,
            Features.DamageGraph.DamageGraphModule.ModuleId, QuickslotBarSettings.SectionKey]);
        _characters.Changed += (_, _) => _quickslots!.NotifyChanged(); // each has its own quickslot bar
        _detection = new CharacterDetection(
            _characters, Settings.Global(CharacterDetectSettings.SectionKey), GrabForDetection,
            new CharacterNameReader(new WindowsTextRecognizer()),
            name => NameChoiceDialog.Ask(name, _characters.Characters.Select(c => (c.Id, c.Name)).ToList(), _characters.Active.Id),
            SaveUnreadableName);
        SoundMigration.Run(Settings, _characters.SectionsFor(SkillNotifierModule.ModuleId), Settings.Module(FatalOffSwitchMigration.ModuleId));
        VolumeCurveMigration.Run(
            Settings,
            [
                .. _characters.SectionsFor(SkillNotifierModule.ModuleId),
                .. _characters.SectionsFor(SummonTimersModule.ModuleId),
                Settings.Module(FatalOffSwitchMigration.ModuleId),
            ]);
        var actions = new AppActions(StartEditLayout, ShowCalibration, (stepId, redraw) =>
        {
            OpenAtStep();

            // The game-area step may come first, so the wizard only exists once that is done.
            async void OpenAtStep()
            {
                await ShowCalibrationAsync();
                if (_calibrationWindow is not null)
                {
                    _returnAfterCalibration = _settingsWindow?.SelectedPageTitle ?? SkillsTitle; // back to the page it was started from
                    _requestedStep = stepId; // before StartAt, which may read the requirements again
                    _calibrationWindow.StartAt(stepId, redraw);
                }
            }
        }, title => ShowSettings(title), _overlayGate.KeepShown, PictureOfGame, ShowReadVideo);
        IEditLayoutItem[] bannerItems =
            [.. new[] { alerts.BannerEditItem, alerts.SummonBannerEditItem, alerts.BurstBannerEditItem, alerts.CharacterBannerEditItem, alerts.BossBindBannerEditItem, alerts.FightBannerEditItem }.OfType<IEditLayoutItem>()];
        _overlay = StartOverlay(Settings, layout, bannerItems, _overlayGate, module => new ModuleContext(
            bus, clock, Settings.Module(module.Id), alerts, _templateImages, _quickslots, _characters.DataFor(module.Id), actions,
            () => watches.Features(module.Id)));
        watches.ShareIcons();
        var reloadCells = ReloadWhenCellsChange(watchers, watches.Quickslots, countdownWatchers, watches.Countdowns, barSettings, chargeWatchers, watches.Charges, FightReadings);
        foreach (var recorder in _modules.Modules.OfType<IBuffRecorder>())
        {
            recorder.RecordedBuffsChanged += (_, _) => reloadCells();
        }
        _overlay.EditLayoutChanged += (_, _) => OnEditLayoutChanged();
        _overlay.CombinedChanged += (_, _) => alerts.RefreshCombined();
        alerts.SeparateRequested = _overlay.Separate;
        _overlay.ItemSettingsRequested += (_, id) =>
        {
            var (page, section) = PageOf(id, _modules.Modules);
            ShowSettings(page, section);
        };
        _overlay.ModuleEnabledChanged += (_, _) =>
        {
            reloadCells();
            _settingsWindow?.RefreshSwitches();
        };
        _characters.Changed += (_, _) => _settingsWindow?.RefreshCharacters();
        _pipeline.Controller.EnabledChanged += (_, _) =>
        {
            _settingsWindow?.RefreshSwitches();
            _settingsWindow?.RefreshDetection();
        };
        _tray = new TrayIcon(
            () => TrayMenu.Build(
                () => ShowSettings(HomeTitle), TrayStatus(), CharacterMenu(), PipelineMenu(), StartEditLayout, Shutdown),
            () => ShowSettings());
        _hotkey = new QuickMenuHotkey(
            new Win32HotkeyApi(), new Win32ForegroundWindowReader(), _gameWindow,
            () => quickMenuSettings.Get<QuickMenuSettings>());
        _hotkey.Pressed += (_, _) => ShowQuickMenu(quickMenuSettings.Get<QuickMenuSettings>());
        var detectSettings = Settings.Global(CharacterDetectSettings.SectionKey);
        _detectHotkey = new QuickMenuHotkey(
            new Win32HotkeyApi(), new Win32ForegroundWindowReader(), _gameWindow,
            () => detectSettings.Get<CharacterDetectSettings>().ToKeys());
        _detectHotkey.Pressed += (_, _) => DetectCharacter();
        var graph = _modules.Modules.OfType<Features.DamageGraph.DamageGraphModule>().Single();
        _recordHotkey = new QuickMenuHotkey(
            new Win32HotkeyApi(), new Win32ForegroundWindowReader(), _gameWindow,
            () => new QuickMenuSettings { VirtualKey = graph.RecordKey.VirtualKey, Modifiers = graph.RecordKey.Modifiers });
        _recordHotkey.Pressed += (_, _) => graph.ToggleRecording();
        StartRecalibrationPrompt(Settings, _gameWindow);
        WatchUiScale(Settings);
        WatchCharacterName();
        _pipeline.Start();
        crashes.Started = true;
        if (overlaySettings.Get<OverlaySettings>().OpenSettingsAtLaunch)
        {
            ShowSettings(HomeTitle); // so it is plain that the app started
        }
    }

    private const string HomeTitle = "Home";

    private AlertServices? _alerts;

    private sealed class AppActions(
        Action editLayout, Action calibrate, Action<string, bool> calibrateAt, Action<string> openPage,
        Func<IDisposable> keepWidgetsShown, Func<Task<TemplateImageData?>> pictureOfGame, Action readFightVideo) : IAppActions
    {
        public void ReadFightVideo() => readFightVideo();

        public Task<TemplateImageData?> PictureOfGameAsync() => pictureOfGame();

        public IDisposable KeepWidgetsShown() => keepWidgetsShown();

        public void OpenSettingsPage(string title) => openPage(title);

        public void Calibrate(string stepId, bool redraw) => calibrateAt(stepId, redraw);

        public bool Confirm(string title, string question, string action) =>
            Theme.AppDialog.Ask(title, question, action, "Cancel", danger: true);

        public void EditLayout() => editLayout();

        public void Calibrate() => calibrate();

        public ClientRect? BoundsOf(object view)
        {
            (view as FrameworkElement)?.UpdateLayout(); // a widget only just shown has no size yet
            if (view is not FrameworkElement { IsVisible: true, ActualWidth: > 0 } element
                || Window.GetWindow(element) is not { } window || PresentationSource.FromVisual(window) is null)
            {
                return null;
            }
            var origin = window.PointToScreen(new System.Windows.Point());
            var from = element.PointToScreen(new System.Windows.Point());
            var to = element.PointToScreen(new System.Windows.Point(element.ActualWidth, element.ActualHeight));
            return new ClientRect(
                (int)Math.Round(from.X - origin.X), (int)Math.Round(from.Y - origin.Y),
                (int)Math.Round(to.X - from.X), (int)Math.Round(to.Y - from.Y));
        }
    }

    /// <summary>
    /// Rebuilds the detectors when the watched cells, the countdown icons or the bar change (<see cref="DetectorInputs"/>).
    /// A rename or another colour changes neither, and must not rebuild: that would stop running glows. Returns the
    /// check, for changes made elsewhere.
    /// </summary>
    private Action ReloadWhenCellsChange(
        IReadOnlyList<IQuickslotWatcher> watchers, Func<IReadOnlyList<QuickslotWatch>> watches,
        IReadOnlyList<IBuffCountdownWatcher> countdownWatchers, Func<CountdownIcons> countdowns, ISettingsSection barSettings,
        IReadOnlyList<IChargeWatcher> chargeWatchers, Func<IReadOnlyList<ChargeWatch>> charges, Func<bool> fightReadings)
    {
        var inputs = new DetectorInputs(
            () => $"{barSettings.Get<QuickslotBarSettings>().Setup()}|"
                + $"{_quickslots!.CurrentUiScale()}|{_quickslots.Cell(new QuickslotSlot(0, 0))}",
            watches,
            () => countdowns().Watched,
            charges,
            fightReadings,
            () => _characters?.Active.Id);
        // Rebuilding the detectors reads the calibration from disk, so a run of quick changes (clicking through the
        // quickslots) must cost one rebuild shortly after the last of them, not one for each.
        var settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            _pipeline?.Controller.Reload();
        };
        void Check()
        {
            if (inputs.Changed())
            {
                settle.Stop();
                settle.Start();
            }
        }
        foreach (var watcher in watchers)
        {
            watcher.QuickslotWatchesChanged += (_, _) => Check();
        }
        foreach (var watcher in countdownWatchers)
        {
            watcher.CountdownIconsChanged += (_, _) => Check();
        }
        foreach (var watcher in chargeWatchers)
        {
            watcher.ChargeWatchesChanged += (_, _) => Check();
        }
        _quickslots!.Changed += (_, _) => Check();
        return Check;
    }

    // How the player ordered the features, for the window's sidebar and the quick menu.
    private ModuleOrder FeatureOrder() => new(Settings!.Global(ModuleOrder.SectionKey));

    private string SkillsTitle => _modules!.Modules.First(m => m.Id == SkillNotifierModule.ModuleId).DisplayName;

    private void ShowBarSetup() => ShowSettings(SkillsTitle, ISectionedSettingsView.QuickslotBarSection);

    /// <summary>The settings page of an item on the overlay, and the part of it that is the item's.</summary>
    internal static (string? Page, string? Section) PageOf(string itemId, IEnumerable<IFeatureModule> modules)
    {
        if (itemId == BannerPosition.CharacterLayoutKey)
        {
            return (GeneralSettingsView.Title, null); // it has no banner card: character detection is set there
        }
        if (itemId == OverlayController.CombinedId || BannerPosition.KindOf(itemId) is not null)
        {
            return (AppPages.Banners, itemId);
        }
        // A module's only widget has the module's id; one of several has its own after it.
        var module = modules.FirstOrDefault(m => itemId == m.Id || itemId.StartsWith(m.Id + ".", StringComparison.Ordinal));
        return (module?.DisplayName, module is not null && itemId.Length > module.Id.Length ? itemId[(module.Id.Length + 1)..] : null);
    }

    /// <summary>Starts edit layout, getting the window out of the way until it is done.</summary>
    private void StartEditLayout()
    {
        if (!_gameWindow!.State.CanOverlay)
        {
            Theme.AppDialog.Tell("MapleOverlay", "Start the game first: the layout is edited on top of it.");
            return;
        }
        if (_settingsWindow is { IsVisible: true, WindowState: not WindowState.Minimized } window)
        {
            _restoreWindow = true;
            window.WindowState = WindowState.Minimized;
        }
        _overlay!.SetEditLayout(true);
    }

    private void OnEditLayoutChanged()
    {
        _overlayGate!.Reevaluate();
        if (!_overlay!.IsEditingLayout && _restoreWindow)
        {
            _restoreWindow = false;
            if (_settingsWindow is { } window)
            {
                window.WindowState = WindowState.Normal;
                WindowOrder.BringToFront(window);
            }
        }
    }

    private PixelSize? GameSize() =>
        _gameWindow?.State.ClientBounds is { IsEmpty: false } bounds ? new PixelSize(bounds.Width, bounds.Height) : null;

    private string CurrentUiScale()
    {
        var calibration = Settings!.Global(CalibrationSettings.SectionKey).Get<CalibrationSettings>();
        return GameSize() is { } size ? calibration.UiScaleFor(size, _profiles) : calibration.ValidUiScale;
    }

    private bool CalibrationNeeded() => CurrentCalibration().Warning;

    private (string Text, bool Warning, IReadOnlyList<CalibrationItem> Items) CurrentCalibration() => HomeStatus.Calibration(
        _profiles!, _gameWindow!.State, CurrentUiScale(),
        EnabledRequirements());

    private string TrayStatus() => CalibrationNeeded() ? "Calibration needed" : _pipeline!.Controller.StatusText;

    private HomeState HomeState()
    {
        var (game, gameWarning) = HomeStatus.Game(_gameWindow!.State, CurrentUiScale());
        var (calibration, calibrationWarning, items) = CurrentCalibration();
        return new HomeState(
            game, gameWarning, calibration, calibrationWarning, items,
            _quickslots!.BarSummary, _overlay!.IsEnabled(SkillNotifierModule.ModuleId),
            _pipeline!.Controller.IsEnabled, _pipeline.Controller.StatusText,
            Settings!.Global(QuickMenuSettings.SectionKey).Get<QuickMenuSettings>().Describe(),
            Settings.Global(CharacterDetectSettings.SectionKey).Get<CharacterDetectSettings>().Automatic)
        {
            Alerts = ActiveAlerts(),
        };
    }

    // Each switched-on feature says for itself what it has on; the App only puts them in the player's order.
    private IReadOnlyList<AlertGroup> ActiveAlerts()
    {
        var groups = FeatureOrder().Sort(_modules!.Modules, m => m.Id)
            .Where(m => _overlay!.IsEnabled(m.Id))
            .Select(m => new AlertGroup(m.DisplayName, (m as IActiveAlertSource)?.ActiveAlerts ?? []))
            .ToList();
        var detect = Settings!.Global(CharacterDetectSettings.SectionKey).Get<CharacterDetectSettings>();
        var automatic = detect.Automatic && detect.AutomaticMessage;
        if (automatic || detect.Feedback == DetectFeedback.Banner)
        {
            var note = automatic ? "" : "when you press Detect";
            groups.Add(new AlertGroup(GeneralSettingsView.Title, [new ActiveAlert("Character Detected", AlertKinds.Banner, note)]));
        }
        return groups.Where(g => g.Alerts.Count > 0).ToList();
    }

    /// <summary>The window's pages: Home, the features with their switches, then the App pages: General, Banners and Boss fights.</summary>
    private IReadOnlyList<SettingsPage> Pages()
    {
        // Home's button flips the General page's switch, so the two never differ.
        var characterDetect = new CharacterDetectSettingsView(
            Settings!.Global(CharacterDetectSettings.SectionKey),
            () => _characters!.Characters.Select(c => (c.Id, c.Name)).ToList(),
            ApplyAutomaticDetection);
        var home = new HomeView(HomeState, new HomeActions(
            ShowCalibration, ShowBarSetup, StartEditLayout,
            () => ShowSettings(GeneralSettingsView.Title),
            () => characterDetect.Automatic.IsChecked = characterDetect.Automatic.IsChecked != true)
        {
            OpenPage = title => ShowSettings(title),
        });
        var features = SettingsPage.FromModules(FeatureOrder().Sort(_modules!.Modules, m => m.Id)).Select((page, i) => page with
        {
            Group = i == 0 ? "Features" : null,
            Switch = new PageSwitch(
                () => _overlay!.IsEnabled(page.ModuleId!), on => _overlay!.SetModuleEnabled(page.ModuleId!, on)),
        });
        var detection = new SettingsPage("Detection", new DetectionView(
            () => _pipeline!.Controller.StatusText,
            new ReadRateSettingsView(Settings!.Global(ReadRateSettings.SectionKey), s =>
            {
                _pipeline!.SetRates(s);
                _nameWatcher.Every = TimeSpan.FromSeconds(s.NameCheck);
            })))
        {
            Switch = new PageSwitch(() => _pipeline!.Controller.IsEnabled, on => _pipeline!.Controller.SetEnabled(on)),
        };
        var app = new List<SettingsPage> { new(GeneralSettingsView.Title, GeneralPage(characterDetect)) { Group = "App" } };
        if (_alerts?.CreateBannerCards() is { Count: > 0 } banners)
        {
            app.Add(new SettingsPage(AppPages.Banners, new BannersSettingsView([.. banners])));
        }
        app.Add(new SettingsPage(BossFightsPageView.Title, BossFightsPage()));
        return [new SettingsPage(HomeTitle, home), detection, .. features, .. app];
    }

    private GeneralSettingsView GeneralPage(CharacterDetectSettingsView characterDetect)
    {
        var updates = Settings!.Global(Updates.UpdateCheck.SettingsKey);
        return new GeneralSettingsView(
            new OverlaySettingsView(Settings.Global(OverlaySettings.SectionKey)),
            new CalibrationPromptSettingsView(
                Settings.Global(RecalibrationPromptSettings.SectionKey), _profiles, profilesChanged: OnCalibrationDeleted),
            new Updates.UpdatesSettingsView(updates, Updates.UpdateCheck.CurrentVersion, () => Updates.UpdateCheck.CheckNowAsync(updates)),
            new QuickMenuSettingsView(Settings.Global(QuickMenuSettings.SectionKey), _elevation, Shutdown),
            new Troubleshooting(
                () => _debugWindow?.IsShown ?? false,
                on =>
                {
                    if (on != (_debugWindow?.IsShown ?? false))
                    {
                        ToggleDebugView();
                    }
                },
                () => SaveDebugScreenshot(null),
                OpenSettingsFolder),
            new AppearanceSettingsView(Settings.Global(AppearanceSettings.SectionKey), ReopenSettings),
            characterDetect);
    }

    private BossFightsPageView BossFightsPage() => new(new BossFightSettingsView(
        Settings!.Global(BossFightSettings.SectionKey), endAfter => _pipeline!.BossFight.EndAfter = endAfter));

    private static void OpenSettingsFolder()
    {
        try
        {
            var folder = Path.GetDirectoryName(SettingsStore.DefaultPath)!;
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't open the settings folder: {ex.Message}");
        }
    }

    /// <summary>The frame and boxes as they are now, for a screenshot saved a moment later.</summary>
    private async Task<(TemplateImage Frame, DebugSnapshot Boxes)> GrabAsync()
    {
        var boxes = DebugSnapshot.Create(_pipeline!.Controller, _pipeline.Capture);
        var frame = await _screenshots!.GrabGameAsync(CancellationToken.None);
        return (frame, boxes);
    }

    private async void SaveDebugScreenshot(Task<(TemplateImage Frame, DebugSnapshot Boxes)>? grabbed)
    {
        try
        {
            var (frame, boxes) = await (grabbed ?? GrabAsync());
            var folder = DebugScreenshot.Save(frame, boxes, DebugScreenshot.DefaultFolder, DateTime.Now);
            if (AppDialog.Ask("MapleOverlay", $"Screenshot saved to {folder}", "Open Folder", "Close"))
            {
                Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't save the screenshot: {ex}");
            Theme.AppDialog.Tell("MapleOverlay", $"Couldn't save the screenshot: {ex.Message}");
        }
    }

    private void OnProfilesChanged()
    {
        _pipeline?.Controller.Reload(); // use the calibration as it now is right away
        _templateImages?.NotifyProfileChanged();
        _quickslots?.NotifyChanged();
    }

    private void ShowQuickMenu(QuickMenuSettings hotkey)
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
        // Taken now, so the saved picture shows the moment the key was pressed and not the menu's aftermath.
        var grabbed = _debugWindow?.IsShown == true ? GrabAsync() : null;
        var needed = CalibrationNeeded();
        var graph = _modules!.Modules.OfType<Features.DamageGraph.DamageGraphModule>().Single();
        var menuSettings = Settings!.Global(QuickMenuSettings.SectionKey);
        _quickMenu = new QuickMenuWindow(
            () => QuickMenuContents.Build(
                CharacterMenu(), _overlay!, PipelineMenu(), StartEditLayout,
                openCalibration: ShowCalibration,
                openApp: () => ShowSettings(),
                calibrate: needed ? ShowCalibration : null,
                saveScreenshot: grabbed is null ? null : () => SaveDebugScreenshot(grabbed),
                closeAfterCharacter: menuSettings.Get<QuickMenuSettings>().CloseAfterCharacter,
                openSettings: title => ShowSettings(title),
                presetsFor: CharacterPresets,
                order: FeatureOrder(),
                record: graph.IsRunning ? (graph.IsRecording, graph.ToggleRecording) : null,
                openLastGraph: graph.IsRunning && graph.LastFight() is not null ? graph.OpenGraph : null),
            hotkey, _gameWindow.State.ClientBounds,
            header: () => QuickMenuContents.Header(CharacterMenu(), PipelineMenu(), CharacterPresets),
            featureStatus: () => QuickMenuContents.FeatureStatus(_overlay!, PipelineMenu()));
        _quickMenu.Closed += (_, _) => _quickMenu = null;
        _quickMenu.Open();
    }

    // A character's skill and summon notifier presets, for the quick menu's flyout. The Fatal tracker has none.
    private IReadOnlyList<PresetGroup> CharacterPresets(string characterId)
    {
        var characters = _characters!;
        var groups = new List<PresetGroup?>();
        if (_modules!.Modules.OfType<SkillNotifierModule>().FirstOrDefault() is { } skills)
        {
            groups.Add(PresetGroup.Skills(
                characterId, characters.Active.Id, skills.Settings,
                () => characters.SectionFor(characterId, SkillNotifierModule.ModuleId).Get<SkillNotifierCharacterSettings>(),
                characters.Select));
        }
        if (_modules.Modules.OfType<SummonTimersModule>().FirstOrDefault() is { } summons)
        {
            groups.Add(PresetGroup.Summons(
                characterId, characters.Active.Id, summons.Settings,
                () => characters.SectionFor(characterId, SummonTimersModule.ModuleId).Get<SummonCharacterSettings>(),
                characters.Select));
        }
        return groups.OfType<PresetGroup>().ToList();
    }

    private CharacterMenu CharacterMenu()
    {
        var characters = _characters!;
        var list = characters.Characters.Select(c => (c.Id, c.Name)).ToList();
        return new CharacterMenu(
            list,
            characters.Active.Id,
            characters.Select,
            () =>
            {
                if (NewCharacterDialog.Ask(list, characters.Active.Id) is { } created)
                {
                    characters.Create(created.Name, created.CopyFromId);
                }
            },
            () =>
            {
                var active = characters.Active;
                if (NameDialog.Ask("Rename Character", active.Name) is { } name)
                {
                    characters.Rename(active.Id, name);
                }
            },
            () =>
            {
                var active = characters.Active;
                if (AppDialog.Ask(
                        "MapleOverlay", $"Delete \"{active.Name}\" and its watched skills? This can't be undone.",
                        "Delete", "Cancel", danger: true))
                {
                    characters.Delete(active.Id);
                }
            })
        {
            Move = (id, index) => characters.Move(id, index),
            Detect = DetectCharacter,
        };
    }

    /// <summary>Opens the window that makes fight graphs from a video, or brings it to the front.</summary>
    private void ShowReadVideo()
    {
        if (_readVideo is { } open)
        {
            open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var graph = _modules!.Modules.OfType<Features.DamageGraph.DamageGraphModule>().Single();
        _readVideo = new FightVideos.ReadVideoWindow(
            _characters!.Characters.Select(c => (c.Id, c.Name)).ToList(), _characters.Active.Id,
            path => new FightVideos.FightVideoJob(
                path, file => new Capture.Video.VideoFile(file), _profiles!, Settings!.Global(CalibrationSettings.SectionKey).Get<CalibrationSettings>(),
                _barSettings!.Get<QuickslotBarSettings>().Setup(),
                TimeSpan.FromSeconds(Math.Max(Settings.Global(BossFightSettings.SectionKey).Get<BossFightSettings>().EndAfter.TotalSeconds, graph.LogEndSeconds)),
                TimeSpan.FromSeconds(graph.ShortestSeconds)),
            id => FightVideos.CharacterVideoSetup.Of(
                Settings!, _characters, _characters.Characters.FirstOrDefault(c => c.Id == id) ?? _characters.Active, module => _overlay!.IsEnabled(module)),
            graph.AddFromVideoAsync, new FightVideos.OwnVideoSetupStore(FightVideos.OwnVideoSetupStore.DefaultFolder));
        _readVideo.Closed += (_, _) => _readVideo = null;
        _readVideo.Show();
        _readVideo.Activate();
    }

    private async Task<TemplateImageData?> PictureOfGame() =>
        await GrabForDetection(CancellationToken.None) is var (width, height, bgra) ? new TemplateImageData(width, height, bgra) : null;

    /// <summary>One game picture for reading the name; null when the game can't be seen (not running, minimised).</summary>
    private async Task<(int Width, int Height, byte[] Bgra)?> GrabForDetection(CancellationToken cancellationToken)
    {
        if (_gameWindow?.State.CanOverlay != true)
        {
            return null;
        }
        var frame = await _screenshots!.GrabGameAsync(cancellationToken);
        return (frame.Width, frame.Height, frame.Pixels.ToArray());
    }

    /// <summary>
    /// Keeps the bottom-left strip of a picture no name was read from, in the settings folder, so a miss can be looked at.
    /// Local only; the newest few are kept.
    /// </summary>
    private static void SaveUnreadableName(int width, int height, byte[] bgra)
    {
        try
        {
            var (x, y, w, h) = CharacterNameReader.Region(width, height);
            var folder = Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "detect-misses");
            Directory.CreateDirectory(folder);
            foreach (var old in new DirectoryInfo(folder).GetFiles("*.png").OrderByDescending(f => f.LastWriteTime).Skip(9))
            {
                old.Delete();
            }
            new TemplateImage(width, height, bgra).Crop(new MapleOverlay.Calibration.PixelRect(x, y, w, h))
                .SavePng(Path.Combine(folder, $"miss-{DateTime.Now:yyyyMMdd-HHmmss}.png"));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't keep the unreadable name picture: {ex.Message}");
        }
    }

    /// <summary>
    /// Keeps a picture of what a burst icon matched, with its score, when it appears, is lost or stays longer than any
    /// burst lasts, in the settings folder, so misreads can be looked at. Local only; the newest few hundred are kept.
    /// </summary>
    private static void SaveBurstIconPicture(BuffIconPictured seen)
    {
        try
        {
            var folder = Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "burst-icons");
            Directory.CreateDirectory(folder);
            foreach (var old in new DirectoryInfo(folder).GetFiles("*.png").OrderByDescending(f => f.LastWriteTime).Skip(299))
            {
                old.Delete();
            }
            var name = string.Create(CultureInfo.InvariantCulture,
                $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{seen.BuffId}-{seen.Moment}-{seen.Score:0.00}.png");
            new TemplateImage(seen.Picture.Width, seen.Picture.Height, seen.Picture.Bgra.ToArray()).SavePng(Path.Combine(folder, name));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't keep the picture of a burst icon: {ex.Message}");
        }
    }

    /// <summary>Reads the character's name from the game and switches to it (the quick menu, the keybind and the window's button).</summary>
    private async void DetectCharacter()
    {
        try
        {
            if (await _detection!.DetectAsync() is not { Message: { } message } result)
            {
                return;
            }
            var feedback = Settings!.Global(CharacterDetectSettings.SectionKey).Get<CharacterDetectSettings>().Feedback;
            if (feedback != DetectFeedback.Banner)
            {
                return;
            }
            if (_gameWindow!.State.CanOverlay)
            {
                _alerts?.CharacterBanner.Show(message);
            }
            else if (_settingsWindow?.IsActive == true)
            {
                Theme.AppDialog.Tell("MapleOverlay", message); // nothing to draw a banner on
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Character detection failed: {ex}");
        }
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
        _debugWindow ??= new DebugWindow(_overlayGate!, () => DebugSnapshot.Create(_pipeline!.Controller, _pipeline.Capture));
        _debugWindow.SetActive(!_debugWindow.IsShown);
    }

    /// <summary>
    /// Asks the player to calibrate at startup and whenever the game's client size changes and has no usable
    /// profile. Deferred until the app is idle so the question doesn't block startup.
    /// </summary>
    /// <summary>
    /// An icon scaled from another size's calibration is recognised only barely: offer to calibrate it here. Called on
    /// the capture thread.
    /// </summary>
    private void OnScaledIconWeak(string iconId) => Dispatcher.BeginInvoke(() =>
    {
        if (_gameWindow?.State is { CanOverlay: true } state)
        {
            var name = EnabledRequirements().Icons.FirstOrDefault(i => i.IconId == iconId)?.DisplayName ?? iconId;
            var bracket = name.IndexOf(" (", StringComparison.Ordinal);
            _recalibration?.CheckWeakMatch(
                new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height), iconId, bracket > 0 ? name[..bracket] : name);
        }
    });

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
        // the tracker also reports every move of the game window. A size only counts once it has stopped changing,
        // so the question doesn't come up while the player is still dragging the window.
        PixelSize? lastSize = null;
        var settle = new SettleDebouncer<PixelSize>(_clock ?? new SystemClock(), SizeSettleTime);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        async void CheckSettled(PixelSize size)
        {
            if (size != lastSize)
            {
                lastSize = size;
                await ReadUiScale(size); // so the question names the UI size the game is using
                _recalibration.Check(size);
            }
        }

        timer.Tick += (_, _) =>
        {
            if (settle.TryTakeSettled() is { } size)
            {
                CheckSettled(size);
            }
            if (!settle.IsPending)
            {
                timer.Stop();
            }
        };

        void Observe(GameWindowState state)
        {
            if (state.Status == GameWindowStatus.NotFound)
            {
                lastSize = null;
                settle.Reset();
                timer.Stop();
                return;
            }
            if (!state.CanOverlay)
            {
                return;
            }
            settle.Observe(new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height));
            if (settle.IsPending && !timer.IsEnabled)
            {
                timer.Start();
            }
        }

        gameWindow.Changed += (_, state) => Dispatcher.BeginInvoke(() => Observe(state));
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => Observe(gameWindow.State));
    }

    /// <summary>How long the game's size must stay the same before the calibration question may come up.</summary>
    internal static readonly TimeSpan SizeSettleTime = TimeSpan.FromSeconds(1.5);

    /// <summary>At a resolution with no known UI size, reads it off the quickslot bar.</summary>
    private async Task ReadUiScale(PixelSize size)
    {
        var section = Settings!.Global(CalibrationSettings.SectionKey);
        if (!UiLayout.UiScalesDiffer(size) || section.Get<CalibrationSettings>().KnownUiScaleFor(size, _profiles) is not null)
        {
            return;
        }
        try
        {
            var frame = await _screenshots!.GrabGameAsync(CancellationToken.None);
            var calibration = section.Get<CalibrationSettings>();
            if (frame.Size == size && QuickslotDetection.Detect(frame, calibration.ValidUiScale) is { } found)
            {
                UseUiScale(size, found.UiScale);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"Couldn't read the UI size: {ex.Message}");
        }
    }

    /// <summary>Follows a switch of UI size made while the resolution stays the same.</summary>
    private void WatchUiScale(SettingsStore settings)
    {
        var watcher = new UiScaleWatcher();
        var section = settings.Global(CalibrationSettings.SectionKey);
        var barSettings = _barSettings!;
        // Read on the capture thread for every frame.
        var hasBar = barSettings.Get<QuickslotBarSettings>().Setup() is not null;
        var detection = _pipeline!.Controller.Pipeline;
        // The watcher needs the part of the screen a bar can be in, and capture reads back only what is asked for.
        detection.ExtraRegions = size =>
        {
            var areas = new List<ClientRect>(2);
            if (Volatile.Read(ref hasBar) && UiScaleWatcher.Area(size) is { } area)
            {
                areas.Add(area);
            }
            if (Volatile.Read(ref _detectAutomatically))
            {
                var (x, y, width, height) = CharacterNameReader.Region(size.Width, size.Height);
                areas.Add(new ClientRect(x, y, width, height));
            }
            return areas;
        };
        _quickslots!.Changed += (_, _) =>
        {
            Volatile.Write(ref hasBar, barSettings.Get<QuickslotBarSettings>().Setup() is not null);
            detection.RefreshRegions();
        };
        detection.RefreshRegions();
        _pipeline!.FrameCaptured += (_, captured) =>
        {
            if (!Volatile.Read(ref hasBar) || watcher.Sample(captured) is not { } sample)
            {
                return;
            }
            Dispatcher.BeginInvoke(() =>
            {
                if (barSettings.Get<QuickslotBarSettings>().Setup() is { } bar
                    && watcher.Look(sample, section.Get<CalibrationSettings>().UiScaleFor(sample.Client, _profiles), bar) is { } uiScale)
                {
                    UseUiScale(sample.Client, uiScale);
                    _recalibration?.Check(sample.Client, askAgain: true);
                }
            });
        };
    }

    /// <summary>Automatic character detection: looks at the name while detection is on and reads it when it changes.</summary>
    private void WatchCharacterName()
    {
        _nameWatcher.Every = TimeSpan.FromSeconds(Settings!.Global(ReadRateSettings.SectionKey).Get<ReadRateSettings>().NameCheck);
        ApplyAutomaticDetection();
        _pipeline!.FrameCaptured += (_, captured) =>
        {
            if (!Volatile.Read(ref _detectAutomatically) || !_pipeline.Controller.IsEnabled
                || _nameWatcher.Sample(captured) is not { } change)
            {
                return;
            }
            Dispatcher.BeginInvoke(() => DetectChangedCharacter(change));
        };
    }

    // The setting changed: capture reads the name area only while it is on.
    private void ApplyAutomaticDetection()
    {
        var on = Settings!.Global(CharacterDetectSettings.SectionKey).Get<CharacterDetectSettings>().Automatic;
        if (on != _detectAutomatically)
        {
            _nameWatcher.Reset();
            Volatile.Write(ref _detectAutomatically, on);
            Trace.TraceInformation($"Automatic character detection {(on ? "on" : "off")}");
        }
        _pipeline!.Controller.Pipeline.RefreshRegions();
    }

    private async void DetectChangedCharacter(NameChange change)
    {
        try
        {
            var done = await _detection!.DetectChangeAsync(change, result =>
            {
                if (Settings!.Global(CharacterDetectSettings.SectionKey).Get<CharacterDetectSettings>().AutomaticMessage
                    && _gameWindow!.State.CanOverlay && result.Message is { } message)
                {
                    _alerts?.CharacterBanner.Show(message);
                }
            });
            if (!done)
            {
                _nameWatcher.Retry();
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Automatic character detection failed: {ex.Message}");
        }
    }

    // Deleting the calibration in use leaves the game uncalibrated: ask about that straight away.
    private void OnCalibrationDeleted()
    {
        OnProfilesChanged();
        Dispatcher.BeginInvoke(() =>
        {
            if (GameSize() is { } size)
            {
                _recalibration?.Check(size, askAgain: true);
            }
        });
    }

    private void UseUiScale(PixelSize size, string uiScale)
    {
        var section = Settings!.Global(CalibrationSettings.SectionKey);
        var calibration = section.Get<CalibrationSettings>();
        calibration.Remember(size, uiScale);
        section.Set(calibration);
        OnProfilesChanged(); // other cells and another profile
    }

    /// <summary>What the enabled modules need from calibration, merged.</summary>
    private CalibrationRequirements EnabledRequirements() =>
        CalibrationRequirementsCollector.Collect(
            (_modules?.Modules ?? []).Where(m => _overlay?.IsEnabled(m.Id) ?? true));

    private CalibrationRequirements WizardRequirements() => Calibration.WizardRequirements.For(
        (_modules?.Modules ?? []).ToList(), id => _overlay?.IsEnabled(id) ?? true, _requestedStep);

    private string? _requestedStep; // the step a calibrate button asked for, while the wizard is open

    private bool _askingGameArea;

    /// <summary>
    /// Opens the calibration wizard, or brings it to the front if it is already open. When the game window is bigger than
    /// the game (expanded UI), the game-area step comes first (<see cref="AskGameAreaAsync"/>).
    /// </summary>
    internal async void ShowCalibration() => await ShowCalibrationAsync();

    /// <summary><see cref="ShowCalibration"/>, finished once the wizard is open.</summary>
    private async Task ShowCalibrationAsync()
    {
        if (_calibrationWindow is not null)
        {
            WindowOrder.BringToFront(_calibrationWindow);
            return;
        }
        if (_askingGameArea)
        {
            return;
        }
        _askingGameArea = true;
        try
        {
            await AskGameAreaAsync();
        }
        finally
        {
            _askingGameArea = false;
        }
        if (_calibrationWindow is not null)
        {
            WindowOrder.BringToFront(_calibrationWindow);
            return;
        }
        _calibrationWindow = new CalibrationWizardWindow(
            _profiles ??= new CalibrationProfileStore(CalibrationProfileStore.DefaultRootDirectory),
            Settings!.Global(CalibrationSettings.SectionKey),
            WizardRequirements,
            new GameScreenshotSource(_clock ?? new SystemClock(), () => _gameArea?.Current));
        _calibrationWindow.Topmost = true; // stays over the game while the player works with both
        _calibrationWindow.Closed += (_, _) =>
        {
            _calibrationWindow = null;
            _requestedStep = null;
            if (_returnAfterCalibration is { } page)
            {
                _returnAfterCalibration = null;
                ShowSettings(page);
            }
        };
        _calibrationWindow.Saved += (_, _) => OnProfilesChanged();
        _calibrationWindow.Show();
        WindowOrder.BringToFront(_calibrationWindow);
    }

    /// <summary>
    /// Shows the game-area step when the running game's window is bigger than any game size. Does nothing when the game can't be
    /// captured (the wizard can still load a PNG) or the window already is a game size, where a leftover area is dropped.
    /// Cancelling leaves the saved area as it was.
    /// </summary>
    private async Task AskGameAreaAsync()
    {
        // Without a visible game the grab would only time out (seconds), and the wizard can still load a PNG.
        if (_gameArea is null || _screenshots is not GameScreenshotSource source || _gameWindow?.State.CanOverlay != true)
        {
            return;
        }
        TemplateImage whole;
        try
        {
            whole = await source.GrabWholeWindowAsync(CancellationToken.None);
        }
        catch (ScreenshotException)
        {
            return;
        }
        if (!GameAreaEditor.IsNeeded(whole.Width, whole.Height))
        {
            if (_gameArea.Current is not null)
            {
                _gameArea.Set(null);
            }
            return;
        }
        var window = new GameAreaWindow(whole, _gameArea.Current);
        window.ShowDialog();
        if (!window.Cancelled)
        {
            _gameArea.Set(window.Result);
            OnProfilesChanged(); // the game's size, and with it the profile, may have changed
        }
    }

    private OverlayController StartOverlay(
        SettingsStore settings, WidgetLayout layout, IReadOnlyList<IEditLayoutItem> editItems, IGameWindowTracker gameWindow,
        Func<IFeatureModule, IModuleContext> contextFor)
    {
        var window = new OverlayWindow();
        MainWindow = window;
        var enablement = new ModuleEnablement(settings.Global(ModuleEnablement.SectionKey));
        // Before the modules start: an old "Show the Fatal tracker" off becomes the module's switch.
        FatalOffSwitchMigration.Run(settings.Module(FatalOffSwitchMigration.ModuleId), enablement);
        var overlay = new OverlayController(
            _modules!,
            contextFor,
            enablement,
            layout,
            gameWindow,
            window,
            editItems);
        overlay.Start();
        return overlay;
    }

    /// <summary>Opens the window, or brings it to the front if it is already open.</summary>
    internal void ShowSettings() => ShowSettings(null);

    /// <summary>As <see cref="ShowSettings()"/>, on the page with this title, with <paramref name="section"/> opened.</summary>
    private void ShowSettings(string? page, string? section = null)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(Pages());
            _settingsWindow.FeaturesReordered = ids => FeatureOrder().Save(ids);
            _settingsWindow.SetDetectionSource(() => _pipeline?.Controller.IsEnabled ?? true);
            _settingsWindow.SetCharacters(CharacterMenu);
            WindowOrder.Track(_settingsWindow);
            _settingsWindow.Activated += (_, _) => _overlayGate?.Reevaluate(); // the widgets go at once, not at the next poll
            var window = _settingsWindow;
            window.Closed += (_, _) =>
            {
                if (_settingsWindow == window)
                {
                    _settingsWindow = null;
                }
            };
            if (_reopenAt is var ((left, top, width, height), state))
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                (window.Left, window.Top, window.Width, window.Height) = (left, top, width, height);
                window.WindowState = state;
                _reopenAt = null;
            }
            window.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized)
        {
            _settingsWindow.WindowState = WindowState.Normal;
        }
        if (page is not null)
        {
            _settingsWindow.SelectPage(page, section);
        }
        WindowOrder.BringToFront(_settingsWindow);
    }

    /// <summary>After a new look is picked: the window closes and opens again on the same page, drawn in the new look.</summary>
    private ((double Left, double Top, double Width, double Height) Bounds, WindowState State)? _reopenAt;

    private void ReopenSettings()
    {
        if (_settingsWindow is not { } old)
        {
            return;
        }
        var page = old.SelectedPageTitle;
        var bounds = old.RestoreBounds;
        var state = old.WindowState;
        // After the picker's own change has finished, as the window it is in is about to go.
        Dispatcher.BeginInvoke(() =>
        {
            old.Close();
            _reopenAt = bounds.IsEmpty ? null : ((bounds.Left, bounds.Top, bounds.Width, bounds.Height), state == WindowState.Maximized ? state : WindowState.Normal);
            ShowSettings(page);
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _hotkey?.Dispose();
        _detectHotkey?.Dispose();
        _recordHotkey?.Dispose();
        _quickMenu?.CloseOnce();
        _debugWindow?.Close();
        _quickslots?.Dispose();
        _lastGameSize?.Dispose();
        _overlayGate?.Dispose();
        _pipeline?.Dispose(); // stops capture and the game window tracker
        _profile?.Dispose();
        _overlay?.Dispose(); // stops every module
        _instance?.Dispose(); // last, so a waiting copy starts once this one is done
        base.OnExit(e);
    }
}
