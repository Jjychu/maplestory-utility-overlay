using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests.Wizard;

public class FixedIconBoxTests
{
    private static readonly CalibrationRequirements Fatal = new(
        [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
        [new IconRequirement("fatal", "Fatal icon", [KnownRegions.BuffBar])]);

    /// <summary>A session at the icon step with a 100x30 buff bar at (10,10) and a 12x12 icon size.</summary>
    private static CalibrationSession AtIconStep(TemplateImage? shot = null)
    {
        var s = new CalibrationSession(shot ?? Images.Gradient(200, 100), "default", Fatal);
        Assert.Null(s.SetBox(new PixelRect(10, 10, 100, 30)));
        s.Next();
        Assert.Null(s.SetBox(new PixelRect(100, 60, 12, 12)));
        s.Next();
        return s;
    }

    [Fact]
    public void IconSize_ComesFromTheIconSizeStep_OrTheExistingProfile()
    {
        var s = AtIconStep();
        Assert.Equal(new PixelSize(12, 12), s.IconSize);

        var profile = s.BuildProfileForTest();
        var again = new CalibrationSession(Images.Gradient(200, 100), "default", Fatal, profile, onlyMissing: false);
        Assert.Equal(new PixelSize(12, 12), again.IconSize);
        var fresh = new CalibrationSession(Images.Gradient(200, 100), "default", Fatal);
        Assert.False(fresh.IconSize.IsPositive);
    }

    [Fact]
    public void IconSteps_UseTheFixedBoxByDefault_AndRegionStepsDoNot()
    {
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", Fatal);
        Assert.False(s.UsesFixedBox); // region step
        Assert.True(AtIconStep().UsesFixedBox);
    }

    [Fact]
    public void Placing_GivesABoxOfExactlyTheIconSize_CenteredOnTheClick()
    {
        var s = AtIconStep();
        Assert.Null(s.PlaceFixedBox(50, 25));
        Assert.Equal(new PixelRect(44, 19, 12, 12), s.CurrentBox);
    }

    [Fact]
    public void Placing_NearTheEdgeOfTheSearchRegion_IsPushedInsideIt()
    {
        var s = AtIconStep();
        Assert.Null(s.PlaceFixedBox(11, 11)); // region starts at (10,10)
        Assert.Equal(new PixelRect(10, 10, 12, 12), s.CurrentBox);
        Assert.Null(s.PlaceFixedBox(109, 39)); // region ends at (110,40)
        Assert.Equal(new PixelRect(98, 28, 12, 12), s.CurrentBox);
    }

    [Fact]
    public void Placing_OutsideEveryRegion_UsesTheNearestFit_NotAnError()
    {
        var s = AtIconStep();
        Assert.Null(s.PlaceFixedBox(190, 90));
        Assert.True(new PixelRect(10, 10, 100, 30).Contains(s.CurrentBox!.Value));
    }

    [Fact]
    public void Moving_ByArrowSteps_StopsAtTheSearchRegion()
    {
        var s = AtIconStep();
        s.PlaceFixedBox(50, 25);
        Assert.Null(s.MoveFixedBox(1, 0));
        Assert.Equal(new PixelRect(45, 19, 12, 12), s.CurrentBox);
        Assert.Null(s.MoveFixedBox(-5, -1));
        Assert.Equal(new PixelRect(40, 18, 12, 12), s.CurrentBox);
        s.MoveFixedBox(-500, -500);
        Assert.Equal(new PixelRect(10, 10, 12, 12), s.CurrentBox);
        Assert.Equal(new PixelSize(12, 12), s.CurrentBox!.Value.Size);
    }

    [Fact]
    public void Moving_WithoutABox_DoesNothing()
    {
        var s = AtIconStep();
        Assert.Null(s.MoveFixedBox(1, 1));
        Assert.Null(s.CurrentBox);
    }

    [Fact]
    public void TheTemplateIsCroppedAtExactlyTheIconSize_AndSourceRectIsClientRelative()
    {
        var s = AtIconStep();
        s.PlaceFixedBox(50, 25);
        s.Next();
        var template = s.BuildProfile().FindTemplate("fatal")!;

        Assert.Equal(new PixelSize(12, 12), template.Image.Size);
        Assert.Equal(new PixelRect(44, 19, 12, 12), template.SourceRect);
        Assert.Equal(44, template.Image.Pixels.Span[0]); // gradient: B = x, G = y of the top-left pixel
        Assert.Equal(19, template.Image.Pixels.Span[1]);
        Assert.Equal(new PixelSize(12, 12), s.BuildProfile().IconSize);
    }

    [Fact]
    public void DrawFreely_TurnsTheFixedBoxOff_AndAnyBoxCanBeDrawn()
    {
        var s = AtIconStep();
        s.PlaceFixedBox(50, 25);
        s.SetFreeDraw(true);
        Assert.False(s.UsesFixedBox);
        Assert.True(s.IsFreeDraw);
        Assert.Equal(new PixelRect(44, 19, 12, 12), s.CurrentBox); // kept
        Assert.Null(s.SetBox(new PixelRect(30, 15, 20, 18)));
        Assert.Equal("This step doesn't use a fixed-size box.", s.PlaceFixedBox(50, 25));

        s.SetFreeDraw(false); // a box of another size is dropped
        Assert.True(s.UsesFixedBox);
        Assert.Null(s.CurrentBox);
    }

    [Fact]
    public void IconFromElsewhere_IsFreeDraw_AndTheCropIsResampledToTheIconSize()
    {
        var s = AtIconStep();
        s.SetIconFromElsewhere(true);
        Assert.False(s.UsesFixedBox);
        Assert.Null(s.SetBox(new PixelRect(150, 70, 24, 24)));
        s.Next();
        Assert.Equal(new PixelSize(12, 12), s.BuildProfile().FindTemplate("fatal")!.Image.Size);
    }

    [Fact]
    public void ARecordedFrame_CanHaveTheBoxPlacedOnIt()
    {
        var s = AtIconStep();
        var frame = Images.Gradient(200, 100);
        var pixels = frame.Pixels.ToArray();
        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 200; x++)
            {
                pixels[(y * 200 + x) * 4 + 2] = 99; // recorded frame: red channel marks it
            }
        }
        Assert.True(s.SetIconSource(new TemplateImage(200, 100, pixels)));
        s.PlaceFixedBox(50, 25);
        s.Next();

