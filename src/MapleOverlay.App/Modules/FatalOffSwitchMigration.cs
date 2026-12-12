using System.Text.Json;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Modules;

/// <summary>
/// The Fatal page used to have its own "Show the Fatal tracker" box (<c>"enabled": false</c> in the module's
/// section), which duplicated the tray's Modules toggle. A player who had unticked it gets the module turned off
/// there instead, so it stays off and the tray turns it back on. The old value is removed, so this happens once.
/// </summary>
internal static class FatalOffSwitchMigration
{
    public const string ModuleId = "fatal";

    private const string OldProperty = "enabled";

    public static void Run(ISettingsSection fatalSettings, ModuleEnablement enablement)
    {
        ArgumentNullException.ThrowIfNull(fatalSettings);
        ArgumentNullException.ThrowIfNull(enablement);

        // The whole section as it is, so the other Fatal settings are written back untouched.
        var values = fatalSettings.Get<Dictionary<string, JsonElement>>();
        if (!values.TryGetValue(OldProperty, out var enabled) || enabled.ValueKind != JsonValueKind.False)
        {
            return;
        }
        enablement.SetEnabled(ModuleId, false);
        values.Remove(OldProperty);
        fatalSettings.Set(values);
    }
}
