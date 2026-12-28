using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>What <see cref="FlashService"/> holds on to as its glow windows close. The windows are placed far off screen.</summary>
public class FlashServiceWindowTests
{
    private static readonly PixelRect OffScreen = new(-30000, -30000, 1280, 720);
    private static readonly AlertColor Color = new(0xA0, 0x60, 0xFF);
    private static readonly TimeSpan Short = FlashService.MinLength;
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    private static ClientRect Cell(int i) => new(10 + i * 40, 10, 32, 32);

    private static void With(Action<FlashService> test, int stopFadeMilliseconds = 0) => StaThread.Run(() =>
    {
        var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
        settings.Set(new AlertSettings { GlowStopFadeMilliseconds = stopFadeMilliseconds });
        var flash = new FlashService(settings, () => OffScreen, Dispatcher.CurrentDispatcher);
        try
        {
            test(flash);
        }
        finally
        {
            foreach (var id in new[] { "a", "b" })
            {
                flash.Cancel(id);
            }
            flash.CancelBorder();
            Pump(() => true);
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        }
    });

    /// <summary>Runs the dispatcher until <paramref name="done"/> (and at least what is queued now), or 10 s.</summary>
    private static void Pump(Func<bool> done)
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        do
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        while (!done() && DateTime.UtcNow < until);
    }

    [Fact]
    public void A_lasting_glow_keeps_its_window_as_its_strength_changes() => StaThread.Run(() =>
    {
        var flash = new FlashService(new InMemorySettingsSection(), () => OffScreen, Dispatcher.CurrentDispatcher);
        var cell = new ClientRect(10, 10, 40, 40);
        var gold = new AlertColor(255, 200, 0);

        flash.Sustain("a", cell, gold, GlowStyle.SoftGlow, 0.3);
        Pump(() => flash.Holdings.Followers == 1);
        flash.Sustain("a", cell, gold, GlowStyle.SoftGlow, 0.6);
        var later = DateTime.UtcNow + TimeSpan.FromMilliseconds(300);
        Pump(() => DateTime.UtcNow > later);
        Assert.Equal(1, flash.Holdings.Followers);

        flash.EndSustained("a");
        Pump(() => flash.Holdings.Followers == 0);
        Assert.Equal(0, flash.Holdings.Followers);
    });

    [Fact]
    public void Glows_that_ran_out_are_not_held_on_to() => With(flash =>
    {
        for (var i = 0; i < 10; i++)
        {
            flash.Flash(Cell(i), Color, null, $"skill-{i}", Short);
            flash.FlashLayered(Cell(i), Color, null, $"skill-{i}", Short);
            flash.FlashBorder(Color, 0.5, Short, new ScreenGlowLook(Layer: true));
        }

        Pump(() => flash.Holdings == default);

        Assert.Equal(default, flash.Holdings);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    public void Glows_that_are_stopped_are_not_held_on_to(int fadeMilliseconds) => With(flash =>
    {
        flash.Flash(Cell(0), Color, null, "a", Long);
        flash.FlashLayered(Cell(0), Color, null, "a", Long);
        flash.FlashBorder(Color, 0.5, Long);
        Pump(() => true);

        flash.Cancel("a");
        flash.CancelBorder();
        Pump(() => flash.Holdings == default);

        Assert.Equal(default, flash.Holdings);
    }, fadeMilliseconds);

    [Fact]
    public void Glows_that_are_replaced_are_not_held_on_to() => With(flash =>
    {
        flash.Flash(Cell(0), Color, null, "a", Long);
        flash.Flash(Cell(0), Color, null, "b", Long); // another skill takes the box
        flash.FlashBorder(Color, 0.5, Long);
        flash.FlashBorder(Color, 0.5, Long);
        Pump(() => true);

        Assert.Equal(new FlashHoldings(Glows: 1, Tagged: 1, LayeredSkills: 0, LayeredGlows: 0, ScreenGlows: 1, Followers: 2), flash.Holdings);
    });

    [Fact]
    public void Stopping_a_skill_ends_its_layered_glow_after_the_one_under_it_ran_out() => With(flash =>
    {
        flash.Flash(Cell(0), Color, null, "a", Short);
        flash.FlashLayered(Cell(0), Color, null, "a", Long);
        Pump(() => flash.Holdings.Glows == 0);
        Assert.Equal((0, 1), (flash.Holdings.Glows, flash.Holdings.LayeredGlows));

        flash.Cancel("a");
        Pump(() => true);

        Assert.Equal(default, flash.Holdings);
    });
}
