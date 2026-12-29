using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The colour controls' swatch and pop-up button in the icon's colour.</summary>
public class IconColorSwatchTests
{
    [Fact]
    public void Clicking_it_picks_the_icons_colour() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var skill = settings.AddSkill("One")!;
        skill.Icon = SkillIcon.From(FakeTemplateImages.Solid(4, 4, b: 120, g: 80, r: 40));
        var swatch = IconSwatch(new ColorOptionsView(skill, settings, icon: skill))!;

        swatch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal("#4DA6FF", skill.GlowColor);
    });

    [Fact]
    public void It_is_only_there_with_an_icon_and_follows_a_new_one() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var skill = settings.AddSkill("One")!;
        var view = new ColorOptionsView(skill, settings, icon: skill);
        Assert.Null(IconSwatch(view));

        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        skill.Icon = SkillIcon.From(FakeTemplateImages.Solid(4, 4, 120, 80, 40));
        Assert.Equal("#4DA6FF", IconSwatch(view)?.Tag);

        skill.Icon = SkillIcon.From(FakeTemplateImages.Solid(4, 4, 0, 0, 90));
        Assert.Equal("#FF0000", IconSwatch(view)?.Tag);

        skill.Icon = null;
        Assert.Null(IconSwatch(view));
    });

    [Theory]
    [InlineData(120, 100, 80, 30)] // a dull brown turns orange
    [InlineData(200, 10, 10, 0)]
    [InlineData(10, 200, 200, 180)]
    public void The_colour_keeps_the_icons_hue_bright_and_strong(byte r, byte g, byte b, double hue)
    {
        var color = IconColor.Of(FakeTemplateImages.Solid(4, 4, b, g, r))!.Value;

        var (h, saturation, value) = ColorPicker.ToHsv(color.R, color.G, color.B);
        Assert.Equal(hue, h, 0.5);
        Assert.True(saturation >= 0.69);
        Assert.Equal(1, value);
    }

    [Fact]
    public void Of_two_colours_it_is_the_more_common_one_not_a_mix()
    {
        // Mostly orange, some cyan, and more white and black than either.
        var color = IconColor.Of(Pixels((255, 140, 0, 3), (0, 255, 255, 2), (255, 255, 255, 6), (0, 0, 0, 6)))!.Value;

        Assert.InRange(ColorPicker.ToHsv(color.R, color.G, color.B).Hue, 30, 36);
    }

    [Fact]
    public void Reds_either_side_of_hue_zero_count_together()
    {
        // Each red alone is rarer than the blue.
        var color = IconColor.Of(Pixels((255, 0, 20, 4), (255, 20, 0, 4), (0, 0, 255, 5)))!.Value;

        Assert.Equal(255, color.R);
        Assert.True(color.B < 100);
    }

    [Fact]
    public void The_games_frame_and_corner_badge_do_not_count()
    {
        var icon = FakeTemplateImages.Solid(32, 32, b: 40, g: 90, r: 160);
        var bytes = icon.Bgra.ToArray();
        for (var at = 0; at < 32 * 32; at++)
        {
            var (x, y) = (at % 32, at / 32);
            if (x < 3 || y < 3 || x > 28 || y > 28 || (x > 20 && y > 20))
            {
                (bytes[at * 4], bytes[at * 4 + 1], bytes[at * 4 + 2]) = (255, 255, 0);
            }
        }

        Assert.Equal(IconColor.Of(icon), IconColor.Of(icon with { Bgra = bytes }));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(0)]
    public void A_grey_icon_gives_white(byte grey) =>
        Assert.Equal("#FFFFFF", IconColor.Of(FakeTemplateImages.Solid(4, 4, grey, grey, grey))?.ToHex());

    private static TemplateImageData Pixels(params (byte R, byte G, byte B, int Count)[] colors)
    {
        // The colours repeat over the whole picture in these shares.
        var run = colors.SelectMany(c => Enumerable.Repeat(new[] { c.B, c.G, c.R, (byte)255 }, c.Count)).ToArray();
        return new TemplateImageData(100, 100, Enumerable.Range(0, 100 * 100).SelectMany(i => run[i % run.Length]).ToArray());
    }

    [Fact]
    public void The_pop_ups_button_picks_it_in_the_picker() => StaThread.Run(() =>
    {
        var picker = new ColorPicker();
        var picked = new List<string>();
        picker.Picked += picked.Add;
        Assert.Null(ColorOptionsView.FromIcon(null, picker));

        ColorOptionsView.FromIcon(FakeTemplateImages.Solid(4, 4, b: 120, g: 80, r: 40), picker)!
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal(["#4DA6FF"], picked);
    });

    [Fact]
    public void Without_a_source_there_is_none() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        Assert.Null(IconSwatch(new ColorOptionsView(settings.AddSkill("One")!, settings)));
    });

    private static Button? IconSwatch(ColorOptionsView view) =>
        view.Children.OfType<Panel>().Single().Children.OfType<Button>()
            .SingleOrDefault(b => b.Visibility == Visibility.Visible && b.ToolTip is string tip && tip.StartsWith("The icon's", StringComparison.Ordinal));
}
