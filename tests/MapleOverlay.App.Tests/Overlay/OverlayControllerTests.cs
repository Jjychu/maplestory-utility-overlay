using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Tray;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Overlay;

public class OverlayControllerTests
{
    private static readonly GameWindowState Game =
        new(GameWindowStatus.Visible, new PixelRect(100, 50, 1280, 720));

    private readonly InMemorySettingsSection _enabledSection = new(ModuleEnablement.SectionKey);
    private readonly InMemorySettingsSection _layoutSection = new(WidgetLayout.SectionKey);
    private readonly StubGameWindowTracker _tracker = new(Game);
    private readonly FakeView _view = new();
    private readonly ModuleRegistry _registry = new();
    private readonly IModuleContext _context =
        new ModuleContext(new EventBus(new ManualUiDispatcher()), new FakeClock(), new InMemorySettingsSection(), new FakeAlertServices(), new FakeTemplateImages());

    private OverlayController CreateController(params IFeatureModule[] modules)
    {
        foreach (var module in modules)
        {
            _registry.Register(module);
        }
        return new OverlayController(_registry, _ => _context, new ModuleEnablement(_enabledSection),
            new WidgetLayout(_layoutSection), _tracker, _view);
    }

    [Fact]
    public void Start_shows_the_overlay_over_the_game_and_hosts_enabled_widgets_at_their_positions()
    {
        var widget = new object();
        var a = new TestModule("a", () => widget);
        var b = new TestModule("b");
        new WidgetLayout(_layoutSection).SetPosition("b", new PixelPoint(400, 300));
        var overlay = CreateController(a, b);

        overlay.Start();

        Assert.Equal(Game, _view.GameWindow);
        Assert.Equal(new[] { "init", "start" }, a.Log);
        Assert.Same(widget, _view.Widgets["a"].Widget);
        Assert.Equal(new PixelPoint(16, 16), _view.Widgets["a"].Position);
        Assert.Null(_view.Widgets["b"].Widget);
        Assert.Equal(new PixelPoint(400, 300), _view.Widgets["b"].Position);
    }

    [Fact]
    public void Disabled_modules_are_not_started_and_have_no_widget()
    {
        new ModuleEnablement(_enabledSection).SetEnabled("a", false);
        var a = new TestModule("a");
        var overlay = CreateController(a, new TestModule("b"));

        overlay.Start();

        Assert.Empty(a.Log);
        Assert.False(_view.Widgets.ContainsKey("a"));
        Assert.True(_view.Widgets.ContainsKey("b"));
    }

    [Fact]
    public void Turning_a_module_off_and_on_stops_and_restarts_it_reusing_its_widget()
    {
        var a = new TestModule("a", () => new object());
        var overlay = CreateController(a);
        overlay.Start();
        var widget = _view.Widgets["a"].Widget;

        overlay.SetModuleEnabled("a", false);
        Assert.False(_view.Widgets.ContainsKey("a"));
        Assert.False(overlay.IsEnabled("a"));
        Assert.False(new ModuleEnablement(_enabledSection).IsEnabled("a"));

        overlay.SetModuleEnabled("a", true);
        Assert.Same(widget, _view.Widgets["a"].Widget);
        Assert.Equal(1, a.WidgetsCreated);
        Assert.Equal(new[] { "init", "start", "stop", "start" }, a.Log);
    }

    [Fact]
    public void A_widget_that_throws_is_treated_as_no_widget()
    {
        var overlay = CreateController(new TestModule("a", () => throw new InvalidOperationException("boom")));

        overlay.Start();

        Assert.Null(_view.Widgets["a"].Widget);
    }

    [Fact]
    public void Follows_the_game_window_moving_minimizing_and_disappearing()
    {
        var overlay = CreateController();
        overlay.Start();
        var moved = new GameWindowState(GameWindowStatus.Visible, new PixelRect(-1920, 0, 1920, 1080));
        var minimized = new GameWindowState(GameWindowStatus.Minimized, default);

        _tracker.Update(moved);
        Assert.Equal(moved, _view.GameWindow);
        _tracker.Update(minimized);
        Assert.Equal(minimized, _view.GameWindow);
        Assert.False(_view.GameWindow!.CanOverlay);
        _tracker.Update(GameWindowState.NotFound);
        Assert.Equal(GameWindowState.NotFound, _view.GameWindow);

        overlay.Dispose();
        _tracker.Update(Game);
        Assert.Equal(GameWindowState.NotFound, _view.GameWindow);
    }

    [Fact]
    public void Edit_layout_toggles_the_view_and_done_turns_it_off()
    {
        var overlay = CreateController();
        overlay.Start();

        overlay.SetEditLayout(true);
        Assert.True(overlay.IsEditingLayout);
        Assert.True(_view.Editing);

        _view.ClickDone();
        Assert.False(overlay.IsEditingLayout);
        Assert.False(_view.Editing);
    }

