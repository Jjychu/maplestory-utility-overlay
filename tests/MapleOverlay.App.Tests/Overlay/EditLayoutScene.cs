using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Tests.Pipeline;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;
using Path = System.IO.Path;

namespace MapleOverlay.App.Tests.Overlay;

/// <summary>
/// The real overlay window in edit-layout mode, never shown, with two banners' placeholders and two widgets on a
/// 1280 x 720 overlay. With MAPLEOVERLAY_RENDER_DIR set, <see cref="Save"/> draws it over a game screenshot.
/// </summary>
internal sealed class EditLayoutScene
{
    public const int Width = 1280, Height = 720;

    public EditLayoutScene()
    {
        Window = new OverlayWindow();
        foreach (var file in new[] { "Theme.xaml" })
        {
            Window.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(
                new Uri($"/MapleOverlay;component/Theme/{file}", UriKind.Relative)));
        }
        Window.WidgetMoved += (_, e) => Moves.Add(e);
        var area = new PixelRect(0, 0, (int)(Width * Window.PixelScale), (int)(Height * Window.PixelScale));
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        AddBanner(new BannerEditItem(new BannerPosition(alerts, layout)), area);
        AddBanner(new BannerEditItem(new BannerPosition(alerts, layout, BannerPosition.SummonLayoutKey, BannerPlacement.BelowCenter, BannerKind.Summon),
            "Summon Banner", "Summon ending"), area);
        AddIcon("fatal", "Fatal", Colors.IndianRed, 520, 250);
        AddIcon("charges.a", "Charges", Colors.MediumPurple, 840, 420);
        Window.SetEditMode(true);
        Layout();
    }

    public OverlayWindow Window { get; }

    public List<WidgetMovedEventArgs> Moves { get; } = [];

    public WidgetHost Fatal => Window.HostFor("fatal")!;

    public WidgetHost Charges => Window.HostFor("charges.a")!;

    public WidgetHost SkillBanner => Window.HostFor(BannerPosition.LayoutKey)!;

    public WidgetHost SummonBanner => Window.HostFor(BannerPosition.SummonLayoutKey)!;

    public static Rect Bounds(WidgetHost host) => new(Canvas.GetLeft(host), Canvas.GetTop(host), host.ActualWidth, host.ActualHeight);

    /// <summary>Lays the window's content out as if it were over a 1280 x 720 game.</summary>
    public void Layout() => Layout(Window);

    public static void Layout(OverlayWindow window)
    {
        var root = (FrameworkElement)window.Content;
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
    }

    public void Save(string name) => Save(Window, name);

    public static void Save(OverlayWindow window, string name)
    {
        Layout(window);
        SaveOverGame((Visual)window.Content, name);
    }

    /// <summary>Draws <paramref name="visual"/> over a game screenshot into MAPLEOVERLAY_RENDER_DIR, if set.</summary>
    public static void SaveOverGame(Visual visual, string name)
    {
        var game = new DrawingVisual();
        using (var dc = game.RenderOpen())
        {
            dc.DrawImage(new BitmapImage(new Uri(RepoFiles.Screenshot("03_720p_boss-bar_buff-timers.png"))), new Rect(0, 0, Width, Height));
        }
        SavePicture(Width, Height, name, game, visual);
    }

    /// <summary>Saves the picture of something already laid out.</summary>
    public static void SavePage(FrameworkElement laidOut, string name, int width, int height) => SavePicture(width, height, name, laidOut);

    /// <summary>Lays a settings page out 760 wide and saves its picture.</summary>
    public static void SavePage(FrameworkElement page, string name)
    {
        page.Measure(new Size(760, double.PositiveInfinity));
        page.Arrange(new Rect(0, 0, 760, page.DesiredSize.Height));
        page.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        page.UpdateLayout();
        SavePicture(760, (int)Math.Ceiling(page.DesiredSize.Height), name, page);
    }

    /// <summary>Waits until banners have faded in and slid to their places.</summary>
    public static void Settle()
    {
        var until = DateTime.UtcNow.AddMilliseconds(400);
        while (DateTime.UtcNow < until)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => Thread.Sleep(10), DispatcherPriority.Background);
        }
    }

    private static void SavePicture(int width, int height, string name, params Visual[] visuals)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        Settle();
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        foreach (var visual in visuals)
        {
            picture.Render(visual);
        }
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using var file = File.Create(Path.Combine(folder, $"{name}.png"));
        png.Save(file);
    }

    private void AddBanner(BannerEditItem item, PixelRect area)
    {
        var (preview, position) = item.CreatePreview(area, Window.PixelScale);
        Window.AddEditItem(item.Id, item.DisplayName, preview, position, item.Scale, item.Resizable);
    }

    private void AddIcon(string id, string name, Color color, int x, int y) =>
        Window.AddWidget(id, name, new Rectangle { Width = 48, Height = 48, Fill = new SolidColorBrush(color) },
            new PixelPoint((int)(x * Window.PixelScale), (int)(y * Window.PixelScale)));
}
