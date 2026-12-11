using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.Sample;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests;

public class SampleModuleTests
{
    [Fact]
    public void Needs_no_calibration_and_has_no_widgets()
    {
        var module = new SampleModule();

        Assert.Equal("sample", module.Id);
        Assert.Empty(module.CalibrationRequirements.Regions);
        Assert.Empty(module.CalibrationRequirements.Icons);
        Assert.Null(module.CreateWidget());
        Assert.Null(module.CreateSettingsView());
    }

    [Fact]
    public void Runs_through_its_lifecycle()
    {
        var module = new SampleModule();

        Assert.Throws<InvalidOperationException>(module.Start);

        module.Initialize(new TestContext());
        module.Start();
        Assert.True(module.IsRunning);

        module.Stop();
        Assert.False(module.IsRunning);
    }

    private sealed class TestContext : IModuleContext
    {
        public IEventSubscriber Events { get; } = new EventBus(new ManualUiDispatcher());

        public IClock Clock { get; } = new FakeClock();

        public ISettingsSection Settings { get; } = new InMemorySettingsSection("sample");

        public IAlertServices Alerts { get; } = new FakeAlertServices();

        public ITemplateImages TemplateImages { get; } = new FakeTemplateImages();
    }
}
