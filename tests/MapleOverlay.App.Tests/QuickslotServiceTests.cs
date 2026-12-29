using System.IO;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Quickslots;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.TestSupport;
using ScreenRect = MapleOverlay.App.Overlay.PixelRect;

namespace MapleOverlay.App.Tests;

public sealed class QuickslotServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-qs-" + Guid.NewGuid().ToString("N"));
    private readonly StubGameWindowTracker _window = new(Visible(1280, 720));
    private readonly QuickslotService _service;
    private int _changes;

    public QuickslotServiceTests()
    {
        _service = new QuickslotService(
            new InMemorySettingsSection(), new InMemorySettingsSection(), new CalibrationProfileStore(_root),
            _window, new NoScreenshots());
        _service.Changed += (_, _) => _changes++;
    }

    public void Dispose()
    {
        _service.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Nothing_is_known_until_the_bar_is_confirmed()
    {
        Assert.False(_service.IsSetUp);
        Assert.Null(_service.Cell(new QuickslotSlot(0, 0)));
    }

    [Fact]
    public void The_ui_size_is_the_one_of_the_earlier_runs_resolution_until_the_game_is_visible()
    {
        var calibration = new InMemorySettingsSection();
        calibration.Set(new CalibrationSettings { UiScale = "default", UiScaleBySize = new() { ["2560x1440"] = "ideal" } });
        using var service = new QuickslotService(
            new InMemorySettingsSection(), calibration, new CalibrationProfileStore(_root),
            new StubGameWindowTracker(GameWindowState.NotFound), new NoScreenshots(), new PixelSize(2560, 1440));

        Assert.Equal("ideal", service.CurrentUiScale());
    }

    [Fact]
    public void A_confirmed_bar_gives_cells_that_follow_the_window_size()
    {
        _service.Confirm(new QuickslotBarSetup(QuickslotAlignment.Right, 15), "default");

        Assert.Equal(new ClientRect(755, 640, 32, 32), _service.Cell(new QuickslotSlot(0, 0)));
        Assert.Equal(new QuickslotSlot(1, 14), _service.SlotAt(new ClientRect(1245, 675, 32, 32)));

        _window.Update(Visible(1920, 1080));

        Assert.Equal(45, _service.Cell(new QuickslotSlot(0, 0))!.Value.Width);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void A_column_the_bar_does_not_have_has_no_cell()
    {
        _service.Confirm(new QuickslotBarSetup(QuickslotAlignment.Left, 8), "default");

        Assert.Equal(8, _service.Columns);
        Assert.Null(_service.Cell(new QuickslotSlot(0, 8)));
    }

    [Fact]
    public void A_drawn_box_overrides_the_grid_until_the_bar_is_confirmed_again()
    {
        var store = new CalibrationProfileStore(_root);
        store.Save(new CalibrationProfile(
            new ProfileKey(new PixelSize(1280, 720), "default"), new PixelSize(32, 32),
            new Dictionary<string, MapleOverlay.Calibration.PixelRect> { [KnownRegions.QuickslotGrid] = new(100, 100, 277, 67) },
            []));
        _service.NotifyChanged();
        Assert.Equal(new ClientRect(100, 100, 32, 32), _service.Cell(new QuickslotSlot(0, 0)));
        Assert.Equal(8, _service.Columns);

        _service.Confirm(new QuickslotBarSetup(QuickslotAlignment.Right, 15), "default");

        Assert.Equal(new ClientRect(755, 640, 32, 32), _service.Cell(new QuickslotSlot(0, 0)));
    }

    private static GameWindowState Visible(int width, int height) =>
        new(GameWindowStatus.Visible, new ScreenRect(0, 0, width, height));

    private sealed class NoScreenshots : IScreenshotSource
    {
        public Task<TemplateImage> GrabGameAsync(CancellationToken cancellationToken) =>
            throw new ScreenshotException("no game");
    }
}
