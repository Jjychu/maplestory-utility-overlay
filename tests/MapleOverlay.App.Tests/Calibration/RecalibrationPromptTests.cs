using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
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
    private readonly InMemorySettingsSection _promptSettings = new(RecalibrationPromptSettings.SectionKey);
    private bool _dontAskAgain;
    private readonly List<string> _questions = [];
    private CalibrationRequirements _requirements = Needs;
    private bool _answer;
    private int _opened;
    private readonly RecalibrationPrompt _prompt;
    private readonly CalibrationProfileStore _store;

    public RecalibrationPromptTests()
    {
        _store = new CalibrationProfileStore(_root);
        _prompt = new RecalibrationPrompt(
            _store, _settings, _promptSettings, () => _requirements,
            q => { _questions.Add(q); return new CalibrationPromptAnswer(_answer, _dontAskAgain); },
            () => _opened++);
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
    public void A_barely_recognised_scaled_icon_offers_to_calibrate_once()
    {
        _answer = true;
        var size = new PixelSize(2560, 1440);

        Assert.True(_prompt.CheckWeakMatch(size, "fatal", "Fatal"));
        Assert.False(_prompt.CheckWeakMatch(size, "fatal", "Fatal")); // not again this run

        var question = Assert.Single(_questions);
        Assert.Contains("Fatal", question);
        Assert.Contains("2560x1440", question);
        Assert.Contains("scaled", question);
        Assert.Equal(1, _opened);
        Assert.True(_prompt.CheckWeakMatch(size, "summon-janus", "Janus")); // another icon asks for itself
    }

    [Fact]
    public void Declining_a_weak_match_question_opens_nothing()
    {
        _answer = false;

        Assert.True(_prompt.CheckWeakMatch(new PixelSize(2560, 1440), "fatal", "Fatal"));

        Assert.Equal(0, _opened);
    }

    [Fact]
    public void A_silenced_size_or_a_switched_off_prompt_is_not_asked_about_a_weak_match()
    {
        var size = new PixelSize(2560, 1440);
        var settings = _promptSettings.Get<RecalibrationPromptSettings>();
        settings.Silence(size);
        _promptSettings.Set(settings);
        Assert.False(_prompt.CheckWeakMatch(size, "fatal", "Fatal"));

        settings = new RecalibrationPromptSettings { Enabled = false };
        _promptSettings.Set(settings);
        Assert.False(_prompt.CheckWeakMatch(new PixelSize(1920, 1080), "fatal", "Fatal"));
        Assert.Empty(_questions);
    }

    [Fact]
    public void Dont_ask_again_on_a_weak_match_question_silences_the_size()
    {
        _dontAskAgain = true;
        var size = new PixelSize(2560, 1440);

        Assert.True(_prompt.CheckWeakMatch(size, "fatal", "Fatal"));

        Assert.True(_promptSettings.Get<RecalibrationPromptSettings>().IsSilenced(size));
        Assert.False(_prompt.CheckWeakMatch(size, "summon-janus", "Janus"));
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
    public void A_switch_of_ui_size_asks_again_after_declining()
    {
        var size = new PixelSize(1920, 1080);
        Assert.True(_prompt.Check(size));

        Assert.True(_prompt.Check(size, askAgain: true));
        Assert.Equal(2, _questions.Count);
        Assert.False(_prompt.Check(size)); // but not for a mere window event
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

    [Theory]
    [InlineData(1024, 768)]
    [InlineData(800, 600)]
    [InlineData(1920, 1080)]
    public void Every_uncalibrated_size_asks_and_nothing_is_silenced_without_the_tick(int width, int height)
    {
        _answer = false;

        Assert.True(_prompt.Check(new PixelSize(width, height)));
        Assert.Empty(_promptSettings.Get<RecalibrationPromptSettings>().SilencedSizes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dont_ask_again_silences_that_size_only_and_is_saved(bool calibrate)
    {
        _answer = calibrate;
        _dontAskAgain = true;
        Assert.True(_prompt.Check(new PixelSize(1024, 768)));
        Assert.Equal(calibrate ? 1 : 0, _opened);
        Assert.Equal(["1024x768"], _promptSettings.Get<RecalibrationPromptSettings>().SilencedSizes);

        // A new prompt stands for the next run: the saved size stays quiet, another size still asks.
        var next = new RecalibrationPrompt(
            _store, _settings, _promptSettings, () => _requirements,
            _ => new CalibrationPromptAnswer(false, false), () => { });
        Assert.False(next.Check(new PixelSize(1024, 768)));
        Assert.True(next.Check(new PixelSize(1920, 1080)));
    }

    [Fact]
    public void Forgetting_a_silenced_size_asks_again_in_the_same_run()
    {
        _dontAskAgain = true;
        Assert.True(_prompt.Check(new PixelSize(1024, 768)));
        Assert.False(_prompt.Check(new PixelSize(1024, 768)));

        _promptSettings.Set(new RecalibrationPromptSettings());

        Assert.True(_prompt.Check(new PixelSize(1024, 768)));
    }

    [Fact]
    public void A_turned_off_prompt_never_asks_and_asks_once_turned_back_on()
    {
        _promptSettings.Set(new RecalibrationPromptSettings { Enabled = false });
        Assert.False(_prompt.Check(new PixelSize(1920, 1080)));
        Assert.Empty(_questions);

        _promptSettings.Set(new RecalibrationPromptSettings());
        Assert.True(_prompt.Check(new PixelSize(1920, 1080)));
    }

    [Fact]
    public void Dialog_starts_unticked_and_answers_with_the_buttons_and_the_box()
    {
        StaThread.Run(() =>
        {
            var click = new RoutedEventArgs(ButtonBase.ClickEvent);
            var dialog = new CalibrationPromptDialog("Calibrate now?");
            Assert.True(dialog.Topmost);
            Assert.False(dialog.DontAskAgain.IsChecked);
            Assert.Equal(new CalibrationPromptAnswer(false, false), dialog.Answer);

            dialog.DontAskAgain.IsChecked = true;
            dialog.Yes.RaiseEvent(click);
            Assert.Equal(new CalibrationPromptAnswer(true, true), dialog.Answer);

            var declined = new CalibrationPromptDialog("Calibrate now?");
            declined.No.RaiseEvent(click);
            Assert.Equal(new CalibrationPromptAnswer(false, false), declined.Answer);
        });
    }

    [Fact]
    public void General_page_switches_the_prompt_off_and_edits_the_silenced_sizes()
    {
        StaThread.Run(() =>
        {
            var section = new InMemorySettingsSection(RecalibrationPromptSettings.SectionKey);
            section.Set(new RecalibrationPromptSettings { SilencedSizes = ["1024x768", "800x600"] });
            var view = new CalibrationPromptSettingsView(section);
            Assert.True(view.AskToCalibrate.IsChecked);
            Assert.Equal(2, view.SilencedList.Children.Count);
            var click = new RoutedEventArgs(ButtonBase.ClickEvent);

            view.AskToCalibrate.IsChecked = false;
            Assert.Equal(CalibrationPromptSettingsView.Suggested, view.NewSize.SelectedItem); // the size to skip comes first
            view.AddSelected();
            // The list offers the game's sizes that aren't silenced yet.
            var offered = view.NewSize.Items.Cast<object>().Select(o => o.ToString()).ToList();
            Assert.Equal(["1280x720", "1920x1080", "1920x1200", "2560x1440"], offered);
            view.NewSize.SelectedIndex = 1;
            view.AddSelected();
            Assert.DoesNotContain("1920x1080", view.NewSize.Items.Cast<object>().Select(o => o.ToString()));

            var saved = section.Get<RecalibrationPromptSettings>();
            Assert.False(saved.Enabled);
            Assert.Equal(["1024x768", "800x600", "1366x768", "1920x1080"], saved.SilencedSizes);

            var remove = ((System.Windows.Controls.Panel)view.SilencedList.Children[0]).Children
                .OfType<System.Windows.Controls.Button>().Single();
            remove.RaiseEvent(click);
            Assert.Equal(3, section.Get<RecalibrationPromptSettings>().SilencedSizes.Count);
        });
    }

    [Fact]
    public void Ignores_a_zero_size()
    {
        Assert.False(_prompt.Check(default));
    }
}
