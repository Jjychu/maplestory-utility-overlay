using System.IO;
using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.App.Calibration;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Calibration;

public sealed class CalibrationWizardWindowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static readonly CalibrationRequirements Needs = new(
        [new RegionRequirement(KnownRegions.BuffBar, "Buff Bar")],
        [new IconRequirement("fatal", "Fatal", [KnownRegions.BuffBar])]);

    private sealed class FailingSource : IScreenshotSource
    {
        public Task<TemplateImage> GrabGameAsync(CancellationToken cancellationToken) =>
            throw new ScreenshotException("no game");
    }

    private sealed class StreamingSource : IScreenshotSource, IFrameStreamSource
    {
        public Task<TemplateImage> GrabGameAsync(CancellationToken cancellationToken) =>
            throw new ScreenshotException("no game");

        public IDisposable Start(Action<MapleOverlay.Core.Detection.CapturedFrame> onFrame)
        {
            for (var i = 0; i < 3; i++)
            {
                var pixels = new byte[320 * 180 * 4];
                Array.Fill(pixels, (byte)(10 * (i + 1)));
                onFrame(new MapleOverlay.Core.Detection.CapturedFrame(320, 180, 320 * 4, pixels, TimeSpan.FromMilliseconds(i * 66)));
            }
            return new Nothing();
        }

        private sealed class Nothing : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    [Fact]
    public void Adjust_in_game_hides_the_wizard_and_coming_back_keeps_the_step_and_takes_a_new_screenshot()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new StreamingSource())
                { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowInTaskbar = false, ShowActivated = false, AskUnsaved = () => 0 }; // never centred on screen, and no "unsaved changes" prompt on Close
            window.Show();
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            session.SetBox(new PixelRect(10, 10, 200, 30));
            session.Next();
            window.Refresh();
            var adjust = (Button)window.FindName("AdjustButton");
            Assert.True(adjust.IsEnabled);
            Assert.False(window.IsAdjusting);

            adjust.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.True(window.IsAdjusting);
            Assert.False(window.IsVisible); // shrunk to the small bar over the game
            Assert.False(adjust.IsEnabled);

            window.EndAdjust(); // "Back to Wizard"

            Assert.False(window.IsAdjusting);
            Assert.True(window.IsVisible);
            Assert.Equal(1, session.CurrentIndex); // the same step
            Assert.Equal(new PixelRect(10, 10, 200, 30), session.BoxAt(0)); // what was drawn is kept
            window.Close();
        });
    }

    [Fact]
    public void The_menu_tips_fine_tune_and_the_checklists_groups_close_with_the_next_click() => StaThread.Run(() =>
    {
        var window = new CalibrationWizardWindow(
            new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new StreamingSource())
            { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowInTaskbar = false, ShowActivated = false, AskUnsaved = () => 0 };
        window.Show();
        window.UseScreenshot(Screenshot(), "Test");
        foreach (var (button, popup) in new[] { ("MoreButton", "MoreMenu"), ("TipsBox", "TipsPopup"), ("FineTune", "FineTunePopup") })
        {
            Clicks.Toggle(window, () => (Button)window.FindName(button), () => ((Popup)window.FindName(popup)).IsOpen);
        }
        Clicks.Toggle(window, () => ((Panel)window.FindName("Checklist")).Children.OfType<Button>().First());
        window.Close();
    });

    [Fact]
    public void Adjust_in_game_is_off_when_the_source_cannot_bring_the_game_forward()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");

            Assert.False(((Button)window.FindName("AdjustButton")).IsEnabled);
            window.BeginAdjust();
            Assert.False(window.IsAdjusting);
        });
    }

    [Fact]
    public void Record_then_stop_shows_the_scrubber_and_uses_the_recorded_frame_for_the_icon()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new StreamingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var panel = (StackPanel)window.FindName("RecordPanel");
            Assert.Equal(Visibility.Collapsed, panel.Visibility); // region step

            session.SetBox(new PixelRect(10, 10, 200, 30));
            session.Next();
            window.Refresh();
            Assert.Equal(Visibility.Visible, panel.Visibility);

            ((Button)window.FindName("RecordButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            ((Button)window.FindName("StopButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.Equal(Visibility.Visible, ((StackPanel)window.FindName("ScrubPanel")).Visibility);
            Assert.True(session.HasIconSource);
            session.SetBox(new PixelRect(14, 14, 16, 16));
            session.Next();
            Assert.Equal(30, session.BuildProfile().FindTemplate("fatal")!.Image.Pixels.Span[0]); // newest frame
        });
    }

    /// <summary>A shown window (off screen) on the icon step, with three recorded frames to pick from.</summary>
    private CalibrationWizardWindow WithRecording()
    {
        var window = new CalibrationWizardWindow(
            new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new StreamingSource())
            { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowInTaskbar = false, ShowActivated = false, AskUnsaved = () => 0 };
        window.Show();
        window.UseScreenshot(Screenshot(), "Test");
        window.Session!.SetBox(new PixelRect(10, 10, 200, 60));
        window.Session.Next();
        window.Refresh();
        ((Button)window.FindName("RecordButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        ((Button)window.FindName("StopButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.UpdateLayout();
        return window;
    }

    [Fact]
    public void The_recording_has_a_plain_slider_over_its_frames_that_starts_on_the_newest()
    {
        StaThread.Run(() =>
        {
            var window = WithRecording();
            var slider = Assert.IsType<Slider>(window.FindName("ScrubFrame"));
            var label = (TextBlock)window.FindName("ScrubLabel");
            var back = (Button)window.FindName("StepLeftButton");
            var forward = (Button)window.FindName("StepRightButton");

            Assert.Equal((1, 3, 3), (slider.Minimum, slider.Maximum, slider.Value));
            Assert.Equal("Frame", AutomationProperties.GetName(slider));
            Assert.Equal("Frame 3 of 3, the last one", label.Text);
            Assert.False(forward.IsEnabled);

            slider.Value = 1; // dragged to the start
            Assert.StartsWith("Frame 1 of 3, ", label.Text, StringComparison.Ordinal);
            Assert.False(back.IsEnabled);

            forward.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(2, slider.Value);
            Assert.StartsWith("Frame 2 of 3, ", label.Text, StringComparison.Ordinal);

            window.Session!.SetBox(new PixelRect(14, 14, 16, 16));
            window.Session.Next();
            Assert.Equal(20, window.Session.BuildProfile().FindTemplate("fatal")!.Image.Pixels.Span[0]); // the second frame
            window.Close();
        });
    }

    [Fact]
    public void Arrow_keys_pick_the_frame_on_the_slider_and_move_the_box_elsewhere()
    {
        StaThread.Run(() =>
        {
            var window = WithRecording();
            var slider = (Slider)window.FindName("ScrubFrame");
            var session = window.Session!;
            session.SetBox(new PixelRect(40, 30, 16, 16));
            window.Refresh();
            void Press(UIElement on, Key key)
            {
                foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                {
                    var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = routed };
                    on.RaiseEvent(e);
                    if (e.Handled)
                    {
                        return;
                    }
                }
            }

            Assert.True(slider.Focus());
            Press(slider, Key.Left);
            Assert.Equal(2, slider.Value);
            Press(slider, Key.Right);
            Assert.Equal(3, slider.Value);
            Assert.Equal(new PixelRect(40, 30, 16, 16), session.CurrentBox);

            var next = (Button)window.FindName("NextButton");
            Assert.True(next.Focus());
            Press(next, Key.Left);
            Assert.Equal(3, slider.Value);
            Assert.Equal(new PixelRect(39, 30, 16, 16), session.CurrentBox);
            window.Close();
        });
    }

    [Fact]
    public void The_icon_step_starts_at_the_expected_size_and_arrows_nudge_the_box()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var readout = (TextBlock)window.FindName("SizeReadout");
            session.SetBox(new PixelRect(10, 10, 200, 60));
            session.Next();
            window.Refresh();

            Assert.Equal("Expected icon size: 32 × 32 px", readout.Text);
            Assert.Null(session.PlaceIconBox(60, 40));
            window.Refresh();
            Assert.Equal("32 × 32 px (icon size)", readout.Text);

            window.Nudge(1, 0, shift: false);
            Assert.Equal(new PixelRect(45, 24, 32, 32), session.CurrentBox);
            ((ComboBox)window.FindName("EdgeBox")).SelectedIndex = 3; // right edge
            window.Nudge(1, 0, shift: false);
            Assert.Equal(new PixelRect(45, 24, 33, 33), session.CurrentBox);
        });
    }

    [Fact]
    public void The_checklist_marks_what_is_done_and_jumps_to_an_item()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var checklist = (Panel)window.FindName("Checklist");
            session.SetBox(new PixelRect(10, 10, 200, 60));
            session.Next();
            window.Refresh();
            Assert.Equal(["Buff Bar: Ready", "Fatal: Missing"], Rows(checklist));

            Items(checklist).First().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.Equal(0, session.CurrentIndex);
        });
    }

    [Fact]
    public void Undo_puts_one_box_or_all_of_them_back()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var one = (Button)window.FindName("UndoStepButton");
            var all = (Button)window.FindName("UndoAllButton");
            var sizes = (StackPanel)window.FindName("UiScaleBox");
            Assert.False(one.IsEnabled);
            Assert.False(all.IsEnabled);

            session.SetBox(new PixelRect(10, 10, 200, 60));
            session.Next();
            session.SetBox(new PixelRect(14, 14, 20, 20));
            window.Refresh();
            Assert.False(sizes.IsEnabled);

            one.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Null(session.CurrentBox);
            Assert.NotNull(session.BoxAt(0));

            all.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Null(session.BoxAt(0));
            Assert.True(sizes.IsEnabled);
            Assert.False(all.IsEnabled);
        });
    }

    [Fact]
    public void Review_and_save_stays_outside_the_scrolling_list_and_opens_the_review()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var checklist = (Panel)window.FindName("Checklist");

            var review = Assert.IsType<Button>(((ContentControl)window.FindName("ReviewHost")).Content);

            Assert.Equal("Review and Save", review.Content);
            Assert.DoesNotContain(review, checklist.Children.OfType<Button>()); // not scrolled away with the items
            Assert.False(session.IsReview);
            review.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(session.IsReview);
        });
    }

    [Fact]
    public void An_icon_scaled_from_another_size_is_labelled_scaled_everywhere()
    {
        // 640x360 and 320x180 have the same UI scale (1), so the icon is copied across.
        var store = new CalibrationProfileStore(_root);
        store.Save(new CalibrationProfile(
            new ProfileKey(new PixelSize(640, 360), "default"), new PixelSize(4, 4),
            new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(300, 0, 300, 100) },
            [new IconTemplate("fatal", "Fatal", [KnownRegions.BuffBar], new PixelRect(310, 10, 4, 4), new TemplateImage(4, 4, new byte[64]))]));

        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(store, new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var checklist = (Panel)window.FindName("Checklist");
            session.SetBox(new PixelRect(10, 10, 200, 60));
            session.Next(); // passes over the scaled icon to the review
            window.Refresh();

            Assert.Equal(["Buff Bar: Ready", "Fatal: Scaled"], Rows(checklist));
            var item = Items(checklist).ElementAt(1);
            Assert.Contains("scaled from your 640x360", (string)item.ToolTip);

            item.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); // go to the icon's own step
            Assert.EndsWith("(scaled)", ((TextBlock)window.FindName("StepTitle")).Text);
            Assert.Contains("SCALED: this icon is scaled from your 640x360", ((TextBlock)window.FindName("StepText")).Text);

            session.GoTo(session.Steps.Count);
            window.Refresh();
            Assert.Contains("Scaled from your calibrations at other sizes", ((TextBlock)window.FindName("StepText")).Text);
        });
    }

    /// <summary>The items of every group's dropdown, in order.</summary>
    private static IEnumerable<Button> Items(Panel checklist) => checklist.Children.OfType<System.Windows.Controls.Primitives.Popup>()
        .SelectMany(p => ((Panel)((ScrollViewer)((Border)p.Child).Child).Content).Children.OfType<Button>());

    private static List<string> Rows(Panel checklist) => Items(checklist)
        .Select(b => b.Content is DockPanel row
            ? string.Join(": ", row.Children.OfType<TextBlock>().Reverse().Select(t => t.Text))
            : (string)b.Content)
        .ToList();

    private static TemplateImage Screenshot() => new(320, 180, new byte[320 * 180 * 4]);

    [Fact]
    public void Walks_the_steps_and_saves_a_profile_to_the_store()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection("calibration");
            var store = new CalibrationProfileStore(_root);
            var window = new CalibrationWizardWindow(store, settings, () => Needs, new FailingSource());
            CalibrationProfile? saved = null;
            window.Saved += (_, p) => saved = p;
            var next = (Button)window.FindName("NextButton");
            var steps = (StackPanel)window.FindName("StepPanel");
            Assert.Equal(Visibility.Collapsed, steps.Visibility);

            window.UseScreenshot(Screenshot(), "Test");
            Assert.Equal(Visibility.Visible, steps.Visibility);
            var session = window.Session!;
            Assert.False(next.IsEnabled); // nothing drawn yet

            session.SetBox(new PixelRect(10, 10, 200, 30));
            session.Next();
            session.SetBox(new PixelRect(14, 14, 20, 20)); // fatal icon: its size is the icon size
            session.Next();
            Assert.True(session.IsReview);
            window.Refresh();

            Assert.Empty(store.ListKeys());
            Assert.Equal("Save", next.Content);
            Assert.True(next.IsEnabled);
            window.Notify = _ => { };
            next.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.NotNull(saved);
            var loaded = store.Load(new ProfileKey(new PixelSize(320, 180), "default"))!;
            Assert.Equal(new PixelSize(20, 20), loaded.IconSize);
            Assert.NotNull(loaded.FindTemplate("fatal"));
            Assert.Equal("default", settings.Get<CalibrationSettings>().UiScale);
        });
    }

    private static (CalibrationWizardWindow Window, CalibrationProfileStore Store, List<string> Asked, Func<int> Answer) UnsavedSetup(
        CalibrationProfileStore store, Func<int> answer)
    {
        var window = new CalibrationWizardWindow(store, new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
        window.UseScreenshot(Screenshot(), "Test");
        window.Notify = _ => { };
        window.Session!.SetBox(new PixelRect(10, 10, 200, 30));
        window.Session.Next();
        window.Session.SetBox(new PixelRect(14, 14, 20, 20));
        var asked = new List<string>();
        window.AskUnsaved = () =>
        {
            asked.Add("asked");
            return answer();
        };
        return (window, store, asked, answer);
    }

    [Fact]
    public void Closing_with_unsaved_changes_asks_and_keep_working_leaves_it_open()
    {
        StaThread.Run(() =>
        {
            var (window, store, asked, _) = UnsavedSetup(new CalibrationProfileStore(_root), () => -1);
            var closed = false;
            window.Closed += (_, _) => closed = true;

            window.Close();

            Assert.Single(asked);
            Assert.False(closed);
            Assert.Empty(store.ListKeys());
            window.AskUnsaved = () => 0;
            window.Close();
            Assert.True(closed);
            Assert.Empty(store.ListKeys()); // discarded
        });
    }

    [Fact]
    public void Closing_with_unsaved_changes_can_save_them_first()
    {
        StaThread.Run(() =>
        {
            var (window, store, asked, _) = UnsavedSetup(new CalibrationProfileStore(_root), () => 1);
            var closed = false;
            window.Closed += (_, _) => closed = true;

            window.Close();

            Assert.Single(asked);
            Assert.True(closed);
            Assert.NotNull(store.Load(new ProfileKey(new PixelSize(320, 180), "default")));
        });
    }

    [Fact]
    public void Closing_without_changes_does_not_ask()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var asked = false;
            window.AskUnsaved = () =>
            {
                asked = true;
                return 0;
            };

            window.Close();

            Assert.False(asked);
        });
    }

    [Fact]
    public void The_review_button_opens_the_review_and_a_second_click_on_it_saves()
    {
        StaThread.Run(() =>
        {
            var (window, store, _, _) = UnsavedSetup(new CalibrationProfileStore(_root), () => 0);
            var review = (Button)((ContentControl)window.FindName("ReviewHost")).Content;
            Assert.Equal("Review and Save", review.Content);

            review.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.True(window.Session!.IsReview);
            Assert.Empty(store.ListKeys());
            var again = (Button)((ContentControl)window.FindName("ReviewHost")).Content;
            Assert.Equal("Save", again.Content);
            again.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.NotNull(store.Load(new ProfileKey(new PixelSize(320, 180), "default")));
        });
    }

    [Fact]
    public void Saves_part_of_a_calibration_and_says_what_is_still_to_do()
    {
        StaThread.Run(() =>
        {
            var store = new CalibrationProfileStore(_root);
            var window = new CalibrationWizardWindow(
                store, new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            var message = "";
            window.Notify = m => message = m;
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var next = (Button)window.FindName("NextButton");

            session.GoTo(session.Steps.Count);
            window.Refresh();
            Assert.False(next.IsEnabled); // nothing to save yet

            session.GoTo(0);
            session.SetBox(new PixelRect(10, 10, 200, 30));
            session.GoTo(session.Steps.Count);
            window.Refresh();
            Assert.True(next.IsEnabled);
            Assert.Contains("Still to do: Fatal", ((TextBlock)window.FindName("StepText")).Text);
            next.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.Contains("Still to do: Fatal", message);
            var saved = store.Load(new ProfileKey(new PixelSize(320, 180), "default"))!;
            Assert.True(saved.Regions.ContainsKey(KnownRegions.BuffBar));
            Assert.Empty(saved.Templates);
        });
    }

    /// <summary>A feature with one buff icon switched on and one switched off.</summary>
    private sealed class TwoBuffs : IFeatureModule
    {
        public string Id => "two-buffs";

        public string DisplayName => "Two Buffs";

        public CalibrationRequirements CalibrationRequirements => Offer("on");

        public CalibrationRequirements RequestableCalibration => Offer("on", "off");

        private static CalibrationRequirements Offer(params string[] ids) => new(
            [new RegionRequirement(KnownRegions.BuffBar, "Buff Bar")],
            ids.Select(id => new IconRequirement(id, $"{id} Icon", [KnownRegions.BuffBar])));

        public void Initialize(IModuleContext context)
        {
        }

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public object? CreateWidget() => null;

        public object? CreateSettingsView() => null;
    }

    [Theory]
    [InlineData(true, false)] // the wizard is opened by the button
    [InlineData(true, true)] // the feature itself is off
    [InlineData(false, false)] // the wizard was already open
    public void A_calibrate_button_opens_at_its_icon_even_when_nothing_uses_it(bool beforeScreenshot, bool featureOff)
    {
        StaThread.Run(() =>
        {
            string? requested = null;
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"),
                () => WizardRequirements.For([new TwoBuffs()], _ => !featureOff, requested), new FailingSource());
            if (!beforeScreenshot)
            {
                window.UseScreenshot(Screenshot(), "Test");
            }

            requested = "off";
            window.StartAt("off", redraw: false);
            if (beforeScreenshot)
            {
                window.UseScreenshot(Screenshot(), "Test");
            }

            var session = window.Session!;
            Assert.Equal("off", session.CurrentStep!.Id); // not the Buff Bar step
            Assert.Equal(featureOff, session.CurrentStep.IsOptional);
            window.Close();
        });
    }

    [Fact]
    public void A_calibrate_button_says_so_when_the_open_run_has_no_step_for_its_icon()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource())
                { AskUnsaved = () => 0 };
            window.UseScreenshot(Screenshot(), "Test");
            window.Session!.SetBox(new PixelRect(10, 10, 200, 30));

            window.StartAt("off", redraw: false);

            Assert.Contains("no step for that icon", ((TextBlock)window.FindName("SourceStatus")).Text);
            Assert.Equal(new PixelRect(10, 10, 200, 30), window.Session.BoxAt(0));
            window.Close();
        });
    }

    [Fact]
    public void Shows_the_ui_size_choices_and_remembers_the_saved_one()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection("calibration");
            settings.Set(new CalibrationSettings { UiScale = "ideal" });
            var window = new CalibrationWizardWindow(new CalibrationProfileStore(_root), settings, () => Needs, new FailingSource());
            var choices = ((StackPanel)window.FindName("UiScaleBox")).Children.OfType<RadioButton>().ToList();

            Assert.Equal(["Default", "Ideal"], choices.Select(c => (string)c.Content));
            Assert.Equal("ideal", choices.Single(c => c.IsChecked == true).Tag);
            window.Close();
        });
    }

    [Fact]
    public void Nothing_to_calibrate_hides_the_steps()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection(), () => CalibrationRequirements.None, new FailingSource());

            window.UseScreenshot(Screenshot(), "Test");

            Assert.Equal(Visibility.Collapsed, ((StackPanel)window.FindName("StepPanel")).Visibility);
            window.Close();
        });
    }
}
