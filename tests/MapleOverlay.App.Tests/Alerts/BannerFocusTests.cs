using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>Banners go away when the game loses focus, like the glows; the overlay hides without a window animation.</summary>
public class BannerFocusTests
{
    private sealed class FakeFocus : IGameFocus
    {
        public bool IsGameFocused { get; private set; } = true;

        public event EventHandler<bool>? GameFocusChanged;

        public void Set(bool focused)
        {
            IsGameFocused = focused;
            GameFocusChanged?.Invoke(this, focused);
        }
    }

    [Fact]
    public void The_trigger_fires_on_each_focus_loss_only_and_never_without_a_focus_source()
    {
        var focus = new FakeFocus();
        var lost = 0;
        using (new FocusLossTrigger(focus, () => lost++))
        {
            focus.Set(false);
            focus.Set(true);
            focus.Set(false);
        }
        focus.Set(true);
        focus.Set(false); // disposed: no longer listening

        Assert.Equal(2, lost);
        using var none = new FocusLossTrigger(null, () => lost++);
        Assert.Equal(2, lost);
    }

    [Fact]
    public void Banners_showing_when_the_game_loses_focus_go_but_one_raised_while_unfocused_stays()
    {
        StaThread.Run(() =>
        {
            var focus = new FakeFocus();
            var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
            var position = new BannerPosition(alerts, new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey)));
            var service = new BannerService(alerts, () => new PixelRect(0, 0, 1280, 720), Dispatcher.CurrentDispatcher, position, focus);
            try
            {
                service.ShowNow("Available", null, "skill-a");
                service.ShowNow("Available", null, "skill-b");
                Assert.Equal(2, service.Count);

                focus.Set(false);
                Assert.Equal(0, service.Count); // both fading away quickly

                service.ShowNow("Available", null, "skill-c"); // ready while tabbed out: still alerts
                Assert.Equal(1, service.Count);

                focus.Set(true);
                Assert.Equal(1, service.Count); // regaining focus doesn't clear anything
            }
            finally
            {
                service.Dispose();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
    }

    [Fact]
    public void A_quick_fade_like_a_stopped_glow()
    {
        Assert.Equal(FlashService.CancelFade, BannerService.FocusLossFadeTime);
        Assert.True(BannerService.FocusLossFadeTime < BannerService.FadeOutTime);
    }

    [Fact]
    public void The_overlay_window_asks_for_no_show_hide_animation()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();
            window.EnsureHandle();
            Assert.True(window.TransitionsDisabled);
            window.Close();
        });
    }
}
