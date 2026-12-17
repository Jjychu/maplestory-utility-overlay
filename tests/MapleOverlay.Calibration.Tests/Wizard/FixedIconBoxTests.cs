using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests.Wizard;

public class FixedIconBoxTests
{
    private static readonly CalibrationRequirements Fatal = new(
        [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
        [new IconRequirement("fatal", "Fatal icon", [KnownRegions.BuffBar])]);

    /// <summary>A session at the icon step with a 100x40 buff bar at (10,10).</summary>
    private static CalibrationSession AtIconStep(TemplateImage? shot = null)
    {
        var s = new CalibrationSession(shot ?? Images.Gradient(200, 100), "default", Fatal);
        Assert.Null(s.SetBox(new PixelRect(10, 10, 100, 40)));
        s.Next();
        return s;
    }

    [Theory]
    [InlineData(1280, 720, "default", 32)]
    [InlineData(2560, 1440, "ideal", 64)]
    [InlineData(1920, 1080, "default", 45)]
    [InlineData(2560, 1440, "default", 61)]
    [InlineData(1920, 1080, "ideal", 32)]
    public void TheExpectedIconSize_FollowsTheClientAndUiSize(int width, int height, string ui, int side)
    {
        var s = new CalibrationSession(new TemplateImage(width, height, new byte[width * height * 4]), ui, Fatal);

        Assert.Equal(new PixelSize(side, side), s.IconSize);
    }

    [Fact]
    public void A_module_can_add_its_own_words_to_an_icon_step()
    {
        var requirements = new CalibrationRequirements(
            [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
            [new IconRequirement("summon-janus", "Janus icon", [KnownRegions.BuffBar], "Cast it first.", "Box it early.")]);

        var step = CalibrationSteps.Build(requirements)[^1];

        Assert.Equal("Click the Janus icon, inside the Buff bar, or in the skill menu. Cast it first.", step.Instructions);
        Assert.EndsWith(" Box it early.", step.Tips);
    }

    [Fact]
    public void Placing_GivesABoxOfTheExpectedSize_CenteredOnTheClick()
    {
        var s = AtIconStep();
        Assert.Null(s.PlaceIconBox(50, 30));
        Assert.Equal(new PixelRect(34, 14, 32, 32), s.CurrentBox);
    }

    [Fact]
    public void Placing_OutsideTheSearchRegion_IsAllowed_AndOnlyHeldInsideTheScreenshot()
    {
        var s = AtIconStep();
        Assert.Null(s.PlaceIconBox(11, 11)); // the skill menu's picture is not in the buff bar
        Assert.Equal(new PixelRect(0, 0, 32, 32), s.CurrentBox);
        Assert.Null(s.PlaceIconBox(190, 90));
        Assert.Equal(new PixelRect(168, 68, 32, 32), s.CurrentBox);
    }

    [Fact]
    public void ARegionStep_HasNoIconBoxToPlace()
    {
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", Fatal);
        Assert.False(s.IsIconStep);
        Assert.NotNull(s.PlaceIconBox(50, 25));
        Assert.Null(s.CurrentBox);
    }

    [Fact]
    public void Moving_StopsAtTheScreenshotEdge_AndWithoutABoxDoesNothing()
    {
        var s = AtIconStep();
        Assert.Null(s.MoveBox(1, 1));
        Assert.Null(s.CurrentBox);

        s.PlaceIconBox(50, 30);
        Assert.Null(s.MoveBox(1, -1));
        Assert.Equal(new PixelRect(35, 13, 32, 32), s.CurrentBox);
        s.MoveBox(-500, -500);
        Assert.Equal(new PixelRect(0, 0, 32, 32), s.CurrentBox);
    }

    [Fact]
    public void ChangingTheSize_KeepsItSquare_AndThatBecomesTheIconSize()
    {
        var s = AtIconStep();
        s.PlaceIconBox(50, 30);
        Assert.Null(s.SetBoxSize(20, 7));
        Assert.Equal(new PixelRect(34, 14, 20, 20), s.CurrentBox);
        Assert.Null(s.NudgeEdge(BoxEdge.Right, 2));
        Assert.Equal(new PixelRect(34, 14, 22, 22), s.CurrentBox);
        Assert.Equal(new PixelSize(22, 22), s.IconSize);

        // Placing again keeps the size the player chose.
        Assert.Null(s.PlaceIconBox(60, 30));
        Assert.Equal(new PixelSize(22, 22), s.CurrentBox!.Value.Size);

        s.Next();
        var profile = s.BuildProfile();
        Assert.Equal(new PixelSize(22, 22), profile.IconSize);
        Assert.Equal(new PixelSize(22, 22), profile.FindTemplate("fatal")!.Image.Size);
    }

    [Fact]
    public void WithoutTheSquareLock_EdgesMoveIndependently()
    {
        var s = AtIconStep();
        s.KeepSquare = false;
        s.PlaceIconBox(50, 30);
        s.NudgeEdge(BoxEdge.Right, 2);

        Assert.Equal(new PixelRect(34, 14, 34, 32), s.CurrentBox);
    }

    [Fact]
    public void BadTypedSizes_AreRejected()
    {
        var s = AtIconStep();
        s.PlaceIconBox(50, 30);

        Assert.NotNull(s.SetBoxSize(2, 2));
        Assert.NotNull(s.SetBoxSize(500, 500));
        Assert.Equal(new PixelRect(34, 14, 32, 32), s.CurrentBox);
    }

    [Fact]
    public void TheTemplateIsCroppedFromTheBox_AndSourceRectIsClientRelative()
    {
        var s = AtIconStep();
        s.PlaceIconBox(50, 30);
        s.Next();
        var template = s.BuildProfile().FindTemplate("fatal")!;

        Assert.Equal(new PixelRect(34, 14, 32, 32), template.SourceRect);
        Assert.Equal(34, template.Image.Pixels.Span[0]); // gradient: B = x, G = y of the top-left pixel
        Assert.Equal(14, template.Image.Pixels.Span[1]);
    }

    [Fact]
    public void ARecordedFrame_CanHaveTheBoxPlacedOnIt()
    {
        var s = AtIconStep();
        var pixels = Images.Gradient(200, 100).Pixels.ToArray();
        for (var i = 0; i < 200 * 100; i++)
        {
            pixels[i * 4 + 2] = 99; // recorded frame: red channel marks it
        }
        Assert.True(s.SetIconSource(new TemplateImage(200, 100, pixels)));
        s.PlaceIconBox(50, 30);
        s.Next();

        Assert.Equal(99, s.BuildProfile().FindTemplate("fatal")!.Image.Pixels.Span[2]);
    }

    [Fact]
    public void Recapture_AtTheSameSize_KeepsTheBoxPositionAndRecropsIt()
    {
        var s = AtIconStep();
        s.PlaceIconBox(50, 30);
        var recapture = new byte[200 * 100 * 4];
        Array.Fill(recapture, (byte)7);
        Assert.True(s.ReplaceScreenshot(new TemplateImage(200, 100, recapture)));

        Assert.Equal(new PixelRect(34, 14, 32, 32), s.CurrentBox);
        s.Next();
        Assert.Equal(7, s.BuildProfile().FindTemplate("fatal")!.Image.Pixels.Span[0]);
        Assert.False(s.ReplaceScreenshot(Images.Gradient(100, 100))); // another size: nothing kept
    }

    [Fact]
    public void ASecondIcon_StartsAtTheFirstOnesSize()
    {
        var two = new CalibrationRequirements(
            [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
            [
                new IconRequirement("fatal", "Fatal icon", [KnownRegions.BuffBar]),
                new IconRequirement("other", "Other", [KnownRegions.BuffBar]),
            ]);
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", two);
        s.SetBox(new PixelRect(10, 10, 100, 40));
        s.Next();
        s.PlaceIconBox(50, 30);
        s.SetBoxSize(12, 12);
        s.Next();

        Assert.Null(s.PlaceIconBox(60, 30));
        Assert.Equal(new PixelSize(12, 12), s.CurrentBox!.Value.Size);
    }
}
