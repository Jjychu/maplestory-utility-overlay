using MapleOverlay.Calibration.Wizard;

namespace MapleOverlay.Calibration.Tests.Wizard;

public class BoxPlacementTests
{
    private static readonly PixelSize Bounds = new(200, 100);

    [Fact]
    public void PlaceCentered_CentersOnTheClickedPixel()
    {
        Assert.Equal(new PixelRect(80, 40, 40, 40), BoxPlacement.PlaceCentered(new PixelSize(40, 40), 100, 60, Bounds));
        Assert.Equal(new PixelRect(95, 55, 11, 11), BoxPlacement.PlaceCentered(new PixelSize(11, 11), 100, 60, Bounds));
    }

    [Fact]
    public void PlaceCentered_IsPushedBackInsideTheImage_KeepingTheSize()
    {
        Assert.Equal(new PixelRect(0, 0, 40, 40), BoxPlacement.PlaceCentered(new PixelSize(40, 40), 3, 2, Bounds));
        Assert.Equal(new PixelRect(160, 60, 40, 40), BoxPlacement.PlaceCentered(new PixelSize(40, 40), 199, 99, Bounds));
    }

    [Fact]
    public void PlaceCentered_ASizeLargerThanTheImageIsClipped()
    {
        Assert.Equal(new PixelRect(0, 0, 200, 100), BoxPlacement.PlaceCentered(new PixelSize(300, 300), 50, 50, Bounds));
    }

    [Fact]
    public void Move_StopsAtTheEdgesAndNeverResizes()
    {
        var box = new PixelRect(10, 10, 30, 30);
        Assert.Equal(new PixelRect(11, 9, 30, 30), BoxPlacement.Move(box, 1, -1, Bounds));
        Assert.Equal(new PixelRect(0, 0, 30, 30), BoxPlacement.Move(box, -50, -50, Bounds));
        Assert.Equal(new PixelRect(170, 70, 30, 30), BoxPlacement.Move(box, 500, 500, Bounds));
    }

    [Theory]
    [InlineData(BoxEdge.Left, 1, 21, 20, 29, 30)]
    [InlineData(BoxEdge.Left, -1, 19, 20, 31, 30)]
    [InlineData(BoxEdge.Top, 5, 20, 25, 30, 25)]
    [InlineData(BoxEdge.Right, 1, 20, 20, 31, 30)]
    [InlineData(BoxEdge.Bottom, -1, 20, 20, 30, 29)]
    public void NudgeEdge_MovesOnlyThatEdge(BoxEdge edge, int delta, int x, int y, int w, int h)
    {
        var result = BoxPlacement.NudgeEdge(new PixelRect(20, 20, 30, 30), edge, delta, Bounds, keepSquare: false);
        Assert.Equal(new PixelRect(x, y, w, h), result);
    }

    [Fact]
    public void NudgeEdge_KeepSquare_TheOtherSideFollows()
    {
        var box = new PixelRect(20, 20, 30, 30);
        Assert.Equal(new PixelRect(20, 20, 31, 31), BoxPlacement.NudgeEdge(box, BoxEdge.Right, 1, Bounds, true));
        Assert.Equal(new PixelRect(20, 20, 29, 29), BoxPlacement.NudgeEdge(box, BoxEdge.Bottom, -1, Bounds, true));
        Assert.Equal(new PixelRect(21, 20, 29, 29), BoxPlacement.NudgeEdge(box, BoxEdge.Left, 1, Bounds, true));
    }

    [Fact]
    public void NudgeEdge_RefusesToLeaveTheImageOrGetTooSmall()
    {
        var corner = new PixelRect(0, 0, 30, 30);
        Assert.Equal(corner, BoxPlacement.NudgeEdge(corner, BoxEdge.Left, -1, Bounds, false));
        var edgeBox = new PixelRect(170, 70, 30, 30);
        Assert.Equal(edgeBox, BoxPlacement.NudgeEdge(edgeBox, BoxEdge.Right, 1, Bounds, false));
        var tiny = new PixelRect(20, 20, BoxPlacement.MinSide, BoxPlacement.MinSide);
        Assert.Equal(tiny, BoxPlacement.NudgeEdge(tiny, BoxEdge.Left, 1, Bounds, false));
        // Square lock: growing would push the other side out of the image.
        var low = new PixelRect(20, 80, 20, 20);
        Assert.Equal(low, BoxPlacement.NudgeEdge(low, BoxEdge.Right, 1, Bounds, true));
    }

    [Fact]
    public void Resize_KeepsTheCornerAndSquareLockUsesTheWidth()
    {
        var box = new PixelRect(20, 20, 30, 30);
        Assert.Equal(new PixelRect(20, 20, 40, 25), BoxPlacement.Resize(box, 40, 25, Bounds, false));
        Assert.Equal(new PixelRect(20, 20, 40, 40), BoxPlacement.Resize(box, 40, 25, Bounds, true));
    }

    [Fact]
    public void Resize_PushesBackInsideAndRefusesBadSizes()
    {
        var box = new PixelRect(180, 80, 10, 10);
        Assert.Equal(new PixelRect(170, 70, 30, 30), BoxPlacement.Resize(box, 30, 30, Bounds, false));
        Assert.Equal(box, BoxPlacement.Resize(box, 2, 2, Bounds, false));
        Assert.Equal(box, BoxPlacement.Resize(box, 300, 300, Bounds, false));
        Assert.Equal(box, BoxPlacement.Resize(box, 50, 101, Bounds, false));
    }

    [Fact]
    public void MakeSquare_UsesTheLongerSide()
    {
        Assert.Equal(new PixelRect(10, 10, 30, 30), BoxPlacement.MakeSquare(new PixelRect(10, 10, 30, 22), Bounds));
    }

    [Fact]
    public void SquareFromDrag_GrowsInTheDragDirectionAndIsLimitedByTheImage()
    {
        Assert.Equal(new PixelRect(50, 50, 21, 21), BoxPlacement.SquareFromDrag(50, 50, 70, 60, Bounds));
        Assert.Equal(new PixelRect(30, 30, 21, 21), BoxPlacement.SquareFromDrag(50, 50, 30, 40, Bounds));
        var nearBottom = BoxPlacement.SquareFromDrag(50, 90, 120, 95, Bounds);
        Assert.Equal(10, nearBottom.Width);
        Assert.Equal(10, nearBottom.Height);
        Assert.True(nearBottom.FitsInside(Bounds));
        Assert.Equal(new PixelRect(7, 7, 1, 1), BoxPlacement.SquareFromDrag(7, 7, 7, 7, Bounds));
    }

    [Fact]
    public void Step_IsOneOrFiveWithShift()
    {
        Assert.Equal(1, BoxPlacement.Step(false));
        Assert.Equal(5, BoxPlacement.Step(true));
    }
}
