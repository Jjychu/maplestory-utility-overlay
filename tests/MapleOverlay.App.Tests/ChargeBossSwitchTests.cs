using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.Charges;
using MapleOverlay.Features.Common;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The Charge Tracker's "Only in Boss Fights" is on the tabs' line, outside both, as it holds the count back too.</summary>
public class ChargeBossSwitchTests
{
    [Theory]
    [InlineData(500)] // a little less than the page area at the window's smallest
    [InlineData(760)]
    public void The_switch_shows_right_of_the_tabs_on_both_clear_of_the_glow_preview(double width) => StaThread.Run(() =>
    {
        var context = new Context();
        var module = new ChargeTrackerModule();
        module.Initialize(context);
        module.Start();
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        var view = new ChargeSettingsView(module, context);
        var host = new Grid { Width = width, Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
        host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
        var window = new Window
        {
            Content = host, SizeToContent = SizeToContent.WidthAndHeight, Left = -3000, Top = 0,
            WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show(); // the glow preview is placed only by what is on screen
        try
        {
            foreach (var tab in new[] { "Glow", "Alerts" })
            {
                var radio = All<RadioButton>(view).Single(r => Equals(r.Content, tab));
                radio.IsChecked = true;
                host.UpdateLayout();
                var boss = All<CheckBox>(view).Single(c => AutomationProperties.GetName(c) == "Only in Boss Fights");
                Assert.True(boss.IsVisible);
                var box = Bounds(boss, host);
                var other = Bounds(All<RadioButton>(view).Single(r => Equals(r.Content, "Glow")), host);
                Assert.True(box.Right <= width && box.Left > other.Right);
                Assert.InRange(box.Top + (box.Height / 2), other.Top, other.Bottom);
                if (tab == "Glow")
                {
                    var preview = All<GlowPreview>(view).Single();
                    Assert.True(preview.IsVisible);
                    var label = Bounds(All<SettingRow>(view).Single(r => r.Label == "Only in Boss Fights"), host);
                    // The glow's visible part: 36 to 90 of the preview's 120.
                    var glow = preview.TransformToAncestor(host).TransformBounds(new Rect(30, 0, 66, 90));
                    Assert.False(glow.IntersectsWith(label), $"glow {glow}, switch and words {label}");
                }
                Save(host, $"charge-boss-switch-{tab.ToLowerInvariant()}-{width:0}.png");
            }

            var on = All<CheckBox>(view).Single(c => AutomationProperties.GetName(c) == "Only in Boss Fights");
            on.IsChecked = true;
            on.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(skill.BossFightsOnly);
        }
        finally
        {
            window.Close();
        }
    });

    private static Rect Bounds(FrameworkElement element, Visual within) =>
        element.TransformToAncestor(within).TransformBounds(new Rect(element.RenderSize));

    private static void Save(FrameworkElement host, string name)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        var picture = new RenderTargetBitmap((int)(host.ActualWidth * 2), (int)(host.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        picture.Render(host);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        System.IO.Directory.CreateDirectory(folder);
        using var file = System.IO.File.Create(System.IO.Path.Combine(folder, name));
        png.Save(file);
    }

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    private sealed class Context : IModuleContext
    {
        public IEventSubscriber Events { get; } = new EventBus(new ManualUiDispatcher());

        public IClock Clock { get; } = new FakeClock();

        public ISettingsSection Settings { get; } = new InMemorySettingsSection();

        public IAlertServices Alerts { get; } = new Previews();

        public ITemplateImages TemplateImages { get; } = new FakeTemplateImages();
    }

    private sealed class Previews : IAlertServices
    {
        private readonly FakeAlertServices _fake = new();
        public IBannerService Banner => _fake.Banner;
        public IFlashService Flash => _fake.Flash;
        public ISoundService Sound => _fake.Sound;
        public object? CreateSoundOptions(ISoundChoice choice, string name) => new SoundOptionsView(choice, Sound, name);
        public object? CreateColorOptions(IGlowColorChoice choice, IRecentColors recent, IReadOnlyList<string>? presets = null, IIconSource? icon = null) =>
            new ColorOptionsView(choice, recent, presets, icon);
        public object? CreateGlowPreview(IGlowPreviewChoice choice) => new GlowPreview(choice);
    }
}
