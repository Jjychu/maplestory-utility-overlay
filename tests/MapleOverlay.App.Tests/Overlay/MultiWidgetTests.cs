using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Overlay;

public class MultiWidgetTests
{
    private static readonly GameWindowState Game =
        new(GameWindowStatus.Visible, new PixelRect(100, 50, 1280, 720));

    [Fact]
    public void Each_of_a_modules_widgets_is_hosted_moved_and_removed_on_its_own()
    {
        var module = new ManyWidgets();
        module.List.Add(new ModuleWidget("a", "A", new object()));
        var registry = new ModuleRegistry();
        registry.Register(module);
        var view = new FakeView();
        var layout = new InMemorySettingsSection(WidgetLayout.SectionKey);
        using var overlay = new OverlayController(registry, _ => null!,
            new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)), new WidgetLayout(layout),
            new StubGameWindowTracker(Game), view);
        overlay.Start();
        Assert.Equal(["many.a"], view.Widgets);

        module.List.Add(new ModuleWidget("b", "B", new object()));
        module.Raise();
        Assert.Equal(["many.a", "many.b"], view.Widgets.Order());

        module.List.RemoveAt(0);
        module.Raise();
        Assert.Equal(["many.b"], view.Widgets);

        overlay.SetModuleEnabled("many", false);
        Assert.Empty(view.Widgets);
    }

    private sealed class ManyWidgets : IFeatureModule, IMultiWidgetModule
    {
        public List<ModuleWidget> List { get; } = [];

        public IReadOnlyList<ModuleWidget> Widgets => [.. List];

        public event EventHandler? WidgetsChanged;

        public void Raise() => WidgetsChanged?.Invoke(this, EventArgs.Empty);

        public string Id => "many";

        public string DisplayName => "Many";

        public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

        public void Initialize(IModuleContext context)
        {
        }

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public object? CreateWidget() => null;

        public object? CreateSettingsView() => null;
    }

    private sealed class FakeView : IOverlayView
    {
        public HashSet<string> Widgets { get; } = [];

        public void ShowGameWindow(GameWindowState state)
        {
        }

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1) =>
            Widgets.Add(moduleId);

        public void RemoveWidget(string moduleId) => Widgets.Remove(moduleId);

        public void SetEditMode(bool editing)
        {
        }

        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved
        {
            add { }
            remove { }
        }

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized
        {
            add { }
            remove { }
        }

        public event EventHandler? EditDoneRequested
        {
            add { }
            remove { }
        }
    }
}
