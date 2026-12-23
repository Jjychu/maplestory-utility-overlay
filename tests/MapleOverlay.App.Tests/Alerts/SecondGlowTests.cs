using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

public class SecondGlowTests
{
    private static readonly TimeSpan Two = TimeSpan.FromSeconds(2);

    private static ScreenGlowOptions Second(ScreenGlowPattern pattern, int milliseconds = 3000) =>
        new() { Enabled = true, Pattern = pattern, Milliseconds = milliseconds };

    [Fact]
    public void A_frame_and_an_effect_combine_and_the_effect_loses_its_tint()
    {
        var look = ScreenGlowLimits.Combine(new ScreenGlowLook(ScreenGlowPattern.Edges, Hold: true), 2000, Two, Second(ScreenGlowPattern.Rain));

        Assert.False(look.Bare);
        Assert.True(look.Second!.Look.Bare);
        Assert.True(look.Second.Look.Hold);
        Assert.Equal(TimeSpan.FromSeconds(3), look.Second.Length);
    }

    [Theory]
    [InlineData(ScreenGlowPattern.Vignette)]
    [InlineData(ScreenGlowPattern.CinemaBars)]
    public void Two_of_a_kind_do_not_combine(ScreenGlowPattern second) =>
        Assert.Null(ScreenGlowLimits.Combine(new ScreenGlowLook(ScreenGlowPattern.Edges), 2000, Two, Second(second)).Second);

    [Fact]
    public void A_switched_off_second_layer_is_left_out()
    {
        var second = Second(ScreenGlowPattern.Rain);
        second.Enabled = false;

        Assert.Null(ScreenGlowLimits.Combine(new ScreenGlowLook(), 2000, Two, second).Second);
    }

    [Fact]
    public void The_second_layer_is_saved_and_copied()
    {
        var options = Second(ScreenGlowPattern.Fireflies);

        var loaded = JsonSerializer.Deserialize<ScreenGlowOptions>(JsonSerializer.Serialize(options))!;

        Assert.Equal(options.Signature(), loaded.Signature());
        Assert.Equal(options.Signature(), options.Clone().Signature());
    }

    [Fact]
    public void An_effect_shown_bare_has_no_tint_of_its_own()
    {
        StaThread.Run(() => Assert.Equal(
            ScreenBorder.Build(AlertColor.DefaultGlow, ScreenGlowPattern.Rain).Children.Count - 1,
            ScreenBorder.Build(AlertColor.DefaultGlow, ScreenGlowPattern.Rain, bare: true).Children.Count));
    }

    [Theory]
    [InlineData(ScreenGlowPattern.Rain)]
    [InlineData(ScreenGlowPattern.Fireflies)]
    [InlineData(ScreenGlowPattern.CinemaBars)]
    public void A_pattern_built_at_another_speed_still_moves(ScreenGlowPattern pattern)
    {
        StaThread.Run(() =>
        {
            var root = ScreenBorder.Build(AlertColor.DefaultGlow, pattern, speed: 2);
            root.Measure(new System.Windows.Size(640, 360));
            root.Arrange(new Rect(0, 0, 640, 360));
            root.UpdateLayout();

            Assert.True(AlertAnimations.AnyAnimated(root));
        });
    }

    [Fact]
    public void The_second_box_offers_the_other_kind_of_pattern()
    {
        StaThread.Run(() =>
        {
            var choice = new ScreenGlowOptions { Pattern = ScreenGlowPattern.Rain };
            var second = new ScreenGlowOptions();
            var view = new ScreenGlowOptionsView(second, new Recent(), () => choice.Pattern, choice);
            var box = view.Children.OfType<DockPanel>().First().Children.OfType<WrapPanel>().Single().Children.OfType<ComboBox>().Single();

            var offered = box.Items.OfType<ComboBoxItem>().Select(i => i.Tag).OfType<ScreenGlowPattern>().ToList();

            Assert.All(offered, p => Assert.True(ScreenGlowLimits.IsFrame(p)));
            Assert.Equal(6, offered.Count);
            box.SelectedIndex = 1;
            Assert.True(second.Enabled);
            box.SelectedIndex = 0;
            Assert.False(second.Enabled);
        });
    }

    private sealed class Recent : IRecentColors
    {
        public List<string> RecentColors { get; set; } = [];

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }

        public void RememberColor(string color)
        {
        }
    }
}
