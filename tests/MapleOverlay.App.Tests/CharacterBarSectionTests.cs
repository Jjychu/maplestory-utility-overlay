using MapleOverlay.App.Quickslots;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class CharacterBarSectionTests
{
    [Fact]
    public void Each_character_has_its_own_bar_and_one_without_goes_by_the_shared_one()
    {
        var shared = new InMemorySettingsSection();
        var (a, b) = (new InMemorySettingsSection(), new InMemorySettingsSection());
        var active = a;
        var bar = new CharacterBarSection(shared, () => active);
        int Columns() => bar.Get<QuickslotBarSettings>().Columns;

        bar.Set(new QuickslotBarSettings { Confirmed = true, Columns = 12 }); // the first one is everyone's
        active = b;
        Assert.Equal(12, Columns());

        bar.Set(new QuickslotBarSettings { Confirmed = true, Columns = 8 });
        Assert.Equal(8, Columns());
        active = a;
        Assert.Equal(12, Columns());
        Assert.Equal(12, shared.Get<QuickslotBarSettings>().Columns);
    }
}
