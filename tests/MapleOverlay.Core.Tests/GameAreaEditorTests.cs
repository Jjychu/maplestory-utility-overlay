namespace MapleOverlay.Core.Tests;

public class GameAreaEditorTests
{
    [Theory]
    [InlineData(1280, 720, false)]  // already a game size: the step is skipped
    [InlineData(1366, 768, false)]
    [InlineData(2560, 1440, false)]
    [InlineData(1628, 720, true)]
    [InlineData(2348, 1216, true)]
    [InlineData(1296, 988, true)]
    [InlineData(800, 600, false)]   // too small to hold any game size
    public void The_step_is_only_needed_for_a_window_bigger_than_a_game_size(int width, int height, bool needed)
    {
        Assert.Equal(needed, GameAreaEditor.IsNeeded(width, height));
    }

    [Fact]
    public void Drawing_in_any_direction_snaps_and_labels_the_box()
    {
        var editor = new GameAreaEditor(2348, 1216);

        Assert.True(editor.Draw(2000, 1070, 100, 0)); // dragged from the bottom right to the top left

        Assert.Equal(new GameArea(100, 1920, 1080), editor.Area);
        Assert.Equal("1920x1080", editor.Label);
    }

    [Fact]
    public void Left_and_right_move_the_box_and_shift_moves_five_pixels()
    {
        var editor = new GameAreaEditor(1896, 1032);
        editor.Draw(100, 0, 1380, 720);

        Assert.True(editor.Press(GameAreaKey.Right, ctrl: false, shift: false));
        Assert.Equal(101, editor.Area?.Left);
        Assert.True(editor.Press(GameAreaKey.Left, ctrl: false, shift: true));
        Assert.Equal(96, editor.Area?.Left);
    }

    [Fact]
    public void Up_and_down_do_nothing_without_ctrl()
    {
        var editor = new GameAreaEditor(1896, 1032);
        editor.Draw(100, 0, 1380, 720);

        Assert.False(editor.Press(GameAreaKey.Up, false, false));
        Assert.False(editor.Press(GameAreaKey.Down, false, false));
        Assert.Equal(new GameArea(100, 1280, 720), editor.Area);
    }

    [Fact]
    public void Ctrl_with_an_arrow_steps_the_size()
    {
        var editor = new GameAreaEditor(2348, 1216);
        editor.Draw(0, 0, 1280, 720);

        Assert.True(editor.Press(GameAreaKey.Right, ctrl: true, shift: false));
        Assert.Equal("1366x768", editor.Label);
        Assert.True(editor.Press(GameAreaKey.Down, ctrl: true, shift: false));
        Assert.Equal("1280x720", editor.Label);
    }

    [Fact]
    public void Keys_do_nothing_before_a_box_is_drawn()
    {
        Assert.False(new GameAreaEditor(2348, 1216).Press(GameAreaKey.Right, true, false));
    }

    [Fact]
    public void A_saved_area_that_no_longer_fits_is_dropped_and_clear_removes_one()
    {
        Assert.Null(new GameAreaEditor(1280, 720, new GameArea(102, 1280, 720)).Area);

        var editor = new GameAreaEditor(1896, 1032, new GameArea(102, 1280, 720));
        Assert.NotNull(editor.Area);
        editor.Clear();
        Assert.Null(editor.Area);
    }

    [Fact]
    public void The_magnifiers_follow_the_bottom_corners_of_the_box()
    {
        var editor = new GameAreaEditor(1896, 1032);
        Assert.Null(editor.Corners);

        editor.Draw(102, 0, 1382, 720);
        Assert.Equal(((102, 719), (1381, 719)), editor.Corners);

        editor.Press(GameAreaKey.Right, ctrl: false, shift: false);
        Assert.Equal(((103, 719), (1382, 719)), editor.Corners);
    }
}
