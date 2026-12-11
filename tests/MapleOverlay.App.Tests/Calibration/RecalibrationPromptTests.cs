using System.IO;
using MapleOverlay.App.Calibration;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Calibration;

public sealed class RecalibrationPromptTests : IDisposable
{
    private static readonly CalibrationRequirements Needs = new(
        [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
        [new IconRequirement("fatal", "Fatal", [KnownRegions.BuffBar])]);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
    private readonly InMemorySettingsSection _settings = new("calibration");
    private readonly List<string> _questions = [];
    private CalibrationRequirements _requirements = Needs;
    private bool _answer;
    private int _opened;
    private readonly RecalibrationPrompt _prompt;
    private readonly CalibrationProfileStore _store;

    public RecalibrationPromptTests()
    {
        _store = new CalibrationProfileStore(_root);
        _prompt = new RecalibrationPrompt(_store, _settings, () => _requirements, q => { _questions.Add(q); return _answer; }, () => _opened++);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private void SaveProfile(PixelSize size, string uiScale)
    {
        var icon = new PixelRect(12, 12, 20, 20);
        _store.Save(new CalibrationProfile(
            new ProfileKey(size, uiScale), new PixelSize(20, 20),
            new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(10, 10, 300, 40) },
            [new IconTemplate("fatal", "Fatal", [KnownRegions.BuffBar], icon, TemplateImage.FromFrame(
                new MapleOverlay.Core.Detection.CapturedFrame(20, 20, 80, new byte[1600], TimeSpan.Zero), new PixelRect(0, 0, 20, 20)))]));
    }

    [Fact]
    public void Asks_on_first_run_and_opens_the_wizard_on_yes()
    {
        _answer = true;

        Assert.True(_prompt.Check(new PixelSize(1920, 1080)));

        Assert.Single(_questions);
        Assert.Contains("1920x1080", _questions[0]);
        Assert.Equal(1, _opened);
    }

    [Fact]
    public void Declining_does_not_open_the_wizard_and_the_same_size_is_not_asked_again()
    {
        _answer = false;

        Assert.True(_prompt.Check(new PixelSize(1920, 1080)));
        Assert.False(_prompt.Check(new PixelSize(1920, 1080)));

        Assert.Equal(0, _opened);
        Assert.Single(_questions);
    }

    [Fact]
    public void A_resolution_change_asks_again_and_says_so()
    {
        SaveProfile(new PixelSize(1920, 1080), "default");

        Assert.False(_prompt.Check(new PixelSize(1920, 1080)));
        Assert.True(_prompt.Check(new PixelSize(2560, 1440)));

        Assert.Contains("now 2560x1440", _questions.Single());
    }

    [Theory]
    [InlineData("default-filtered")]
    [InlineData("ideal")]
    public void At_720p_a_different_ui_size_does_not_ask(string saved)
    {
        SaveProfile(new PixelSize(1280, 720), saved);

        Assert.False(_prompt.Check(new PixelSize(1280, 720))); // settings say "default"
        Assert.Empty(_questions);
    }

    [Fact]
    public void Does_not_ask_when_no_enabled_module_needs_calibration()
    {
        _requirements = CalibrationRequirements.None;

        Assert.False(_prompt.Check(new PixelSize(1920, 1080)));
    }

    [Fact]
    public void Enabling_a_module_with_new_needs_asks_again_for_the_same_size()
    {
        SaveProfile(new PixelSize(1920, 1080), "default");
        Assert.False(_prompt.Check(new PixelSize(1920, 1080)));

        _requirements = CalibrationRequirementsCollector.Merge(
        [
            Needs,
            new CalibrationRequirements([new RegionRequirement(KnownRegions.Quickslots, "Quickslots")], []),
        ]);

        Assert.True(_prompt.Check(new PixelSize(1920, 1080)));
        Assert.Contains("more calibration", _questions.Single());
    }

    [Fact]
    public void Ignores_a_zero_size()
    {
        Assert.False(_prompt.Check(default));
    }
}
