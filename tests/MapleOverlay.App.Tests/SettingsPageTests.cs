using System.IO;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class SettingsPageTests
{
    [Fact]
    public void One_page_per_module_in_registration_order_hosting_its_view()
    {
        var view = new object();
        var pages = SettingsPage.FromModules([new StubModule("b", "Bee", () => view), new StubModule("a", "Ay", () => null)]);

        Assert.Equal(new[] { "Bee", "Ay" }, pages.Select(p => p.Title));
        Assert.Same(view, pages[0].Content);
    }

    [Fact]
    public void Module_without_a_view_gets_a_text_page()
    {
        var page = Assert.Single(SettingsPage.FromModules([new StubModule("a", "Ay", () => null)]));

        Assert.Equal("Ay has no settings.", page.Content);
    }

    [Fact]
    public void Module_whose_view_throws_gets_an_error_page_instead_of_breaking_the_window()
    {
        var page = Assert.Single(SettingsPage.FromModules(
            [new StubModule("a", "Ay", () => throw new InvalidOperationException("boom"))]));

        Assert.Contains("boom", Assert.IsType<string>(page.Content));
    }

    [Fact]
    public void Each_module_context_gets_the_section_for_its_own_id()
    {
        var dir = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"), new FakeClock(), _ => { });
            var registry = new ModuleRegistry();
            var a = new StubModule("a", "Ay", () => null);
            var b = new StubModule("b", "Bee", () => null);
            registry.Register(a);
            registry.Register(b);
            var bus = new EventBus(new ManualUiDispatcher());

            registry.StartAll(m => new ModuleContext(bus, new FakeClock(), store.Module(m.Id), new FakeAlertServices(), new FakeTemplateImages()));
            a.Context!.Settings.Set(new Counter { Value = 1 });
            b.Context!.Settings.Set(new Counter { Value = 2 });

            Assert.Equal("a", a.Context.Settings.Key);
            Assert.Equal(1, store.Module("a").Get<Counter>().Value);
            Assert.Equal(2, store.Module("b").Get<Counter>().Value);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    public sealed class Counter
    {
        public int Value { get; set; }
    }

    private sealed class StubModule(string id, string name, Func<object?> settingsView) : IFeatureModule
    {
        public string Id => id;

        public string DisplayName => name;

        public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

        public IModuleContext? Context { get; private set; }

        public void Initialize(IModuleContext context) => Context = context;

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public object? CreateWidget() => null;

        public object? CreateSettingsView() => settingsView();
    }
}
