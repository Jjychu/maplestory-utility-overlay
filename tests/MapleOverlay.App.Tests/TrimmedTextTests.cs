using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Tests;

public class TrimmedTextTests
{
    [Fact]
    public void A_text_that_is_cut_short_is_told_in_full_and_one_with_room_is_not() => StaThread.Run(() =>
    {
        var text = new TextBlock { Text = "Something much too long to fit here", TextTrimming = TextTrimming.CharacterEllipsis };
        Lay(text, 60);
        TrimmedText.Tell(text);
        Assert.Equal(text.Text, text.ToolTip);

        text.Text = "Another one, also much too long to fit";
        Lay(text, 60);
        TrimmedText.Tell(text);
        Assert.Equal(text.Text, text.ToolTip);

        Lay(text, 600);
        TrimmedText.Tell(text);
        Assert.Null(text.ToolTip);
    });

    [Fact]
    public void A_tooltip_of_its_own_stays_and_that_of_its_button_is_told_too() => StaThread.Run(() =>
    {
        var own = new TextBlock { Text = "Something much too long to fit here", ToolTip = "Own", TextTrimming = TextTrimming.CharacterEllipsis };
        Lay(own, 60);
        TrimmedText.Tell(own);
        Assert.Equal("Own", own.ToolTip);

        var text = new TextBlock { Text = own.Text, TextTrimming = TextTrimming.CharacterEllipsis };
        Lay(new Border { Child = text, ToolTip = "What it does" }, 60);
        TrimmedText.Tell(text);
        Assert.Equal(text.Text + "\nWhat it does", text.ToolTip);
    });

    private static void Lay(FrameworkElement element, double width)
    {
        element.Measure(new Size(width, 100));
        element.Arrange(new Rect(0, 0, width, 100));
        element.UpdateLayout();
    }
}
