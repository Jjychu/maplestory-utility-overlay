using System.IO;
using System.Windows;
using Microsoft.Win32;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Settings;
using System.Windows.Threading;
using TopmostMessageBox = MapleOverlay.App.Overlay.TopmostMessageBox;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The calibration wizard: gets a screenshot of the game (or a PNG from disk), then walks the player through one
/// box per region, the icon-size box and one box per icon that the enabled modules need, and saves the profile.
/// The steps and the profile come from <see cref="CalibrationSession"/>; this window only draws and forwards input.
/// </summary>
internal sealed partial class CalibrationWizardWindow : Window
{
    private readonly CalibrationProfileStore _store;
    private readonly ISettingsSection _settings;
    private readonly Func<CalibrationRequirements> _requirements;
    private readonly IScreenshotSource _screenshots;
    private readonly BoxCanvas _canvas = new();
    private CancellationTokenSource? _grab;
    private TemplateImage? _screenshot;
    private CalibrationSession? _session;
    private double? _manualZoom; // null = fit to the window
    private bool _loading;
    private FrameRecorder? _recorder;
    private IDisposable? _stream;
    private DispatcherTimer? _recordTimer;
    private FrameScrubber? _scrubber;
    private int _clipStepIndex = -1;
    private TemplateImage? _shown;

    public CalibrationWizardWindow(
        CalibrationProfileStore store,
        ISettingsSection settings,
        Func<CalibrationRequirements> requirements,
        IScreenshotSource screenshots)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _requirements = requirements ?? throw new ArgumentNullException(nameof(requirements));
        _screenshots = screenshots ?? throw new ArgumentNullException(nameof(screenshots));
        InitializeComponent();

        _loading = true;
        UiScaleBox.ItemsSource = ProfileResolver.UiScales;
        UiScaleBox.SelectedItem = settings.Get<CalibrationSettings>().ValidUiScale;
        UiScaleBox.SelectionChanged += (_, _) => OnOptionsChanged(this, new RoutedEventArgs());
        _loading = false;

