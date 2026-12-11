using System.IO;
using System.Windows.Controls.Primitives;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Calibration;
using MapleOverlay.Calibration;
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
        [new RegionRequirement(KnownRegions.BuffBar, "Buff bar")],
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
            session.SetBox(new PixelRect(12, 12, 20, 20));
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

    [Fact]
    public void Icon_step_uses_the_fixed_size_box_with_a_magnifier_and_a_draw_freely_switch()
    {
        StaThread.Run(() =>
        {
            var window = new CalibrationWizardWindow(
                new CalibrationProfileStore(_root), new InMemorySettingsSection("calibration"), () => Needs, new FailingSource());
            window.UseScreenshot(Screenshot(), "Test");
            var session = window.Session!;
            var freely = (CheckBox)window.FindName("DrawFreelyBox");
            var magnifier = (FrameworkElement)window.FindName("MagnifierBorder");
            Assert.Equal(Visibility.Collapsed, freely.Visibility); // region step
            session.SetBox(new PixelRect(10, 10, 200, 30));
            session.Next();
            session.SetBox(new PixelRect(12, 12, 20, 20)); // icon size 20x20
            window.Refresh();
            Assert.Equal(Visibility.Visible, magnifier.Visibility);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)window.FindName("EditPanel")).Visibility);
            Assert.Equal("20 x 20 px", ((TextBlock)window.FindName("SizeReadout")).Text);
            session.Next();
            window.Refresh();

            Assert.Equal(Visibility.Visible, freely.Visibility);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)window.FindName("EditPanel")).Visibility);
            Assert.True(session.UsesFixedBox);
            Assert.Null(session.PlaceFixedBox(60, 25));
            window.Refresh();
            Assert.Equal("20 x 20 px (icon size)", ((TextBlock)window.FindName("SizeReadout")).Text);
            freely.IsChecked = true;
            Assert.False(session.UsesFixedBox);
        });
    }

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
            var steps = (GroupBox)window.FindName("StepGroup");
            Assert.Equal(Visibility.Collapsed, steps.Visibility);

            window.UseScreenshot(Screenshot(), "Test");
            Assert.Equal(Visibility.Visible, steps.Visibility);
            var session = window.Session!;
            Assert.False(next.IsEnabled); // nothing drawn yet

            session.SetBox(new PixelRect(10, 10, 200, 30));
            session.Next();
            session.SetBox(new PixelRect(12, 12, 20, 20)); // icon size
            session.Next();
            session.SetBox(new PixelRect(14, 14, 16, 16)); // fatal icon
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

    [Fact]
    public void Shows_the_ui_size_choices_and_remembers_the_saved_one()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection("calibration");
            settings.Set(new CalibrationSettings { UiScale = "ideal" });
            var window = new CalibrationWizardWindow(new CalibrationProfileStore(_root), settings, () => Needs, new FailingSource());
            var combo = (ComboBox)window.FindName("UiScaleBox");

            Assert.Equal(3, combo.Items.Count);
            Assert.Equal("ideal", combo.SelectedItem);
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

            Assert.Equal(Visibility.Collapsed, ((GroupBox)window.FindName("StepGroup")).Visibility);
            window.Close();
        });
    }
}
