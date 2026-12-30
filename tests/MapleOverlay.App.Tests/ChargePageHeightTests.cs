using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.Charges;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class ChargePageHeightTests
{
    [Fact]
    public void The_page_is_as_tall_on_either_tab_and_for_either_kind_of_skill() => StaThread.Run(() =>
    {
        var module = new ChargeTrackerModule();
        module.Initialize(new Context());
        module.Start();
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        var buff = module.AddBuff()!;
        var view = new ChargeSettingsView(module, new Context());
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });

        var heights = new List<double>();
        foreach (var picked in new[] { skill, buff })
        {
            All<Button>(view).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == picked.Name)
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            foreach (var tab in new[] { "Glow", "Alerts" })
            {
                All<RadioButton>(view).Single(r => Equals(r.Content, tab)).IsChecked = true;
                host.Measure(new Size(700, double.PositiveInfinity));
                host.Arrange(new Rect(host.DesiredSize));
                host.UpdateLayout();
                heights.Add(view.DesiredSize.Height);
                if (tab == "Alerts" && picked == skill && Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
                {
                    host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
                    host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
                    host.UpdateLayout();
                    var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(host.ActualWidth * 2), (int)(host.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
                    picture.Render(host);
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
                    System.IO.Directory.CreateDirectory(folder);
                    using var file = System.IO.File.Create(System.IO.Path.Combine(folder, "charge-tracker-page.png"));
                    png.Save(file);
                }
            }
        }

        var on = All<CheckBox>(view).Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "On");
        Assert.Null(on.Content);
        Assert.True(heights[0] > 200);
        Assert.All(heights, h => Assert.Equal(heights[0], h));
    });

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