        CanvasHost.Children.Add(_canvas);
        _canvas.BoxDrawn += OnBoxDrawn;
        _canvas.ZoomRequested += (_, delta) => ZoomBy(delta > 0 ? 1.25 : 0.8);
        Closed += (_, _) =>
        {
            _grab?.Cancel();
            StopStream();
        };
    }

    /// <summary>Tells the player something after saving; replaced in tests so no dialog blocks.</summary>
    internal Action<string> Notify { get; set; } = message =>
        TopmostMessageBox.Show(message, "Calibrate", MessageBoxButton.OK, MessageBoxImage.Information);

    /// <summary>Raised after the profile was saved.</summary>
    public event EventHandler<CalibrationProfile>? Saved;

    /// <summary>Test hook: the current session, or null before a screenshot is loaded.</summary>
    internal CalibrationSession? Session => _session;

    /// <summary>Uses <paramref name="screenshot"/> as if it had been captured or loaded.</summary>
    internal void UseScreenshot(TemplateImage screenshot, string sourceDescription)
    {
        _screenshot = screenshot;
        SourceStatus.Text = $"{sourceDescription}: {screenshot.Width}x{screenshot.Height}.";
        ShowImage(screenshot);
        Placeholder.Visibility = Visibility.Collapsed;
        _manualZoom = null;
        if (_session is { } current && current.Steps.Count > 0 && current.ReplaceScreenshot(screenshot))
        {
            // Same client size: keep every box the player drew; templates are re-cropped from this image on save.
            if (HasProgress)
            {
                SourceStatus.Text += " Your drawn boxes were kept; redraw only what you want to change.";
            }
            Refresh();
            ZoomFit();
            return;
        }
        var hadProgress = HasProgress;
        StartSession();
        if (hadProgress)
        {
            SourceStatus.Text += " The size differs from the previous screenshot, so the boxes you drew no longer apply and the wizard started over.";
        }
    }

    private void ShowImage(TemplateImage image)
    {
        if (!ReferenceEquals(_shown, image))
        {
            _shown = image;
            _canvas.Image = BitmapConversion.ToBitmapSource(image);
        }
    }

    private bool IsRecording => _stream is not null;

    private void StopStream()
    {
        _recordTimer?.Stop();
        _recordTimer = null;
        _stream?.Dispose();
        _stream = null;
    }

    private void OnRecord(object sender, RoutedEventArgs e)
    {
        if (_session is not { } session || _screenshots is not IFrameStreamSource source)
        {
            return;
        }
        if (session.RecordingBlockedReason is { } reason)
        {
            RecordStatus.Text = reason;
            return;
        }
        var recorder = new FrameRecorder(session.Screenshot.Size, session.RecordingRegions);
        _recorder = recorder;
        _scrubber = null;
        _clipStepIndex = -1;
        session.SetIconSource(null);
        try
        {
            _stream = source.Start(frame => recorder.Record(frame));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ScreenshotException)
        {
            RecordStatus.Text = "Couldn't start recording: " + ex.Message;
            return;
        }
        _recordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _recordTimer.Tick += (_, _) => UpdateRecordStatus();
        _recordTimer.Start();
        UpdateRecordStatus();
        Refresh();
    }

    private void UpdateRecordStatus()
    {
        if (_recorder is { } recorder)
        {
            RecordStatus.Text = recorder.Count == 0
                ? "Recording... waiting for the game (it must be visible and not minimized)."
                : $"Recording ({recorder.Count} frames kept). Trigger the icon in the game, then press Stop.";
        }
    }

    private void OnStopRecording(object sender, RoutedEventArgs e)
    {
        if (_recorder is not { } recorder || _session is not { } session)
        {
            return;
        }
        StopStream();
        var clip = recorder.Freeze();
        _recorder = null;
        if (clip.Count == 0)
        {
            RecordStatus.Text = "No frames were recorded. Check the game is running and visible, then record again.";
            Refresh();
            return;
        }
        _scrubber = new FrameScrubber(clip);
        _clipStepIndex = session.CurrentIndex;
        ErrorText.Text = "";
        Refresh();
        ApplyScrub();
    }

    private void OnUseScreenshot(object sender, RoutedEventArgs e)
    {
        _session?.SetIconSource(null);
        Refresh();
    }

    private void OnScrubLeft(object sender, RoutedEventArgs e) => MoveScrub(-1);

    private void OnScrubRight(object sender, RoutedEventArgs e) => MoveScrub(1);

    private void MoveScrub(int delta)
    {
        if (_scrubber is { } scrubber)
        {
            scrubber.Step(delta);
            ScrubSlider.Value = scrubber.Index; // raises ValueChanged
        }
    }

    private void OnScrubChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing || _scrubber is not { } scrubber)
        {
            return;
        }
        scrubber.Seek((int)ScrubSlider.Value);
        ApplyScrub();
    }

    /// <summary>Shows the scrubber's frame (over the screenshot) and uses it as this icon step's source image.</summary>
    private void ApplyScrub()
    {
        if (_scrubber is not { } scrubber || _session is not { } session || session.CurrentIndex != _clipStepIndex)
        {
            return;
        }
        session.SetIconSource(scrubber.Compose(session.Screenshot));
        ScrubLabel.Text = scrubber.Label;
        StepLeftButton.IsEnabled = scrubber.CanStepBack;
        StepRightButton.IsEnabled = scrubber.CanStepForward;
        Refresh();
    }

    private string SelectedUiScale => (string?)UiScaleBox.SelectedItem ?? ProfileResolver.UiScales[0];

    private bool HasProgress => _session is { } s && Enumerable.Range(0, s.Steps.Count).Any(i => s.BoxAt(i) is not null);

    private void StartSession()
    {
        if (_screenshot is null)
        {
            return;
        }
        var key = new ProfileKey(_screenshot.Size, SelectedUiScale);
        CalibrationProfile? existing = null;
        try
        {
            existing = ProfileResolver.Find(_store, key);
        }
        catch (CalibrationProfileException)
        {
            // A corrupt profile is simply replaced.
        }

        var requirements = _requirements();
        var hasGaps = existing is not null && !existing.FindGaps(requirements).IsComplete;
        _loading = true;
        OnlyMissingBox.Visibility = hasGaps ? Visibility.Visible : Visibility.Collapsed;
        if (!hasGaps)
        {
            OnlyMissingBox.IsChecked = false;
        }
        else if (_session is null || _session.Key != key)
        {
            OnlyMissingBox.IsChecked = true;
        }
        _loading = false;

        _session = new CalibrationSession(
            _screenshot, SelectedUiScale, requirements, existing, onlyMissing: hasGaps && OnlyMissingBox.IsChecked == true);
        StepGroup.Visibility = Visibility.Visible;
        if (_session.Steps.Count == 0)
        {
            StepGroup.Visibility = Visibility.Collapsed;
            SourceStatus.Text += " Nothing needs calibrating for the modules you have enabled.";
            return;
        }
        Refresh();
        ZoomFit();
    }

    private void OnOptionsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || _screenshot is null)
        {
            return;
        }
        if (HasProgress
            && TopmostMessageBox.Show("Changing this restarts the wizard and discards the boxes you've drawn. Continue?",
                "Calibrate", MessageBoxButton.YesNo, MessageBoxImage.Question, this) != MessageBoxResult.Yes)
        {
            return;
        }
        StartSession();
    }

    private async void OnCapture(object sender, RoutedEventArgs e)
    {
        _grab?.Cancel();
        _grab = new CancellationTokenSource();
        var token = _grab.Token;
        CaptureButton.IsEnabled = false;
        SourceStatus.Text = "Capturing the game...";
        try
        {
            var image = await _screenshots.GrabGameAsync(token);
            UseScreenshot(image, "Captured the game");
        }
        catch (OperationCanceledException)
        {
        }
        catch (ScreenshotException ex)
        {
            SourceStatus.Text = ex.Message;
        }
        finally
        {
            CaptureButton.IsEnabled = true;
        }
    }

    private void OnLoadPng(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PNG screenshot (*.png)|*.png", Title = "Load a screenshot of the game" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        try
        {
            UseScreenshot(ScreenshotFiles.LoadPng(dialog.FileName), "Loaded " + System.IO.Path.GetFileName(dialog.FileName));
        }
        catch (ScreenshotException ex)
        {
            SourceStatus.Text = ex.Message;
        }
    }

    private void OnBoxDrawn(object? sender, PixelRect box)
    {
        if (_session is null || _session.IsReview)
        {
            return;
        }
        ErrorText.Text = _session.SetBox(box) ?? "";
        Refresh();
    }

    private bool _refreshing;

    private void OnElsewhereChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing || _session is null)
        {
            return;
        }
        _session.SetIconFromElsewhere(ElsewhereBox.IsChecked == true);
        ErrorText.Text = "";
        Refresh();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _session?.ClearBox();
        ErrorText.Text = "";
        Refresh();
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (_session?.Back() == true)
        {
            ErrorText.Text = "";
            Refresh();
        }
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_session is null)
        {
            return;
        }
        if (_session.IsReview)
        {
            Save();
            return;
        }
        if (_session.Next())
        {
            ErrorText.Text = "";
            Refresh();
        }
    }

    private void Save()
    {
        if (_session is null)
        {
            return;
        }
        try
        {
            var profile = _session.BuildProfile();
            _store.Save(profile);
            _settings.Set(new CalibrationSettings { UiScale = profile.Key.UiScale });
            Saved?.Invoke(this, profile);
            Notify($"Saved the calibration for {profile.Key.ClientSize} ({profile.Key.UiScale}).");
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CalibrationProfileException or InvalidOperationException)
        {
            ErrorText.Text = "Couldn't save the calibration: " + ex.Message;
        }
    }

    /// <summary>Updates the left panel and the drawn boxes from the session.</summary>
    internal void Refresh()
    {
        if (_session is not { } session)
        {
            return;
        }
        var others = new List<PixelRect>();
        for (var i = 0; i < session.Steps.Count; i++)
        {
            if (i != session.CurrentIndex && session.BoxAt(i) is { } box)
            {
                others.Add(box);
            }
        }
        _canvas.OtherBoxes = others;
        _canvas.CurrentBox = session.CurrentBox;
        UiScaleBox.IsEnabled = !HasProgress;
        OnlyMissingBox.IsEnabled = !HasProgress;
        BackButton.IsEnabled = session.CurrentIndex > 0 && !IsRecording;
        ShowImage(session.CurrentImage);
        RefreshRecordPanel(session);

        if (session.CurrentStep is { } step)
        {
            StepCounter.Text = $"Step {session.CurrentIndex + 1} of {session.Steps.Count}" + (step.IsOptional ? " (optional)" : "");
            StepTitle.Text = step.Title;
            StepText.Text = step.Instructions;
            _refreshing = true;
            ElsewhereBox.Visibility = session.CanTakeIconFromElsewhere ? Visibility.Visible : Visibility.Collapsed;
            ElsewhereBox.IsChecked = session.IsIconFromElsewhere(session.CurrentIndex);
            _refreshing = false;
            ElsewhereNote.Text = CalibrationSteps.ElsewhereNote;
            ElsewhereNote.Visibility = session.IsIconFromElsewhere(session.CurrentIndex) ? Visibility.Visible : Visibility.Collapsed;
            BoxInfo.Text = session.CurrentBox is { } b ? $"Box: {b.Width}x{b.Height} at ({b.X}, {b.Y})" : "No box drawn yet.";
            ClearButton.IsEnabled = session.CurrentBox is not null;
            NextButton.IsEnabled = session.CanAdvance && !IsRecording;
            NextButton.Content = session.CurrentBox is null && step.IsOptional ? "Skip"
                : session.CurrentIndex == session.Steps.Count - 1 ? "Review" : "Next";
            return;
        }

        ElsewhereBox.Visibility = Visibility.Collapsed;
        ElsewhereNote.Visibility = Visibility.Collapsed;
        RecordPanel.Visibility = Visibility.Collapsed;
        var problems = session.FindProblems();
        StepCounter.Text = "Review";
        StepTitle.Text = $"{session.Key.ClientSize}, UI size \"{session.Key.UiScale}\"";
        StepText.Text = string.Join(Environment.NewLine, Enumerable.Range(0, session.Steps.Count).Select(i =>
            $"{session.Steps[i].Title}: " + (session.BoxAt(i) is { } box ? $"{box.Width}x{box.Height} at ({box.X}, {box.Y})" : "skipped")));
        BoxInfo.Text = problems.Count == 0 ? "Everything is set. Saving replaces the saved calibration for this resolution and UI size." : "";
        ErrorText.Text = string.Join(Environment.NewLine, problems);
        ClearButton.IsEnabled = false;
        NextButton.Content = "Save";
        NextButton.IsEnabled = problems.Count == 0;
    }

    private void RefreshRecordPanel(CalibrationSession session)
    {
        var canRecord = session.CanTakeIconFromElsewhere && _screenshots is IFrameStreamSource;
        RecordPanel.Visibility = canRecord ? Visibility.Visible : Visibility.Collapsed;
        if (!canRecord)
        {
            return;
        }
        var blocked = session.RecordingBlockedReason;
        RecordButton.IsEnabled = blocked is null && !IsRecording;
        StopButton.IsEnabled = IsRecording;
        UseScreenshotButton.Visibility = session.HasIconSource ? Visibility.Visible : Visibility.Collapsed;
        var scrubbing = _scrubber is not null && _clipStepIndex == session.CurrentIndex && !IsRecording;
        ScrubPanel.Visibility = scrubbing ? Visibility.Visible : Visibility.Collapsed;
        if (scrubbing && _scrubber is { } scrubber)
        {
            _refreshing = true;
            ScrubSlider.Maximum = Math.Max(0, scrubber.Clip.Count - 1);
            ScrubSlider.Value = scrubber.Index;
            _refreshing = false;
            ScrubLabel.Text = scrubber.Label;
            StepLeftButton.IsEnabled = scrubber.CanStepBack;
            StepRightButton.IsEnabled = scrubber.CanStepForward;
        }
        if (!IsRecording && blocked is not null)
        {
            RecordStatus.Text = blocked;
        }
        else if (!IsRecording && !scrubbing && _recorder is null && RecordStatus.Text.StartsWith("Go back", StringComparison.Ordinal))
        {
            RecordStatus.Text = "";
        }
    }

    private void OnScrollerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_manualZoom is null)
        {
            ZoomFit();
        }
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => ZoomBy(1.25);

    private void OnZoomOut(object sender, RoutedEventArgs e) => ZoomBy(0.8);

    private void OnZoomFit(object sender, RoutedEventArgs e) => ZoomFit();

    private void ZoomBy(double factor)
    {
        _manualZoom = Math.Clamp(_canvas.Zoom * factor, 0.05, 8);
        ApplyZoom(_manualZoom.Value);
    }

    private void ZoomFit()
    {
        _manualZoom = null;
        if (_screenshot is null)
        {
            return;
        }
        // Leave room for the scroll bars so "fit" never needs them.
        ApplyZoom(ImageViewMapper.FitZoom(_screenshot.Width, _screenshot.Height, Scroller.ActualWidth - 4, Scroller.ActualHeight - 4));
    }

    private void ApplyZoom(double zoom)
    {
        _canvas.Zoom = zoom;
        ZoomText.Text = $"{zoom:P0}";
    }
}
