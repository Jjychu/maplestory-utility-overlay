using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Tests;

public class CalibrationProfileFilesTests
{
    [Fact]
    public void Save_then_Load_round_trips()
    {
        using var temp = new TempDirectory();
        var profile = CalibrationProfileTests.Sample();

        CalibrationProfileFiles.Save(profile, temp.Path);
        var loaded = CalibrationProfileFiles.Load(temp.Path);

        Assert.Equal(profile.Key, loaded.Key);
        Assert.Equal(profile.IconSize, loaded.IconSize);
        Assert.Equal(profile.Regions.OrderBy(r => r.Key), loaded.Regions.OrderBy(r => r.Key));
        var template = Assert.Single(loaded.Templates);
        Assert.Equal("fatal", template.Id);
        Assert.Equal("Fatal", template.Name);
        Assert.Equal([KnownRegions.BuffBar, KnownRegions.BuffFavorites], template.SearchRegionIds);
        Assert.Equal(profile.Templates[0].SourceRect, template.SourceRect);
        Assert.True(profile.Templates[0].Image.PixelsEqual(template.Image));
        Assert.True(File.Exists(temp.Combine("templates", "fatal.png")));
    }

    [Fact]
    public void Template_ids_become_safe_unique_file_names()
    {
        using var temp = new TempDirectory();
        var rect = new PixelRect(0, 0, 2, 2);
        var profile = new CalibrationProfile(
            CalibrationProfileTests.Key720,
            new PixelSize(32, 32),
            CalibrationProfileTests.Regions720(),
            [
                new IconTemplate("a/b", "x", [KnownRegions.BuffBar], rect, Images.Gradient(2, 2)),
                new IconTemplate("a:b", "y", [KnownRegions.BuffBar], rect, Images.Gradient(2, 2)),
            ]);

        CalibrationProfileFiles.Save(profile, temp.Path);
        var loaded = CalibrationProfileFiles.Load(temp.Path);

        Assert.Equal(["a/b", "a:b"], loaded.Templates.Select(t => t.Id));
        Assert.True(File.Exists(temp.Combine("templates", "a_b.png")));
        Assert.True(File.Exists(temp.Combine("templates", "a_b-2.png")));
    }

    [Fact]
    public void Missing_folder_is_reported()
    {
        using var temp = new TempDirectory();

        Assert.Throws<CalibrationProfileException>(() => CalibrationProfileFiles.Load(temp.Combine("nope")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "clientSize": { "width": 1280, "height": 720 }, "uiScale": "default", "iconSize": { "width": 32, "height": 32 } }""")]
    [InlineData("""{ "schemaVersion": 99, "clientSize": { "width": 1280, "height": 720 }, "uiScale": "default", "iconSize": { "width": 32, "height": 32 } }""")]
    [InlineData("""{ "schemaVersion": 1, "uiScale": "default", "iconSize": { "width": 32, "height": 32 } }""")]
    [InlineData("""{ "schemaVersion": 1, "clientSize": { "width": 1280, "height": 720 }, "uiScale": "Bad Scale", "iconSize": { "width": 32, "height": 32 } }""")]
    [InlineData("""{ "schemaVersion": 1, "clientSize": { "width": 1280, "height": 720 }, "uiScale": "default", "iconSize": { "width": 32, "height": 32 }, "regions": { "buff-bar": { "x": 0, "y": 0 } } }""")]
    [InlineData("""{ "schemaVersion": 1, "clientSize": { "width": 1280, "height": 720 }, "uiScale": "default", "iconSize": { "width": 32, "height": 32 }, "templates": [ { "id": "fatal", "searchRegionIds": [], "sourceRect": { "x": 0, "y": 0, "width": 2, "height": 2 }, "imageFile": "templates/fatal.png" } ] }""")]
    public void Invalid_profile_json_is_reported(string json)
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.Combine(CalibrationProfileFiles.ProfileFileName), json);

        Assert.Throws<CalibrationProfileException>(() => CalibrationProfileFiles.Load(temp.Path));
    }

    [Fact]
    public void Missing_or_corrupt_template_image_is_reported()
    {
        using var temp = new TempDirectory();
        CalibrationProfileFiles.Save(CalibrationProfileTests.Sample(), temp.Path);
        var png = temp.Combine("templates", "fatal.png");

        File.WriteAllText(png, "not a png");
        Assert.Throws<CalibrationProfileException>(() => CalibrationProfileFiles.Load(temp.Path));

        File.Delete(png);
        Assert.Throws<CalibrationProfileException>(() => CalibrationProfileFiles.Load(temp.Path));
    }

    [Fact]
    public void Template_image_outside_the_profile_folder_is_refused()
    {
        using var temp = new TempDirectory();
        CalibrationProfileFiles.Save(CalibrationProfileTests.Sample(), temp.Combine("p"));
        var json = temp.Combine("p", CalibrationProfileFiles.ProfileFileName);
        File.Copy(temp.Combine("p", "templates", "fatal.png"), temp.Combine("outside.png"));
        File.WriteAllText(json, File.ReadAllText(json).Replace("templates/fatal.png", "../outside.png"));

        var ex = Assert.Throws<CalibrationProfileException>(() => CalibrationProfileFiles.Load(temp.Combine("p")));
        Assert.Contains("inside the profile folder", ex.Message);
    }

    [Fact]
    public void LoadDefinition_crops_templates_and_accepts_comments()
    {
        using var temp = new TempDirectory();
        var definition = temp.Combine("dev.json");
        File.WriteAllText(definition, """
            // hand-written
            {
              "schemaVersion": 1,
              "clientSize": { "width": 40, "height": 30 },
              "uiScale": "default",
              "iconSize": { "width": 4, "height": 4 },
              "regions": { "buff-bar": { "x": 10, "y": 0, "width": 30, "height": 10 }, },
              "templates": [
                { "id": "fatal", "name": "Fatal", "searchRegionIds": [ "buff-bar" ],
                  "sourceRect": { "x": 12, "y": 3, "width": 4, "height": 4 } },
              ],
            }
            """);
        var screenshot = Images.Gradient(40, 30);

        var profile = CalibrationProfileFiles.LoadDefinition(definition, screenshot);

        var template = Assert.Single(profile.Templates);
        Assert.True(screenshot.Crop(new PixelRect(12, 3, 4, 4)).PixelsEqual(template.Image));
    }

    [Fact]
    public void LoadDefinition_rejects_a_screenshot_of_another_size()
    {
        using var temp = new TempDirectory();
        var definition = temp.Combine("dev.json");
        File.WriteAllText(definition, """
            { "schemaVersion": 1, "clientSize": { "width": 40, "height": 30 }, "uiScale": "default",
              "iconSize": { "width": 4, "height": 4 } }
            """);

        var ex = Assert.Throws<CalibrationProfileException>(() =>
            CalibrationProfileFiles.LoadDefinition(definition, Images.Gradient(41, 30)));
        Assert.Contains("41x30", ex.Message);
    }
}
