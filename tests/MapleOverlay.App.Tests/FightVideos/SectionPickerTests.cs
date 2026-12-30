using System.Windows;
using System.Windows.Controls.Primitives;
using MapleOverlay.App.FightVideos;

namespace MapleOverlay.App.Tests.FightVideos;

public class SectionPickerTests
{
    private const double Length = 1151.7;

    private static VideoSection Part(double from, double? to) => new(TimeSpan.FromSeconds(from), to is { } end ? TimeSpan.FromSeconds(end) : null);

    [Theory]
    [InlineData("2:10", 130.0)]
    [InlineData(" 1:02:10 ", 3730.0)]
    [InlineData("130", 130.0)]
    [InlineData("90:00", 5400.0)]
    [InlineData("2:75", null)]
    [InlineData("-1:00", null)]
    [InlineData("1:2:3:4", null)]
    [InlineData("2:", null)]
    [InlineData("", null)]
    public void Reads_a_typed_time(string text, double? seconds) => Assert.Equal(seconds, VideoSection.Typed(text));

    [Fact]
    public void A_section_stays_inside_the_video_and_in_order()
    {
        Assert.Equal(Part(130, null), VideoSection.Whole.StartingAt(130.9, Length));
        Assert.Equal(Part(130, 585), Part(130, null).EndingAt(584.2, Length));
        Assert.Equal(Part(600, null), Part(130, 585).StartingAt(600, Length)); // past its end: from there on
        Assert.Equal(Part(0, 100), Part(130, 585).EndingAt(100, Length)); // before its start: up to there
        Assert.Equal(Part(1150, null), VideoSection.Whole.StartingAt(9999, Length));
        Assert.Equal(VideoSection.Whole, VideoSection.Whole.EndingAt(9999, Length));
        Assert.Equal(VideoSection.Whole, VideoSection.Whole.EndingAt(1151, Length)); // as the end is written
        Assert.Equal(VideoSection.Whole, VideoSection.Whole.StartingAt(-5, Length));
    }

    [Fact]
    public void Handles_boxes_and_buttons_choose_the_same_section() => StaThread.Run(() =>
    {
        var picker = new SectionPicker { Width = 560 };
        Assert.Equal("", picker.StartBox.Text);
        picker.Length = TimeSpan.FromSeconds(Length);
        Assert.Equal(("0:00", "19:11", "The whole video is read, 19:11."), (picker.StartBox.Text, picker.EndBox.Text, picker.Sum));
        Assert.False(picker.WholeVideo.IsEnabled);

        picker.GoTo(130.4);
        Click(picker.StartHere);
        picker.GoTo(584.6);
        Click(picker.EndHere);
        Assert.Equal(Part(130, 585), picker.Section);
        Assert.Equal(("2:10", "9:45"), (picker.StartBox.Text, picker.EndBox.Text));
        Assert.StartsWith("7:35 of 19:11 is read.", picker.Sum);

        picker.DragStart(700); // stops at the other handle
        Assert.Equal((Part(584, 585), 584), (picker.Section, picker.At));
        picker.DragStart(60);
        picker.DragEnd(5);
        Assert.Equal((Part(60, 61), 61), (picker.Section, picker.At));

        Type(picker, picker.EndBox, "10:00");
        Assert.Equal(Part(60, 600), picker.Section);
        Type(picker, picker.StartBox, "nonsense");
        Assert.Equal((Part(60, 600), "1:00"), (picker.Section, picker.StartBox.Text));
        Type(picker, picker.EndBox, "99:00");
        Assert.Equal((Part(60, null), "19:11"), (picker.Section, picker.EndBox.Text));

        Click(picker.WholeVideo);
        Assert.Equal(VideoSection.Whole, picker.Section);
    });

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Type(SectionPicker picker, System.Windows.Controls.TextBox box, string text)
    {
        box.Text = text;
        box.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, 0, box, picker)
        {
            RoutedEvent = System.Windows.Input.Keyboard.LostKeyboardFocusEvent,
        });
    }
}
