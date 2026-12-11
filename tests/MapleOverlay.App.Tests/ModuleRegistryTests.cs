using MapleOverlay.App.Modules;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.Sample;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class ModuleRegistryTests
{
    private readonly List<string> _log = [];
    private readonly IModuleContext _context =
        new ModuleContext(new EventBus(new ManualUiDispatcher()), new FakeClock(), new InMemorySettingsSection(), new FakeAlertServices(), new FakeTemplateImages());

    [Fact]
    public void Keeps_modules_in_registration_order()
    {
        var registry = new ModuleRegistry();
        registry.Register(new RecordingModule("b", _log));
        registry.Register(new RecordingModule("a", _log));

        Assert.Equal(new[] { "b", "a" }, registry.Modules.Select(m => m.Id));
        Assert.Equal("a", registry.Find("a")?.Id);
        Assert.Null(registry.Find("missing"));
    }

    [Fact]
    public void Rejects_duplicate_ids()
    {
        var registry = new ModuleRegistry();
        registry.Register(new RecordingModule("fatal", _log));

        Assert.Throws<InvalidOperationException>(() => registry.Register(new RecordingModule("fatal", _log)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Fatal")]
    [InlineData("skill notifier")]
    [InlineData("-fatal")]
    [InlineData("skill--notifier")]
    [InlineData("fatal-")]
    public void Rejects_invalid_ids(string id)
    {
        Assert.Throws<ArgumentException>(() => new ModuleRegistry().Register(new RecordingModule(id, _log)));
    }

    [Theory]
    [InlineData("fatal")]
    [InlineData("skill-notifier")]
    [InlineData("rebuff2")]
    public void Accepts_valid_ids(string id)
    {
        new ModuleRegistry().Register(new RecordingModule(id, _log));
    }

    [Fact]
    public void StartAll_initializes_then_starts_each_module_with_its_context()
    {
        var registry = new ModuleRegistry();
        var a = new RecordingModule("a", _log);
        registry.Register(a);
        registry.Register(new RecordingModule("b", _log));

        registry.StartAll(_ => _context);

        Assert.Equal(new[] { "a:init", "a:start", "b:init", "b:start" }, _log);
        Assert.Same(_context, a.Context);
    }

    [Fact]
    public void StopAll_stops_in_reverse_order_and_restart_does_not_reinitialize()
    {
        var registry = new ModuleRegistry();
        registry.Register(new RecordingModule("a", _log));
        registry.Register(new RecordingModule("b", _log));
        registry.StartAll(_ => _context);
        _log.Clear();

        registry.StopAll();
        registry.StopAll(); // already stopped: no second Stop
        registry.StartAll(_ => _context);
        registry.StartAll(_ => _context); // already running: no second Start

        Assert.Equal(new[] { "b:stop", "a:stop", "a:start", "b:start" }, _log);
    }

    [Fact]
    public void Single_modules_start_and_stop_on_their_own_and_initialize_once()
    {
        var registry = new ModuleRegistry();
        var a = new RecordingModule("a", _log);
        registry.Register(a);
        registry.Register(new RecordingModule("b", _log));

        registry.Start(a, _ => _context);
        registry.Start(a, _ => _context);
        Assert.True(registry.IsRunning(a));
        registry.Stop(a);
        registry.Stop(a);
        registry.Start(a, _ => _context);

        Assert.Equal(new[] { "a:init", "a:start", "a:stop", "a:start" }, _log);
        Assert.False(registry.IsRunning(registry.Find("b")!));
    }

    [Fact]
    public void Starting_an_unregistered_module_throws()
    {
        var registry = new ModuleRegistry();

        Assert.Throws<InvalidOperationException>(() => registry.Start(new RecordingModule("a", _log), _ => _context));
        Assert.Throws<InvalidOperationException>(() => registry.Stop(new RecordingModule("a", _log)));
    }

    [Fact]
    public void The_app_registers_the_sample_module()
    {
        var registry = new ModuleRegistry();

        ModuleRegistrations.RegisterAll(registry);

        Assert.Contains(registry.Modules, m => m is SampleModule);
    }

    [Fact]
    public void Every_registered_module_starts_and_stops_cleanly()
    {
        var registry = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(registry);

        registry.StartAll(_ => _context);
        registry.StopAll();
    }

    private sealed class RecordingModule(string id, List<string> log) : IFeatureModule
    {
        public string Id => id;

        public string DisplayName => id;

        public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

        public IModuleContext? Context { get; private set; }

        public void Initialize(IModuleContext context)
        {
            Context = context;
            log.Add($"{id}:init");
        }

        public void Start() => log.Add($"{id}:start");

        public void Stop() => log.Add($"{id}:stop");

        public object? CreateWidget() => null;

        public object? CreateSettingsView() => null;
    }
}
