using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests;

public sealed class HiddenEffectsTests
{
    [Fact]
    public void Hiding_and_showing_is_saved_and_show_all_clears_it()
    {
        var section = new InMemorySettingsSection();
        HiddenEffects.Use(section);
        try
        {
            HiddenEffects.Set(ScreenGlowPattern.Rain, true);
            HiddenEffects.Set(GlowStyle.Sparkle, true);
            HiddenEffects.Set(GlowStyle.Sparkle, true);

            Assert.True(HiddenEffects.IsHidden(ScreenGlowPattern.Rain));
            Assert.False(HiddenEffects.IsHidden(ScreenGlowPattern.Mist));
            Assert.Equal(["Sparkle"], section.Get<HiddenEffectList>().GlowStyles);

            HiddenEffects.Set(ScreenGlowPattern.Rain, false);
            Assert.False(HiddenEffects.IsHidden(ScreenGlowPattern.Rain));

            HiddenEffects.ShowAll();
            Assert.False(HiddenEffects.IsHidden(GlowStyle.Sparkle));

            Assert.True(HiddenEffects.Grouped);
            HiddenEffects.Grouped = false;
            HiddenEffects.HideAll();
            Assert.False(HiddenEffects.Grouped); // hiding everything keeps the choice of list
            Assert.True(HiddenEffects.IsHidden(ScreenGlowPattern.Edges));
            Assert.True(HiddenEffects.IsHidden(GlowStyle.SoftGlow));
        }
        finally
        {
            HiddenEffects.Use(null);
        }
    }
}
