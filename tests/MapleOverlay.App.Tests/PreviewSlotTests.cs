using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Tests;

public class PreviewSlotTests
{
    [Theory]
    [InlineData(300)]
    [InlineData(460)]
    public void The_preview_lines_up_with_its_column_and_stays_in_the_middle_of_the_space_below_the_rows(double tabHeight) => StaThread.Run(() =>
    {
        const double rows = 100, iconLeft = 40, iconTop = 25, icon = 40;
        var preview = new Border { Width = 120, Height = 90 };
        var top = new Border { Height = rows };
        DockPanel.SetDock(top, Dock.Top);
        var column = new DockPanel { Children = { top, new PreviewSlot { Child = preview } } };
        var tab = new Grid { Width = 280, Height = tabHeight, Children = { column } };

        tab.Measure(new Size(280, tabHeight));
        tab.Arrange(new Rect(0, 0, 280, tabHeight));

        var at = preview.TranslatePoint(new Point(iconLeft, iconTop), column);
        Assert.InRange(at.X, 0, 6); // the ring round the icon starts at the column's edge
        var middle = rows + (tabHeight - rows) / 2;
        Assert.InRange(at.Y + icon / 2, middle, middle + 6);
    });
}
