using System.IO;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;
using AppRect = MapleOverlay.App.Overlay.PixelRect;
using CalRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Tests;

/// <summary>The skill notifier on the real template images: minimizing must not make a skill read as uncalibrated.</summary>
public class SkillNotifierWhileMinimizedTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Changing_a_setting_keeps_the_skill_calibrated(bool closed)
    {
        var status = closed ? GameWindowStatus.NotFound : GameWindowStatus.Minimized;
        var window = new StubGameWindowTracker(new GameWindowState(GameWindowStatus.Visible, new AppRect(0, 0, 1280, 720)));
        var store = new CalibrationProfileStore(_root);
        using var images = new ProfileTemplateImages(store, () => "default", window);
        var module = new SkillNotifierModule();
        var skill = module.Settings.AddSkill("Skill")!;
        SaveProfile(store, skill.Id);
        var saved = new InMemorySettingsSection();
        saved.Set(module.Settings);
        module = new SkillNotifierModule();
        module.Initialize(new ModuleContext(
            new EventBus(new ManualUiDispatcher()), new FakeClock(), saved, new FakeAlertServices(), images));
        skill = Assert.Single(module.Settings.Skills);
        Assert.True(skill.IsCalibrated);

        window.Update(new GameWindowState(status, default));
        skill.ShowBanner = !skill.ShowBanner;

        Assert.True(skill.IsCalibrated);
    }

    private static void SaveProfile(CalibrationProfileStore store, string skillId)
    {
        var pixels = new byte[4 * 4 * 4];
        var cell = new CalRect(0, 0, 4, 4);
        var template = new IconTemplate(skillId, "Skill", [KnownRegions.Quickslots], cell, new TemplateImage(4, 4, pixels));
        store.Save(new CalibrationProfile(
            new ProfileKey(new PixelSize(1280, 720), "default"),
            new PixelSize(4, 4),
            new Dictionary<string, CalRect> { [KnownRegions.Quickslots] = new CalRect(0, 0, 100, 40) },
            [template]));
    }
}
