using System.Text.RegularExpressions;
using MapleOverlay.Core;

namespace MapleOverlay.Calibration.Tests;

/// <summary>
/// The real expanded-UI frames (a game window dragged bigger than the scene): the game area has to find the scene in them, and what the app
/// reads from the scene alone has to work, as it does for a window with no extra space. See tests/fixtures/expanded-ui/README.md.
/// </summary>
public partial class ExpandedUiFixtureTests
{
    public static TheoryData<string> Files => new(
        Directory.GetFiles(Path.Combine(RepoFiles.Root, "tests", "fixtures", "expanded-ui"), "*.png")
            .Select(Path.GetFileName).Order().ToArray()!);

    [GeneratedRegex(@"^(\d+)x(\d+)-in-(\d+)x(\d+)-left(\d+)\.png$")]
    private static partial Regex NamePattern();

    private static (int SceneW, int SceneH, int WindowW, int WindowH, int Left) Parse(string file)
    {
        var m = NamePattern().Match(file);
        Assert.True(m.Success, file);
        var n = Enumerable.Range(1, 5).Select(i => int.Parse(m.Groups[i].Value)).ToArray();
        return (n[0], n[1], n[2], n[3], n[4]);
    }

    private static TemplateImage Load(string file) =>
        TemplateImage.LoadPng(Path.Combine(RepoFiles.Root, "tests", "fixtures", "expanded-ui", file));

    [Theory]
    [MemberData(nameof(Files))]
    public void The_frame_is_the_size_its_name_says_and_the_step_is_needed(string file)
    {
        var (_, _, windowW, windowH, _) = Parse(file);

        var image = Load(file);

        Assert.Equal(new PixelSize(windowW, windowH), image.Size);
        Assert.Equal(!GameArea.IsGameSize(windowW, windowH), GameAreaEditor.IsNeeded(windowW, windowH));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void A_box_drawn_roughly_over_the_scene_snaps_to_it(string file)
    {
        var (sceneW, sceneH, windowW, windowH, left) = Parse(file);
        var editor = new GameAreaEditor(windowW, windowH);

        // Drawn a little loosely, as a hand would.
        Assert.True(editor.Draw(left + 6, 4, left + sceneW - 9, sceneH - 7));

        Assert.Equal(new GameArea(left + 6 > windowW - sceneW ? windowW - sceneW : left + 6, sceneW, sceneH), editor.Area);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Cropped_to_the_scene_the_frame_has_the_game_size_and_a_quickslot_bar(string file)
    {
        var (sceneW, sceneH, windowW, windowH, left) = Parse(file);
        var area = new GameArea(left, sceneW, sceneH);
        Assert.True(area.FitsIn(windowW, windowH));

        var bounds = GameArea.Effective(area, windowW, windowH);
        var scene = Load(file).Crop(new PixelRect(bounds.X, bounds.Y, bounds.Width, bounds.Height));

        Assert.Equal(new PixelSize(sceneW, sceneH), scene.Size);
        Assert.NotNull(QuickslotDetection.Detect(scene, "default"));
    }
}
