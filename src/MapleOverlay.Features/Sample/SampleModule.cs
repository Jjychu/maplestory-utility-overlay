using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Features.Sample;

/// <summary>
/// A module that does nothing. It shows the shape of a feature (one folder + one registration line in
/// the App's ModuleRegistrations) and gives the registry and architecture tests something real to check.
/// </summary>
public sealed class SampleModule : IFeatureModule
{
    public string Id => "sample";

    public string DisplayName => "Sample (does nothing)";

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public bool IsInitialized { get; private set; }

    public bool IsRunning { get; private set; }

    public void Initialize(IModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        IsInitialized = true;
    }

    public void Start()
    {
        if (!IsInitialized)
        {
            throw new InvalidOperationException("Initialize must be called before Start.");
        }
        IsRunning = true;
    }

    public void Stop() => IsRunning = false;

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => null;
}
