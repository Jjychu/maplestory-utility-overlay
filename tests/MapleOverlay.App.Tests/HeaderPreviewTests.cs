using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Tests;

public class HeaderPreviewTests
{
    // A 600 wide card: its right column starts at (600 - 16) / 2 + 16 = 308.
    [Theory]
    [InlineData(60, 308)]
    [InlineData(280, 273)] // buttons in the way: the preview ends just left of them (starts at 320 - 4 - 90 * 0.8 = 244)
    public void The_preview_spans_the_header_and_the_tabs_and_lines_up_with_the_right_column(double buttons, double ringAt) =>
        StaThread.Run(() =>
        {
            var button = new Border { Width = buttons, Height = 20 };
            DockPanel.SetDock(button, Dock.Right);
            var header = new DockPanel { Height = 40, Children = { button, new Border() } };
            var rail = new Border { Height = 33 };
            var picture = new Border { Width = 120, Height = 90 };
            var overlay = new HeaderPreview { Header = header, Rail = rail, Children = { picture } };
            var card = new Grid { Width = 600, Children = { new StackPanel { Children = { header, rail } }, overlay } };

            var window = new Window
            {
                Content = card, SizeToContent = SizeToContent.WidthAndHeight, Left = -3000, Top = 0,
                WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false,
            };
            window.Show(); // what isn't on screen isn't visible, and nothing is placed by it
            try
            {
                card.UpdateLayout();

                // Header and tabs are 73 high, less the line under the tabs: 72, so the 90 high preview is drawn at 0.8.
                var topLeft = picture.TranslatePoint(new Point(0, 0), card);
                var bottom = picture.TranslatePoint(new Point(0, 90), card).Y;
                Assert.Equal(0, topLeft.Y, 3);
                Assert.Equal(72, bottom, 3);
                Assert.InRange(picture.TranslatePoint(new Point(36, 0), card).X, ringAt - 2, ringAt + 2);
                Assert.Equal(73, card.ActualHeight, 3); // it takes no room of its own
                Assert.True(overlay.IsArrangeValid && overlay.IsMeasureValid);
            }
            finally
            {
                window.Close();
            }
        });
}
