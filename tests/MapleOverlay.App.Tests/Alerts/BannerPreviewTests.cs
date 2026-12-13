using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MapleOverlay.App.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

public class BannerPreviewTests
{
    [Theory]
    [InlineData(720, "Summon ending")]
    [InlineData(1440, "Summon ending")]
    [InlineData(720, "Available")]
    public void The_placeholder_text_fits_on_one_line_inside_the_banner(int clientHeight, string text)
    {
        StaThread.Run(() =>
        {
            var metrics = BannerMetrics.For(clientHeight);
            var preview = BannerService.BuildPreview(metrics, 1, text);
            preview.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            preview.Arrange(new Rect(preview.DesiredSize));
            preview.UpdateLayout();

            var label = Find<TextBlock>(preview)!;
            var shown = label.TransformToAncestor(preview).TransformBounds(new Rect(label.RenderSize));
            Assert.Equal(TextWrapping.NoWrap, label.TextWrapping);
            Assert.True(shown.Top >= 0 && shown.Bottom <= metrics.Height, $"text {shown} in {metrics.Height} high");
            Assert.True(shown.Left >= 0 && shown.Right <= metrics.MinWidth, $"text {shown} in {metrics.MinWidth} wide");
        });
    }

    private static T? Find<T>(DependencyObject root)
        where T : DependencyObject =>
        root as T ?? Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => Find<T>(VisualTreeHelper.GetChild(root, i)))
            .FirstOrDefault(found => found is not null);
}