        var template = s.BuildProfile().FindTemplate("fatal")!;
        Assert.Equal(99, template.Image.Pixels.Span[2]);
        Assert.Equal(new PixelSize(12, 12), template.Image.Size);
    }

    [Fact]
    public void Recapture_AtTheSameSize_KeepsTheFixedBoxPositionAndRecropsIt()
    {
        var s = AtIconStep();
        s.PlaceFixedBox(50, 25);
        var recapture = new byte[200 * 100 * 4];
        Array.Fill(recapture, (byte)7);
        Assert.True(s.ReplaceScreenshot(new TemplateImage(200, 100, recapture)));

        Assert.Equal(new PixelRect(44, 19, 12, 12), s.CurrentBox);
        s.Next();
        var template = s.BuildProfile().FindTemplate("fatal")!;
        Assert.Equal(new PixelRect(44, 19, 12, 12), template.SourceRect);
        Assert.Equal(7, template.Image.Pixels.Span[0]);
        Assert.False(s.ReplaceScreenshot(Images.Gradient(100, 100))); // another size: nothing kept
    }

    [Fact]
    public void ChangingTheIconSizeAfterPlacing_FlagsTheOldFixedBox()
    {
        var s = AtIconStep();
        s.PlaceFixedBox(50, 25);
        s.Next();
        s.Back();
        s.Back(); // icon-size step
        Assert.Null(s.SetBox(new PixelRect(100, 60, 16, 16)));
        s.Next();
        s.Next();
        Assert.Contains(s.FindProblems(), p => p.Contains("place it again"));
    }

    // ---- icon-size step: nudging, square lock, typed size ----

    private static CalibrationSession AtIconSizeStep()
    {
        var s = new CalibrationSession(Images.Gradient(200, 100), "default", Fatal);
        s.SetBox(new PixelRect(10, 10, 100, 30));
        s.Next();
        return s;
    }

    [Fact]
    public void IconSizeStep_KeepSquareIsOnByDefault_AndNudgesStaySquare()
    {
        var s = AtIconSizeStep();
        Assert.True(s.KeepSquare);
        Assert.Null(s.SetBox(new PixelRect(100, 60, 30, 30)));
        Assert.Null(s.NudgeEdge(BoxEdge.Right, 1));
        Assert.Equal(new PixelRect(100, 60, 31, 31), s.CurrentBox);
        Assert.Null(s.NudgeEdge(BoxEdge.Top, 5));
        Assert.Equal(new PixelRect(100, 65, 26, 26), s.CurrentBox ?? default); // top edge down by 5: side shrinks by 5
    }

    [Fact]
    public void IconSizeStep_WithoutSquareLock_NudgesEdgesIndependently()
    {
        var s = AtIconSizeStep();
        s.KeepSquare = false;
        s.SetBox(new PixelRect(100, 60, 30, 30));
        s.NudgeEdge(BoxEdge.Right, 2);
        Assert.Equal(new PixelRect(100, 60, 32, 30), s.CurrentBox);
        s.MoveBox(-1, -1);
        Assert.Equal(new PixelRect(99, 59, 32, 30), s.CurrentBox);
    }

    [Fact]
    public void IconSizeStep_TypedSize_FollowsTheSquareLock()
    {
        var s = AtIconSizeStep();
        s.SetBox(new PixelRect(100, 60, 30, 30));
        Assert.Null(s.SetBoxSize(36, 20));
        Assert.Equal(new PixelRect(100, 60, 36, 36), s.CurrentBox);
        s.KeepSquare = false;
        Assert.Null(s.SetBoxSize(36, 20));
        Assert.Equal(new PixelRect(100, 60, 36, 20), s.CurrentBox);
    }

    [Fact]
    public void IconSizeStep_TypedSize_WithNoBoxYet_StartsOne_AndBadSizesAreRejected()
    {
        var s = AtIconSizeStep();
        Assert.Null(s.SetBoxSize(26, 26));
        Assert.Equal(new PixelRect(0, 0, 26, 26), s.CurrentBox);
        Assert.NotNull(s.SetBoxSize(2, 2));
        Assert.NotNull(s.SetBoxSize(500, 500));
        Assert.Equal(new PixelRect(0, 0, 26, 26), s.CurrentBox);
    }

    [Fact]
    public void TheSavedIconSize_IsTheNudgedBoxSize()
    {
        var s = AtIconSizeStep();
        s.SetBox(new PixelRect(100, 60, 30, 30));
        s.NudgeEdge(BoxEdge.Left, 2);
        s.Next();
        s.PlaceFixedBox(50, 25);
        s.Next();
        var profile = s.BuildProfile();
        Assert.Equal(new PixelSize(28, 28), profile.IconSize);
        Assert.Equal(new PixelSize(28, 28), profile.FindTemplate("fatal")!.Image.Size);
    }

    [Fact]
    public void OnlyMissing_UsesTheExistingIconSizeForTheFixedBox()
    {
        var first = AtIconStep();
        first.PlaceFixedBox(50, 25);
        first.Next();
        var profile = first.BuildProfile();
        var twoIcons = new CalibrationRequirements(
            [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
            [
                new IconRequirement("fatal", "Fatal icon", [KnownRegions.BuffBar]),
                new IconRequirement("other", "Other", [KnownRegions.BuffBar]),
            ]);

        var s = new CalibrationSession(Images.Gradient(200, 100), "default", twoIcons, profile, onlyMissing: true);
        Assert.Equal(CalibrationStepKind.Icon, s.CurrentStep!.Kind);
        Assert.True(s.UsesFixedBox);
        Assert.Null(s.PlaceFixedBox(60, 25));
        Assert.Equal(new PixelSize(12, 12), s.CurrentBox!.Value.Size);
    }
}

internal static class SessionTestExtensions
{
    /// <summary>Completes the session with a placed icon and builds the profile.</summary>
    public static CalibrationProfile BuildProfileForTest(this CalibrationSession s)
    {
        s.PlaceFixedBox(50, 25);
        s.Next();
        return s.BuildProfile();
    }
}
