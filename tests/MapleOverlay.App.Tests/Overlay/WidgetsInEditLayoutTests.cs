using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.Charges;
using MapleOverlay.Features.Fatal;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Overlay;

/// <summary>The real widgets in the real overlay window, set to boss fights only, with no fight and nothing detected.</summary>
public class WidgetsInEditLayoutTests
{
    private const int Width = 1280, Height = 720;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hidden_widgets_have_their_size_in_edit_layout_and_resize_live(bool calibrated) => StaThread.Run(() =>
    {
        var images = new FakeTemplateImages();
        var picture = FakeTemplateImages.Solid(32, 32, 40, 90, 200);
        if (calibrated)
        {
            images.Set(FatalModule.FatalIconId, picture);
        }
        var settings = new Dictionary<string, InMemorySettingsSection>();
        var fatal = new FatalModule(new FatalSettings(), () => new NoTicker());
        var charges = new ChargeTrackerModule();
        var registry = new ModuleRegistry();
        registry.Register(fatal);
        registry.Register(charges);
        var bus = new EventBus(new ManualUiDispatcher());
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        var window = new OverlayWindow();
        using var overlay = new OverlayController(
            registry,
            m => new ModuleContext(bus, new FakeClock(), settings[m.Id] = new InMemorySettingsSection(), new FakeAlertServices(), images),
            new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)), layout,
            new StubGameWindowTracker(GameWindowState.NotFound), window);
        overlay.Start();
        fatal.Settings.DisplayMode = FatalDisplayMode.BossFightsOnly;
        var skill = charges.AddQuickslotSkill(new QuickslotSlot(0, 0), calibrated ? picture : null)!;
        charges.SetBossFightsOnly(skill, true);
        var hosts = new[] { window.HostFor(fatal.Id)!, window.HostFor($"{charges.Id}.{skill.Id}")! };
        hosts[0].Position = new PixelPoint(300, 200);
        hosts[1].Position = new PixelPoint(600, 200);
        Render(window, null);
        Assert.All(hosts, h => Assert.Equal(0, h.ActualWidth));

        overlay.SetEditLayout(true);
        Render(window, $"edit-layout-{(calibrated ? "calibrated" : "placeholder")}");
        Assert.All(hosts, h => Assert.True(h.ActualWidth >= 32 && h.Grip.Visibility == Visibility.Visible));

        Assert.All(hosts, h =>
        {
            var tag = h.LabelBounds;
            Assert.True(tag.Bottom <= 0 && tag.Height > 0, $"The name tag covers the widget: {tag}");
            Assert.Equal(0, tag.Left);
        });

        var before = hosts.Select(h => h.ActualWidth).ToList();
        foreach (var host in hosts)
        {
            host.Scale = 2; // what dragging the grip sets
        }
        Render(window, $"edit-layout-{(calibrated ? "calibrated" : "placeholder")}-resized");
        Assert.Equal(before.Select(w => w * 2), hosts.Select(h => h.ActualWidth));

        hosts[0].Position = new PixelPoint(300, 0);
        window.MoveWidget(fatal.Id, hosts[0].Position);
        Render(window, null);
        Assert.True(hosts[0].LabelBounds.Top >= hosts[0].ActualHeight); // no room above: below instead

        overlay.SetEditLayout(false);
        Render(window, null);
        Assert.All(hosts, h => Assert.Equal(0, h.ActualWidth));
        window.Close();
    });

    /// <summary>Lays the overlay out; with MAPLEOVERLAY_RENDER_DIR set, also saves it as a picture there.</summary>
    private static void Render(OverlayWindow window, string? name)
    {
        var root = (FrameworkElement)window.Content;
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        if (name is null || Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        var picture = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using var file = File.Create(Path.Combine(folder, $"{name}.png"));
        png.Save(file);
    }

    private sealed class NoTicker : ICountdownTicker, IDisposable
    {
        public IDisposable Start(Action onTick) => this;

        public void Dispose()
        {
        }
    }
}