    [Fact]
    public void Dropping_a_widget_saves_its_position()
    {
        var overlay = CreateController(new TestModule("a"));
        overlay.Start();

        _view.Drop("a", new PixelPoint(250, 125));

        Assert.Equal(new PixelPoint(250, 125), new WidgetLayout(_layoutSection).GetPosition("a", 0));
    }

    [Fact]
    public void Resizing_a_widget_saves_its_scale_and_keeps_its_position()
    {
        var overlay = CreateController(new TestModule("a"));
        overlay.Start();
        _view.Drop("a", new PixelPoint(250, 125));

        _view.Resize("a", 2.5);

        var layout = new WidgetLayout(_layoutSection);
        Assert.Equal(2.5, layout.GetScale("a"));
        Assert.Equal(new PixelPoint(250, 125), layout.GetPosition("a", 0));
    }

    [Fact]
    public void Widgets_start_at_their_saved_scale_and_at_1_when_there_is_none()
    {
        new WidgetLayout(_layoutSection).SetScale("b", 1.5, new PixelPoint(1, 2));
        var overlay = CreateController(new TestModule("a"), new TestModule("b"));

        overlay.Start();

        Assert.Equal(1, _view.Widgets["a"].Scale);
        Assert.Equal(1.5, _view.Widgets["b"].Scale);
        Assert.Equal(new PixelPoint(1, 2), _view.Widgets["b"].Position);
    }

    [Fact]
    public void Resizing_stops_being_saved_after_dispose()
    {
        var overlay = CreateController(new TestModule("a"));
        overlay.Start();
        overlay.Dispose();

        _view.Resize("a", 2);

        Assert.Equal(1, new WidgetLayout(_layoutSection).GetScale("a"));
    }

    [Fact]
    public void Dispose_stops_every_running_module()
    {
        var a = new TestModule("a");
        var overlay = CreateController(a);
        overlay.Start();

        overlay.Dispose();

        Assert.Equal("stop", a.Log[^1]);
    }

    [Fact]
    public void Tray_menu_lists_modules_with_checks_and_its_items_act_on_the_overlay()
    {
        new ModuleEnablement(_enabledSection).SetEnabled("b", false);
        var overlay = CreateController(new TestModule("a"), new TestModule("b"));
        overlay.Start();
        var settingsOpened = 0;
        var calibrationOpened = 0;
        var quit = 0;

        var menu = TrayMenu.Build(overlay, () => settingsOpened++, () => calibrationOpened++, () => quit++);

        Assert.Equal(new[] { "Modules", "Edit layout", "Settings...", "Calibrate...", "-", "Quit" }, menu.Select(i => i.Text));
        Assert.True(menu[4].IsSeparator);
        var modules = menu[0].Children!;
        Assert.Equal(new[] { ("Module a", true), ("Module b", false) }, modules.Select(m => (m.Text, m.IsChecked)));

        modules[0].OnClick!();
        Assert.False(overlay.IsEnabled("a"));
        modules[1].OnClick!();
        Assert.True(overlay.IsEnabled("b"));

        Assert.False(menu[1].IsChecked);
        menu[1].OnClick!();
        Assert.True(overlay.IsEditingLayout);
        Assert.True(TrayMenu.Build(overlay, () => { }, () => { }, () => { })[1].IsChecked);

        menu[2].OnClick!();
        menu[3].OnClick!();
        menu[5].OnClick!();
        Assert.Equal((1, 1, 1), (settingsOpened, calibrationOpened, quit));
    }

    private sealed class FakeView : IOverlayView
    {
        public GameWindowState? GameWindow { get; private set; }

        public Dictionary<string, (object? Widget, PixelPoint Position, double Scale)> Widgets { get; } = [];

        public bool Editing { get; private set; }

        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved;

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized;

        public event EventHandler? EditDoneRequested;

        public void ShowGameWindow(GameWindowState state) => GameWindow = state;

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1) =>
            Widgets[moduleId] = (widget, position, scale);

        public void RemoveWidget(string moduleId) => Widgets.Remove(moduleId);

        public void SetEditMode(bool editing) => Editing = editing;

        public void ClickDone() => EditDoneRequested?.Invoke(this, EventArgs.Empty);

        public void Resize(string moduleId, double scale) =>
            WidgetResized?.Invoke(this, new WidgetResizedEventArgs(moduleId, scale));

        public void Drop(string moduleId, PixelPoint position) =>
            WidgetMoved?.Invoke(this, new WidgetMovedEventArgs(moduleId, position));
    }
}
