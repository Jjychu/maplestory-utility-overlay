using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.App.Tests.Overlay;

/// <summary>A module that records its lifecycle and counts widget creation.</summary>
internal sealed class TestModule(string id, Func<object?>? widget = null) : IFeatureModule
{
    public string Id => id;

    public string DisplayName => $"Module {id}";

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public List<string> Log { get; } = [];

    public int WidgetsCreated { get; private set; }

    public void Initialize(IModuleContext context) => Log.Add("init");

    public void Start() => Log.Add("start");

    public void Stop() => Log.Add("stop");

    public object? CreateWidget()
    {
        WidgetsCreated++;
        return widget?.Invoke();
    }

    public object? CreateSettingsView() => null;
}
