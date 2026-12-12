using System.Text.Json;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class FatalOffSwitchMigrationTests
{
    private readonly InMemorySettingsSection _fatal = new("fatal");
    private readonly ModuleEnablement _enablement = new(new InMemorySettingsSection(ModuleEnablement.SectionKey));

    [Fact]
    public void An_unticked_box_becomes_the_module_turned_off_and_keeps_the_other_settings()
    {
        _fatal.Set(new OldSettings { Enabled = false, DigitSizePercent = 60 });

        FatalOffSwitchMigration.Run(_fatal, _enablement);

        Assert.False(_enablement.IsEnabled("fatal"));
        var values = _fatal.Get<Dictionary<string, JsonElement>>();
        Assert.False(values.ContainsKey("enabled"));
        Assert.Equal(60, values["digitSizePercent"].GetInt32());
    }

    [Fact]
    public void Turning_the_module_on_in_the_tray_afterwards_sticks()
    {
        _fatal.Set(new OldSettings { Enabled = false });
        FatalOffSwitchMigration.Run(_fatal, _enablement);
        _enablement.SetEnabled("fatal", true);

        FatalOffSwitchMigration.Run(_fatal, _enablement); // the next launch

        Assert.True(_enablement.IsEnabled("fatal"));
    }

    [Fact]
    public void A_ticked_box_or_no_settings_changes_nothing()
    {
        FatalOffSwitchMigration.Run(_fatal, _enablement);
        Assert.Equal(0, _fatal.SaveCount);

        _fatal.Set(new OldSettings { Enabled = true });
        FatalOffSwitchMigration.Run(_fatal, _enablement);

        Assert.Equal(1, _fatal.SaveCount);
        Assert.True(_enablement.IsEnabled("fatal"));
    }

    private sealed class OldSettings
    {
        public bool Enabled { get; set; }

        public int DigitSizePercent { get; set; } = 45;
    }
}
