using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.Charges;
using MapleOverlay.Features.Common;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The Charge Tracker's numbers: a slider with its box, except the counts, which are typed.</summary>
public class ChargeSliderTests
{
    [Theory]
    [InlineData("Digit size", 45, 20, 80)]
    [InlineData("Opacity at first", 30, 1, 100)]
    [InlineData("Opacity at full", 100, 1, 100)]
    public void The_slider_and_the_box_move_together_and_save_within_the_limits(string name, int start, int min, int max) => StaThread.Run(() =>
    {
        var (module, view) = Page();
        var (slider, box) = Pair(view, name);
        int Saved() => name switch
        {
            "Digit size" => module.DigitSizePercent,
            "Opacity at first" => module.Skills[0].Alert.FromPercent,
            _ => module.Skills[0].Alert.ToPercent,
        };
        Assert.Equal((min, max, 1, start), (slider.Minimum, slider.Maximum, slider.TickFrequency, slider.Value));
        Assert.Equal($"{start}%", box.Text);

        slider.Value = 60;
        Assert.Equal("60%", box.Text);
        Assert.Equal(60, Saved());

        box.Type("0");
        Assert.Equal(min, slider.Value);
        Assert.Equal(min, Saved());

        box.Type("999");
        Assert.Equal(max, slider.Value);
        Assert.Equal(max, Saved());
    });

    [Fact]
    public void The_digit_size_reset_goes_back_to_the_default() => StaThread.Run(() =>
    {
        var (module, view) = Page();
        var (slider, _) = Pair(view, "Digit size");
        slider.Value = 70;

        All<Button>(view).Single(b => Equals(b.Content, "Reset")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal(ChargeSharedSettings.DefaultDigitSizePercent, slider.Value);
        Assert.Equal(ChargeSharedSettings.DefaultDigitSizePercent, module.DigitSizePercent);
    });

    [Fact]
    public void The_first_opacity_is_off_with_the_build_up() => StaThread.Run(() =>
    {
        var (_, view) = Page();
        var (slider, box) = Pair(view, "Opacity at first");
        Assert.False(slider.IsEnabled || box.IsEnabled);
        Assert.True(Pair(view, "Opacity at full").Slider.IsEnabled);

        var buildUp = All<CheckBox>(view).Single(c => AutomationProperties.GetName(c) == "Build up");
        buildUp.IsChecked = true;
        buildUp.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.True(slider.IsEnabled && box.IsEnabled);
    });

    [Theory]
    [InlineData("Alerts")]
    [InlineData("Glow")]
    [InlineData("Icon and number")]
    public void The_page_fits_the_narrowest_window(string part) => StaThread.Run(() =>
    {
        const double width = 500; // a little less than the page area at the window's MinWidth of 810
        var (_, view) = Page();
        if (part == "Icon and number")
        {
            All<Button>(view).Single(b => Equals(b.Content, part)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        else
        {
            All<RadioButton>(view).Single(r => Equals(r.Content, part)).IsChecked = true;
        }
        view.Measure(new Size(width, double.PositiveInfinity));
        view.Arrange(new Rect(0, 0, width, view.DesiredSize.Height));
        view.UpdateLayout();

        var shown = All<SliderBox>(view).Where(s => s.IsVisible || s.ActualWidth > 0).ToList();
        foreach (var pair in shown)
        {
            // A row too narrow for its label, slider and box is cut off at the row, not moved past it.
            var row = (FrameworkElement)VisualTreeHelper.GetParent(pair);
            var right = pair.TranslatePoint(new Point(pair.ActualWidth, 0), row).X;
            Assert.True(right <= row.ActualWidth + 0.5, $"{pair.Box!.Label} ends at {right:0} of {row.ActualWidth:0}");
            Assert.True(pair.Children.OfType<Slider>().Single().ActualWidth >= 50, $"{pair.Box.Label}'s slider is too short");
            Assert.True(row.TranslatePoint(new Point(row.ActualWidth, 0), view).X <= width);
        }
        Assert.Equal(part switch { "Alerts" => 0, "Glow" => 3, _ => 1 }, shown.Count(s => IsShown(s, view)));
    });

    private static bool IsShown(DependencyObject element, DependencyObject page)
    {
        for (var e = element; e is not null && e != page; e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }
        return true;
    }

    private static (ChargeTrackerModule Module, ChargeSettingsView View) Page()
    {
        var context = new Context();
        var module = new ChargeTrackerModule();
        module.Initialize(context);
        module.Start();
        module.AddQuickslotSkill(new QuickslotSlot(0, 0), null);
        return (module, new ChargeSettingsView(module, context));
    }

    private static (Slider Slider, NumberBox Box) Pair(DependencyObject view, string name)
    {
        var pair = All<SliderBox>(view).Single(s => AutomationProperties.GetName(s.Box!) == name);
        return (pair.Children.OfType<Slider>().Single(), pair.Box!);
    }

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    private sealed class Context : IModuleContext
    {
        public IEventSubscriber Events { get; } = new EventBus(new ManualUiDispatcher());

        public IClock Clock { get; } = new FakeClock();

        public ISettingsSection Settings { get; } = new InMemorySettingsSection();

        public IAlertServices Alerts { get; } = new FakeAlertServices();

        public ITemplateImages TemplateImages { get; } = new FakeTemplateImages();
    }
}
