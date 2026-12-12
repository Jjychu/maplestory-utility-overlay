using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class CellGlowGateTests
{
    private static readonly ClientRect Cell = new(10, 20, 32, 32);

    private readonly FakeAlertServices _fake = new();
    private bool _onScreen = true;

    [Fact]
    public void A_skill_glow_shows_only_while_the_game_is_on_screen()
    {
        var gate = new CellGlowGate(_fake.Flash, () => _onScreen);

        gate.Flash(Cell, default, null, "a");
        _onScreen = false;
        gate.Flash(Cell, default, null, "b");

        Assert.Equal(["a"], _fake.GlowSkillIds);
    }

    [Fact]
    public void Untagged_glows_and_cancels_pass_through_without_a_game()
    {
        var gate = new CellGlowGate(_fake.Flash, () => _onScreen);
        _onScreen = false;

        gate.Flash(Cell, default, GlowStyle.Orbit); // the Alerts page's "Test glow"
        gate.Cancel("a");

        Assert.Equal(1, _fake.Flashes);
        Assert.Equal(["a"], _fake.CancelledGlows);
    }
}
