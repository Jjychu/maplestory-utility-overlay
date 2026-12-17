using MapleOverlay.App.Calibration;
using MapleOverlay.Core;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Calibration;

public class GameAreaStoreTests
{
    [Fact]
    public void Nothing_saved_means_the_whole_window()
    {
        Assert.Null(new GameAreaStore(new InMemorySettingsSection()).Current);
    }

    [Fact]
    public void A_saved_area_is_read_back_by_a_new_store()
    {
        var section = new InMemorySettingsSection();
        new GameAreaStore(section).Set(new GameArea(102, 1280, 720));

        Assert.Equal(new GameArea(102, 1280, 720), new GameAreaStore(section).Current);
    }

    [Fact]
    public void Setting_null_goes_back_to_the_whole_window()
    {
        var section = new InMemorySettingsSection();
        var store = new GameAreaStore(section);
        store.Set(new GameArea(96, 1920, 1080));

        store.Set(null);

        Assert.Null(store.Current);
        Assert.Null(new GameAreaStore(section).Current);
    }
}
