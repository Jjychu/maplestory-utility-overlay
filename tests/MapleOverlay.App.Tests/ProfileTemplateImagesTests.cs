using System.IO;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using AppRect = MapleOverlay.App.Overlay.PixelRect;
using CalRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Tests;

public class ProfileTemplateImagesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-tests-" + Guid.NewGuid().ToString("N"));
    private readonly CalibrationProfileStore _store;
    private readonly StubGameWindowTracker _window;
    private string _uiScale = "default";

    public ProfileTemplateImagesTests()
    {
        _store = new CalibrationProfileStore(_root);
        _window = new StubGameWindowTracker(Visible(1280, 720));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Returns_the_template_pixels_of_the_matching_profile()
    {
        SaveProfile(1280, 720, "default", "fatal", 10);
        using var images = Create();

        var image = images.Get("fatal");

        Assert.NotNull(image);
        Assert.Equal(4, image.Width);
        Assert.Equal(4, image.Height);
        Assert.Equal(10, image.Bgra.Span[0]);
        Assert.Equal(new ClientRect(0, 0, 4, 4), image.Source); // where it was boxed, for glow alerts
    }

    [Fact]
    public void An_icon_calibrated_at_another_size_is_returned_scaled_to_this_one()
    {
        SaveProfile(1280, 720, "default", "fatal", 10);
        SaveProfile(2560, 1440, "ideal", "other", 1);
        _uiScale = "ideal";
        using var images = Create();
        _window.Update(Visible(2560, 1440));

        var image = images.Get("fatal");

        Assert.NotNull(image);
        Assert.Equal((8, 8), (image.Width, image.Height)); // the 4 px test icon, doubled
        Assert.Equal(10, image.Bgra.Span[0]);
    }

    [Fact]
    public void A_size_with_no_calibration_yet_still_gets_the_icon_scaled_from_another_size()
    {
        SaveProfile(1280, 720, "default", "fatal", 10);
        _uiScale = "ideal";
        using var images = Create();
        _window.Update(Visible(2560, 1440)); // nothing saved here: the regions still need drawing

        var image = images.Get("fatal");

        Assert.NotNull(image);
        Assert.Equal((8, 8), (image.Width, image.Height));
        Assert.Null(images.Get("summon-janus")); // nothing provides it
    }

    [Fact]
    public void Returns_null_without_a_profile_or_template()
    {
        using var images = Create();
        Assert.Null(images.Get("fatal")); // no profile

        SaveProfile(1280, 720, "default", "other", 1);
        Assert.Null(images.Get("fatal")); // no such template
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Uses_the_last_visible_client_size_while_the_game_is_minimized_or_closed(bool closed)
    {
        var status = closed ? GameWindowStatus.NotFound : GameWindowStatus.Minimized;
        SaveProfile(1280, 720, "default", "fatal", 10);
        SaveProfile(1920, 1080, "default", "fatal", 20);
        using var images = Create();
        var raised = 0;
        images.Changed += (_, _) => raised++;
        _window.Update(Visible(1920, 1080));

        _window.Update(new GameWindowState(status, default));

        Assert.Equal(20, images.Get("fatal")!.Bgra.Span[0]);
        Assert.Equal(1, raised); // only the size change

        _window.Update(Visible(1280, 720));
        Assert.Equal(2, raised);
        _window.Update(new GameWindowState(status, default));
        Assert.Equal(10, images.Get("fatal")!.Bgra.Span[0]);
    }

    [Fact]
    public void A_calibration_saved_while_the_game_is_minimized_is_found()
    {
        using var images = Create();
        _window.Update(new GameWindowState(GameWindowStatus.Minimized, new AppRect(0, 0, 1280, 720)));
        TemplateImageData? seen = null;
        images.Changed += (_, _) => seen = images.Get("fatal");

        SaveProfile(1280, 720, "default", "fatal", 10);
        images.NotifyProfileChanged();

        Assert.NotNull(seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Has_nothing_until_the_game_has_been_visible_once(bool closed)
    {
        var status = closed ? GameWindowStatus.NotFound : GameWindowStatus.Minimized;
        SaveProfile(1280, 720, "default", "fatal", 10);
        _window.Update(new GameWindowState(status, default));
        using var images = Create();
        var raised = 0;
        images.Changed += (_, _) => raised++;

        Assert.Null(images.Get("fatal"));

        _window.Update(Visible(1280, 720));
        Assert.Equal(1, raised);
        Assert.NotNull(images.Get("fatal"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Uses_the_size_of_an_earlier_run_until_the_game_is_visible(bool closed)
    {
        SaveProfile(1280, 720, "default", "fatal", 10);
        SaveProfile(1920, 1080, "default", "fatal", 20);
        _window.Update(new GameWindowState(closed ? GameWindowStatus.NotFound : GameWindowStatus.Minimized, default));
        using var images = new ProfileTemplateImages(_store, () => _uiScale, _window, new PixelSize(1920, 1080));
        var raised = 0;
        images.Changed += (_, _) => raised++;

        Assert.Equal(20, images.Get("fatal")!.Bgra.Span[0]);

        _window.Update(Visible(1280, 720));
        Assert.Equal(1, raised);
        Assert.Equal(10, images.Get("fatal")!.Bgra.Span[0]);
    }

    [Fact]
    public void Uses_the_profile_for_the_current_client_size_and_ui_size()
    {
        SaveProfile(1280, 720, "default", "fatal", 10);
        SaveProfile(1920, 1080, "default", "fatal", 20);
        SaveProfile(1920, 1080, "ideal", "fatal", 30);
        using var images = Create();

        _window.Update(Visible(1920, 1080));
        Assert.Equal(20, images.Get("fatal")!.Bgra.Span[0]);

        _uiScale = "ideal";
        Assert.Equal(30, images.Get("fatal")!.Bgra.Span[0]);
    }

    [Fact]
    public void Raises_changed_when_a_profile_is_saved_or_the_client_size_changes_but_not_on_a_move()
    {
        using var images = Create();
        var raised = 0;
        images.Changed += (_, _) => raised++;

        images.NotifyProfileChanged();
        Assert.Equal(1, raised);

        _window.Update(new GameWindowState(GameWindowStatus.Visible, new AppRect(50, 50, 1280, 720)));
        Assert.Equal(1, raised);

        _window.Update(Visible(1920, 1080));
        Assert.Equal(2, raised);
    }

    [Fact]
    public void A_corrupt_profile_gives_null_instead_of_throwing()
    {
        SaveProfile(1280, 720, "default", "fatal", 10);
        File.WriteAllText(Path.Combine(_store.DirectoryFor(new ProfileKey(new PixelSize(1280, 720), "default")), "profile.json"), "{ not json");
        using var images = Create();

        Assert.Null(images.Get("fatal"));
    }

    private ProfileTemplateImages Create() => new(_store, () => _uiScale, _window);

    private static GameWindowState Visible(int width, int height) =>
        new(GameWindowStatus.Visible, new AppRect(0, 0, width, height));

    private void SaveProfile(int width, int height, string uiScale, string templateId, byte blue)
    {
        var key = new ProfileKey(new PixelSize(width, height), uiScale);
        var pixels = new byte[4 * 4 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = blue;
            pixels[i + 3] = 255;
        }
        var bar = new CalRect(0, 0, 100, 20);
        var template = new IconTemplate(
            templateId, templateId, [KnownRegions.BuffBar], new CalRect(0, 0, 4, 4), new TemplateImage(4, 4, pixels));
        _store.Save(new CalibrationProfile(
            key, new PixelSize(4, 4), new Dictionary<string, CalRect> { [KnownRegions.BuffBar] = bar }, [template]));
    }
}
