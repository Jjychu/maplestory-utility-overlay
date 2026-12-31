using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tests.Overlay;

/// <summary>Dragging in the real overlay window, with the mouse's positions given by the test.</summary>
public class EditLayoutDragTests
{
    private static Canvas Guides(EditLayoutScene scene) => (Canvas)scene.Window.FindName("GuideLines");

    [Fact]
    public void A_drag_near_the_middle_snaps_shows_its_line_and_saves_the_snapped_spot() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var fatal = scene.Fatal;
        scene.Save("layout-1-start");

        scene.Window.BeginDrag(fatal, new Point(530, 260));
        scene.Window.DragTo(new Point(530 + 100, 260 - 50), snap: true); // 4 to the right of centred
        Assert.Equal(EditLayoutScene.Width / 2, EditLayoutScene.Bounds(fatal).X + 24, 3);
        Assert.NotEmpty(Guides(scene).Children);
        scene.Save("layout-2-screen-centre");

        scene.Window.EndDrag(save: true);
        Assert.Empty(Guides(scene).Children);
        var moved = Assert.Single(scene.Moves);
        Assert.Equal((int)Math.Round(616 * scene.Window.PixelScale), moved.Position.X);
        scene.Window.Close();
    });

    [Fact]
    public void A_drag_lines_up_with_another_item() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var target = EditLayoutScene.Bounds(scene.Charges);

        scene.Window.BeginDrag(scene.Fatal, new Point(520, 250));
        scene.Window.DragTo(new Point(1000, target.Y + 4), snap: true);

        Assert.Equal(target.Y, EditLayoutScene.Bounds(scene.Fatal).Y, 3);
        scene.Save("layout-3-another-item");
        scene.Window.Close();
    });

    [Fact]
    public void Without_snapping_it_goes_exactly_where_the_mouse_is() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();

        scene.Window.BeginDrag(scene.Fatal, new Point(520, 250));
        scene.Window.DragTo(new Point(620, 200), snap: false);

        Assert.Equal(new Point(620, 200), EditLayoutScene.Bounds(scene.Fatal).TopLeft);
        Assert.Empty(Guides(scene).Children);
        scene.Window.Close();
    });

    [Fact]
    public void The_middle_lines_show_only_while_editing() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var lines = (Canvas)scene.Window.FindName("CenterLines");
        Assert.Equal((Visibility.Visible, 2), (lines.Visibility, lines.Children.Count));

        scene.Window.SetEditMode(false);
        Assert.Equal(Visibility.Collapsed, lines.Visibility);
        scene.Window.Close();
    });
}
