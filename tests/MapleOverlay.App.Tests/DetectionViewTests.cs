using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Settings;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class DetectionViewTests
{
    [Fact]
    public void The_page_names_the_game_settings_that_read_less_well() => StaThread.Run(() =>
    {
        var view = new DetectionView(() => "Detection is on.", new ReadRateSettingsView(new InMemorySettingsSection(ReadRateSettings.SectionKey)));
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        host.Measure(new Size(700, double.PositiveInfinity));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();

        var texts = All<TextBlock>(view).Select(t => t.Text).ToList();
        Assert.Contains(texts, t => t.Contains("Quick Slot and Buff Display Method: \"Default\"", StringComparison.Ordinal));
        Assert.Contains(texts, t => t.Contains("\"Default Ratio\"", StringComparison.Ordinal));

        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
            host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
            host.UpdateLayout();
            var picture = new RenderTargetBitmap((int)(host.ActualWidth * 2), (int)(host.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            picture.Render(host);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            System.IO.Directory.CreateDirectory(folder);
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, "detection-page.png"));
            png.Save(file);
        }
    });

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));
}
