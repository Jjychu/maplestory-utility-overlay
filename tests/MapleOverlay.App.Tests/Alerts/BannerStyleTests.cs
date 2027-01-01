using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class BannerStyleTests
{
    public static TheoryData<BannerStyle> Styles => new(Enum.GetValues<BannerStyle>().Except([BannerStyle.Classic]));

    private static readonly TemplateImageData Icon = FakeTemplateImages.Solid(32, 32, 10, 120, 230);

    [Fact]
    public void Each_banner_keeps_a_style_of_its_own_and_none_is_saved_until_picked()
    {
        Assert.DoesNotContain("style", JsonSerializer.Serialize(new BannerSourceSettings()), StringComparison.OrdinalIgnoreCase);
        var settings = new AlertSettings { BannerStyle = BannerStyle.Ribbon, SummonBanner = new() { Style = BannerStyle.ColorHaze, Color = "#00FF00" } };
        var read = JsonSerializer.Deserialize<AlertSettings>(JsonSerializer.Serialize(settings))!;

        Assert.Equal(new BannerLook(BannerStyle.Ribbon), BannerLook.Of(read, BannerKind.Skill));
        Assert.Equal(new BannerLook(BannerStyle.ColorHaze, "#00FF00"), BannerLook.Of(read, BannerKind.Summon));
        Assert.Equal(BannerStyle.ColorHaze, read.SummonBanner.Copy().Style);
        foreach (var other in new[] { BannerKind.Burst, BannerKind.BossBind, BannerKind.Fight, BannerKind.Character })
        {
            Assert.Equal(BannerStyle.Classic, BannerLook.Of(read, other).Style);
        }
        Assert.Equal(BannerStyle.Classic, JsonSerializer.Deserialize<AlertSettings>("""{"BannerStyle":"NoSuchStyle"}""")!.BannerStyle);
    }

    [Fact]
    public void Every_style_can_be_picked() =>
        Assert.Equal(Enum.GetValues<BannerStyle>(), BannerLooks.Choices.Select(c => c.Key));

    [Theory]
    [MemberData(nameof(Styles))]
    public void A_banner_is_as_tall_as_the_metrics_say_and_long_text_wraps_inside_the_widest_one(BannerStyle style)
    {
        StaThread.Run(() =>
        {
            var metrics = BannerMetrics.For(1080);
            Size Of(string text, TemplateImageData? icon)
            {
                var banner = BannerService.BuildBanner(text, icon, metrics, 1.25, 1, out _, out _, look: new(style));
                Lay(banner);
                return new Size(banner.DesiredSize.Width * 1.25, banner.DesiredSize.Height * 1.25);
            }

            var rise = style == BannerStyle.CrestRibbon ? BannerLooks.CrestRise * metrics.Height : 0;
            Assert.Equal(metrics.Height + rise, Of("Available", Icon).Height, 3);
            Assert.Equal(metrics.Height, Of("Available", null).Height, 3); // no icon, no room for one
            var wide = Of(string.Join(' ', Enumerable.Repeat("a long banner text", 8)), Icon);
            Assert.True(wide.Width <= metrics.MaxWidth + 0.01 && wide.Height > metrics.Height + rise, $"{wide}");
        });
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void The_placeholder_is_the_size_edit_layout_places_with_its_text_on_one_line(BannerStyle style)
    {
        StaThread.Run(() =>
        {
            var metrics = BannerMetrics.For(720);
            var preview = BannerService.BuildPreview(metrics, 1, "Boss bind ending in 3s", new(style));
            Lay(preview);
            Assert.Equal(new Size(metrics.MinWidth, metrics.Height), preview.DesiredSize);
            Assert.True(Find<OutlinedText>(preview)!.OneLine);
        });
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void The_counter_is_level_with_the_band(BannerStyle style)
    {
        StaThread.Run(() =>
        {
            var metrics = BannerMetrics.For(1080);
            BannerService.BuildBanner("Available", Icon, metrics, 1, 2, out var counter, out var solid, look: new(style));
            Assert.Equal(solid.Top, Canvas.GetTop(counter!));
            Assert.Equal(style == BannerStyle.CrestRibbon ? BannerLooks.CrestRise * metrics.Height : 0, solid.Top, 6);
        });
    }

    [Theory]
    [InlineData(nameof(BannerKind.Skill))]
    [InlineData(nameof(BannerKind.Fight))]
    public void The_card_saves_the_style_keeps_the_colour_and_resets(string source)
    {
        var kind = Enum.Parse<BannerKind>(source);
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var before = settings.Get<AlertSettings>();
            before.BannerColor = "#FF0000";
            before.FightBanner = new() { Color = "#FF0000" };
            settings.Set(before);
            var card = new BannerSettingsCard(settings, new FakeAlertServices(), () => { }, kind);
            Assert.Equal(BannerStyle.Classic, card.StyleBox.SelectedValue);

            card.StyleBox.SelectedValue = BannerStyle.Medallion;
            Assert.Equal(new BannerLook(BannerStyle.Medallion, "#FF0000"), BannerLook.Of(settings.Get<AlertSettings>(), kind));
            Assert.Equal(BannerStyle.Classic, BannerLook.Of(settings.Get<AlertSettings>(), BannerKind.Summon).Style);

            card.Reset.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(default, BannerLook.Of(settings.Get<AlertSettings>(), kind));
            Assert.Equal(BannerStyle.Classic, card.StyleBox.SelectedValue);
        });
    }

    public static TheoryData<BannerStyle> AllStyles => new(Enum.GetValues<BannerStyle>());

    [Theory]
    [MemberData(nameof(AllStyles))]
    public void Without_its_entry_animation_a_banner_and_its_counter_are_there_at_once(BannerStyle style)
    {
        StaThread.Run(() =>
        {
            var metrics = BannerMetrics.For(1080);
            (FrameworkElement Banner, FrameworkElement Counter) Of(bool skip)
            {
                var banner = BannerService.BuildBanner("Available", Icon, metrics, 1, 2, out var counter, out _, look: new(style, SkipEntry: skip));
                return (banner, counter!);
            }

            var (animated, animatedCounter) = Of(skip: false);
            Assert.True(AlertAnimations.AnyAnimated(((Grid)animated).Children[0]));
            Assert.True(AlertAnimations.AnyAnimated(animatedCounter));

            var (still, _) = Of(skip: true); // the counter is inside it
            Assert.False(AlertAnimations.AnyAnimated(still));
            Assert.All(Everything(still), e => Assert.Equal(1, e.Opacity));
            Assert.False(AlertAnimations.AnyAnimated(BannerService.BuildPreview(metrics, look: new(style, SkipEntry: true))));
        });
    }

    [Theory]
    [InlineData(nameof(BannerKind.Skill))]
    [InlineData(nameof(BannerKind.Summon))]
    [InlineData(nameof(BannerKind.Burst))]
    [InlineData(nameof(BannerKind.BossBind))]
    [InlineData(nameof(BannerKind.Fight))]
    public void The_cards_switch_turns_the_entry_animation_off_for_its_own_banner_only(string source)
    {
        var kind = Enum.Parse<BannerKind>(source);
        StaThread.Run(() =>
        {
            Assert.DoesNotContain("SkipEntry", JsonSerializer.Serialize(new AlertSettings()), StringComparison.OrdinalIgnoreCase);
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            BannerSettingsCard Card() => new(settings, new FakeAlertServices(), () => { }, kind);
            var card = Card();
            Assert.True(card.EntryAnimation.IsChecked);

            card.EntryAnimation.IsChecked = false;
            var read = JsonSerializer.Deserialize<AlertSettings>(JsonSerializer.Serialize(settings.Get<AlertSettings>()))!;
            foreach (var each in Enum.GetValues<BannerKind>())
            {
                Assert.Equal(each == kind, BannerLook.Of(read, each).SkipEntry);
            }
            Assert.False(Card().EntryAnimation.IsChecked);

            card.Reset.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(card.EntryAnimation.IsChecked);
            Assert.False(BannerLook.Of(settings.Get<AlertSettings>(), kind).SkipEntry);
        });
    }

    private static IEnumerable<UIElement> Everything(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<UIElement>().SelectMany(Everything).Concat(root is UIElement e ? [e] : []);

    /// <summary>
    /// Opt-in: with MAPLEOVERLAY_RENDER_DIR set to a folder, draws every style over the 1440p boss fight screenshot there
    /// (its own colour, a picked one with a counter, a long text, one that stays, and the edit layout placeholder).
    /// </summary>
    [Fact]
    public void Pictures()
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        StaThread.Run(() =>
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "MapleOverlay.sln")))
            {
                root = root.Parent!;
            }
            var game = new BitmapImage(new Uri(Path.Combine(root.FullName, "tests/fixtures/screenshots/09_1440p_boss-bar_buff-timers.png")));
            TemplateImageData Cell(int x, int y)
            {
                var cell = new FormatConvertedBitmap(new CroppedBitmap(game, new Int32Rect(x, y, 60, 60)), PixelFormats.Bgra32, null, 0);
                var pixels = new byte[60 * 60 * 4];
                cell.CopyPixels(pixels, 240, 0);
                return new TemplateImageData(60, 60, pixels);
            }
            var metrics = BannerMetrics.For(1440);
            foreach (var style in Enum.GetValues<BannerStyle>())
            {
                var scene = new Canvas { Width = 1700, Height = 480, Background = new ImageBrush(new CroppedBitmap(game, new Int32Rect(430, 300, 1700, 480))) };
                void Put(double x, double y, string text, TemplateImageData? icon, int count = 1, bool urgent = false, string? color = null)
                {
                    var banner = BannerService.BuildBanner(text, icon, metrics, 1, count, out var counter, out var solid, urgent, new(style, color));
                    scene.Children.Add(banner);
                    Lay(banner);
                    Canvas.SetLeft(banner, x - banner.DesiredSize.Width / 2);
                    Canvas.SetTop(banner, y - banner.DesiredSize.Height / 2);
                    if (counter is not null)
                    {
                        counter.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Canvas.SetLeft(counter, solid.Left - metrics.Gap - counter.DesiredSize.Width);
                    }
                }
                Put(425, 90, "Available", Cell(1912, 1282));
                Put(1310, 90, "Available", Cell(2192, 1282), count: 2, color: "#B884FF");
                Put(425, 240, "Boss bind ending in 3s", Cell(2052, 1352));
                Put(1310, 240, "Start Battle Analysis again", null, urgent: true);
                var preview = BannerService.BuildPreview(metrics, 1, look: new(style));
                Canvas.SetLeft(preview, 236);
                Canvas.SetTop(preview, 350);
                scene.Children.Add(preview);
                Save(scene, Path.Combine(folder, $"banner-{(int)style}-{style}.png"));
            }

            _ = Application.Current; // the theme's address needs it (see Gotchas in decisions.md)
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            settings.Set(new AlertSettings { BannerStyle = BannerStyle.Ribbon });
            var host = new Grid { Width = 640, UseLayoutRounding = true };
            host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
            host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
            host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
            host.Children.Add(new BannerSettingsCard(settings, new FakeAlertServices(), () => { }) { IsExpanded = true });
            Save(host, Path.Combine(folder, "banner-card.png"));
        });
    }

    private static void Save(FrameworkElement element, string path)
    {
        Lay(element);
        Settle(element);
        Lay(element);
        var picture = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(element);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }

    // The entrances don't run outside a window: show their end.
    private static void Settle(DependencyObject root)
    {
        if (root is UIElement element)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.RenderTransform = Transform.Identity;
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            Settle(VisualTreeHelper.GetChild(root, i));
        }
    }

    private static void Lay(FrameworkElement element)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
    }

    private static T? Find<T>(DependencyObject root)
        where T : DependencyObject =>
        root as T ?? Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => Find<T>(VisualTreeHelper.GetChild(root, i)))
            .FirstOrDefault(found => found is not null);
}
