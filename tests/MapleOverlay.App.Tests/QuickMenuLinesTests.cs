using MapleOverlay.App.QuickMenu;

namespace MapleOverlay.App.Tests;

/// <summary>Where the arrows go on the quick menu's right side.</summary>
public sealed class QuickMenuLinesTests
{
    // Detection 0; five features 1-5 (the last alone on its line); four buttons 6-9.
    private static readonly IReadOnlyList<int[]> Lines =
        QuickMenuLines.Of(["Detection", "F", "F", "F", "F", "F", "O", "O", "O", "O"]);

    [Fact]
    public void Each_group_starts_a_line_of_two() =>
        Assert.Equal([[0], [1, 2], [3, 4], [5], [6, 7], [8, 9]], Lines);

    [Theory]
    [InlineData(2, 1, 1, 4)] // stays in the right column
    [InlineData(4, 1, 1, 5)] // a line of one gives its only cell
    [InlineData(5, 1, 1, 7)] // and the column is kept past it
    [InlineData(1, -1, 0, 0)] // up to the Detection switch
    [InlineData(0, -1, 1, 9)] // and round to the last buttons
    [InlineData(8, 1, 0, 0)]
    public void Up_and_down_keep_the_column_and_wrap(int from, int step, int column, int expected) =>
        Assert.Equal(expected, QuickMenuLines.Vertical(Lines, from, step, column));

    [Theory]
    [InlineData(1, 1, 2)]
    [InlineData(2, -1, 1)]
    [InlineData(1, -1, null)] // out to the characters
    [InlineData(0, -1, null)]
    [InlineData(2, 1, null)]
    [InlineData(5, 1, null)]
    public void Left_and_right_stay_on_the_line(int from, int step, int? expected) =>
        Assert.Equal(expected, QuickMenuLines.Horizontal(Lines, from, step));

    [Fact]
    public void A_line_of_one_does_not_change_the_column()
    {
        Assert.Equal(1, QuickMenuLines.ColumnOf(Lines, 4));
        Assert.Null(QuickMenuLines.ColumnOf(Lines, 5));
        Assert.Null(QuickMenuLines.ColumnOf(Lines, 0));
    }
}
