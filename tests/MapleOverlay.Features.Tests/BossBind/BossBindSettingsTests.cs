using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.BossBind;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.BossBind;

public class BossBindSettingsTests
{
    [Fact]
    public void The_second_and_third_layers_come_back_from_the_file_and_count_as_a_change()
    {
        var section = new InMemorySettingsSection();
        var settings = new BossBindSettings();
        settings.SecondGlow.Enabled = true;
        settings.SecondGlow.Pattern = ScreenGlowPattern.Aurora;
        settings.SecondGlow.EnsureThird().Enabled = true;
        section.Set(settings);
        var loaded = new BossBindSettings();
        Assert.False(loaded.SameAs(settings));

        loaded.CopyFrom(section.Get<BossBindSettings>()); // as the module loads them

        Assert.Equal((true, ScreenGlowPattern.Aurora), (loaded.SecondGlow.Enabled, loaded.SecondGlow.Pattern));
        Assert.True(loaded.SecondGlow.Third!.Enabled);
        Assert.True(loaded.SameAs(settings));
    }
}
