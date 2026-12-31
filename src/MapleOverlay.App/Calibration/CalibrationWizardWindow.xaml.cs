using System.IO;
using System.Windows;
using Microsoft.Win32;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Settings;
using System.Windows.Threading;
using MapleOverlay.App.Theme;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The calibration wizard: gets a screenshot of the game (or a PNG from disk), then walks the player through one
/// box per region and per icon that the enabled modules need, and saves the profile. A checklist jumps to any one of them.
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
    private Dictionary<string, ScaledIcon> _scaledFrom = [];
    private double? _manualZoom; // null = fit to the window
    private bool _loading;
    private bool _pickedUiScale;
    private (string StepId, bool Redraw)? _startAt;
    private FrameRecorder? _recorder;
    private RecordingBar? _recordingBar;
    private IDisposable? _stream;
    private DispatcherTimer? _recordTimer;
    private FrameScrubber? _scrubber;
    private int _clipStepIndex = -1;
    private TemplateImage? _shown;
    private (int X, int Y) _magCenter;
    private (int X, int Y)? _dragGrab; // icon box: where inside the box the mouse took hold
    private bool _hovered; // the magnifier follows the mouse once it has been over the screenshot
    private (System.Windows.Point From, double X, double Y)? _pan;
    private bool _forceSizeText;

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

        foreach (var uiScale in ProfileResolver.UiScales)
        {
            var choice = new System.Windows.Controls.RadioButton
            {
                Content = char.ToUpperInvariant(uiScale[0]) + uiScale[1..],
                Tag = uiScale,
                ToolTip = uiScale == UiLayout.DefaultUi ? "Covers Default ratio with or without the filter." : "Ideal ratio",
            };
            choice.SetResourceReference(StyleProperty, "Segment");
            System.Windows.Controls.ToolTipService.SetShowOnDisabled(choice, true);
            UiScaleBox.Children.Add(choice);
        }
        SelectUiScale(settings.Get<CalibrationSettings>().ValidUiScale);
        foreach (var choice in UiScaleChoices)
        {
            choice.Checked += (_, _) =>
            {
                _pickedUiScale |= !_loading;
                OnOptionsChanged(this, new RoutedEventArgs());
            };
        }

        CanvasHost.Children.Add(_canvas);
        Viewport.SizeChanged += (_, e) =>
        {
            Magnifier.Width = Magnifier.Height = MagnifierView.SizeFor(e.NewSize.Width, e.NewSize.Height);
            Magnifier.InvalidateVisual();
        };
        _canvas.BoxDrawn += OnBoxDrawn;
        _canvas.PixelHovered += (_, p) =>
        {
            _magCenter = p;
            _hovered = true;
            UpdateMagnifier();
        };
        _canvas.PixelPressed += OnIconPressed;
        _canvas.PixelDragged += OnIconDragged;
        PreviewKeyDown += OnArrowKey;
        Scroller.PreviewMouseDown += OnPanStart;
        Scroller.PreviewMouseMove += OnPanMove;
        Scroller.PreviewMouseUp += OnPanEnd;
        Scroller.LostMouseCapture += (_, _) => _pan = null;
        Loaded += (_, _) =>
        {
            // The game is usually running: take the screenshot without being asked.
            if (_screenshot is null)
            {
                OnCapture(this, new RoutedEventArgs());
            }
        };
        _canvas.ZoomRequested += (_, delta) => ZoomBy(delta > 0 ? 1.25 : 0.8);
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            _grab?.Cancel();
            _recordingBar?.Dismiss();
            _recordingBar = null;
            _adjustBar?.Dismiss();
            _adjustBar = null;
            StopStream();
            ReleaseRecording();
        };
    }

    private bool _saved;
    private bool _discarding;

    /// <summary>What the player picks when closing with unsaved changes: 1 save, 0 discard, -1 keep working. Replaced in tests.</summary>
    internal Func<int>? AskUnsaved { get; set; }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_saved || _discarding || _session is not { } session || !(session.HasChanges || HasProgress))
        {
            return;
        }
        var choice = AskUnsaved?.Invoke() ?? AppDialog.Choose(
            "Calibrate", "You have changes that aren't saved. Close without saving them?",
            "Save", "Discard", "Keep Working", owner: this);
        if (choice == 0)
        {
            _discarding = true;
            return;
        }
        if (choice == 1)
        {
            Save(close: false); // already closing: if it saved, let the close go on
            e.Cancel = !_saved;
        }
        else
        {
            e.Cancel = true; // keep working
        }
    }

    /// <summary>Tells the player something after saving; replaced in tests so no dialog blocks.</summary>
    internal Action<string> Notify { get; set; } = message =>
        AppDialog.Tell("Calibrate", message);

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
        PreselectUiScale(screenshot);
        // No ratio to pick where both draw the same.
        UiScaleLabel.Visibility = UiScaleBox.Visibility =
            UiLayout.UiScalesDiffer(screenshot.Size) ? Visibility.Visible : Visibility.Collapsed;
        StartSession();
        if (hadProgress)
        {
            SourceStatus.Text += " The size differs from the previous screenshot, so the boxes you drew no longer apply and the wizard started over.";
        }
    }

    /// <summary>
    /// Goes to the step with this id, now or once there is a screenshot. <paramref name="redraw"/> drops its saved
    /// box, so it has to be taken again.
    /// </summary>
    internal void StartAt(string stepId, bool redraw)
    {
        _startAt = (stepId, redraw);
        if (_session is not { } session)
        {
            return;
        }
        if (session.Steps.All(step => step.Id != stepId))
        {
            if (!HasProgress)
            {
                StartSession(); // what needs calibrating has changed since the wizard opened
                return;
            }
            SourceStatus.Text = "This run has no step for that icon. Save, then press its calibrate button again.";
        }
        if (session.Steps.Count > 0)
        {
            GoToStart(session);
            Refresh();
        }
    }

    private void GoToStart(CalibrationSession session)
    {
        if (_startAt is not { } start)
        {
            return;
        }
        _startAt = null;
        var index = Enumerable.Range(0, session.Steps.Count).FirstOrDefault(i => session.Steps[i].Id == start.StepId, -1);
        if (index < 0)
        {
            return;
        }
        session.GoTo(index);
        if (start.Redraw)
        {
            session.ClearBox();
        }
    }

    private void ShowImage(TemplateImage image)
    {
        if (!ReferenceEquals(_shown, image))
        {
            _shown = image;
            _canvas.Image = BitmapConversion.ToBitmapSource(image);
            Magnifier.Image = _canvas.Image;
        }
    }

    private bool IsRecording => _stream is not null;

    private void StopStream()
    {
        _recordTimer?.Stop();
        _recordTimer = null;
        _stream?.Dispose();
        _stream = null;
        if (_recordingBar is { } bar)
        {
            _recordingBar = null;
            bar.Dismiss();
            Show();
            Activate();
        }
    }

    // While recording, only a small bar stays over the game, so the player can see it and stop.
    private void ShowRecordingBar()
    {
        if (!IsVisible)
        {
            return;
        }
        _recordingBar = new RecordingBar(() => OnStopRecording(this, new RoutedEventArgs()));
        ShowBarOverGame(_recordingBar, _screenshots as IFrameStreamSource);
    }

    private void ShowBarOverGame(RecordingBar bar, IFrameStreamSource? source)
    {
        var area = WindowState == WindowState.Maximized
            ? SystemParameters.WorkArea
            : new Rect(Left, Top, ActualWidth, ActualHeight);
        bar.Left = area.Left + ((area.Width - bar.Width) / 2);
        bar.Top = area.Top;
        // While this window is still in front, so Windows lets it hand the game the focus.
        var game = source?.BringGameToFront();
        Hide();
        if (game is { ClientBounds: { IsEmpty: false } bounds })
        {
            bar.ShowCenteredOver(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
        else
        {
            bar.Show(); // no game window: at the top of where this one was
        }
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
        ShowRecordingBar();
        UpdateRecordStatus();
        Refresh();
    }

    private void UpdateRecordStatus()
    {
        if (_recorder is { } recorder)
        {
            RecordStatus.Text = recorder.Count == 0
                ? "Recording... waiting for the game (it must be visible and not minimized)."
                : $"Recording (last {recorder.Duration.TotalSeconds:0} s kept, {recorder.Count} frames). Trigger the icon in the game, then press Stop.";
            if (_recordingBar is { } bar)
            {
                bar.Status = RecordStatus.Text;
            }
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
            ScrubFrame.Value = scrubber.Index + 1; // raises ValueChanged
        }
    }

    private void OnScrubChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing || _scrubber is not { } scrubber)
        {
            return;
        }
        scrubber.Seek((int)Math.Round(ScrubFrame.Value) - 1);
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

    private IEnumerable<System.Windows.Controls.RadioButton> UiScaleChoices =>
        UiScaleBox.Children.OfType<System.Windows.Controls.RadioButton>();

    private string SelectedUiScale =>
        (string?)UiScaleChoices.FirstOrDefault(c => c.IsChecked == true)?.Tag ?? ProfileResolver.UiScales[0];

    private void SelectUiScale(string uiScale)
    {
        _loading = true;
        foreach (var choice in UiScaleChoices)
        {
            choice.IsChecked = (string)choice.Tag == uiScale;
        }
        _loading = false;
    }

    /// <summary>Whether anything was drawn in this run (boxes kept from the saved profile don't count).</summary>
    private bool HasProgress =>
        _session is { } s && Enumerable.Range(0, s.Steps.Count).Any(i => s.BoxAt(i) is not null && !s.IsKept(i));

    // The UI size used at this resolution before, else what the quickslot bar on the screenshot shows. A choice the
    // player made in this window stays.
    private void PreselectUiScale(TemplateImage screenshot)
    {
        if (_pickedUiScale)
        {
            return;
        }
        var settings = _settings.Get<CalibrationSettings>();
        var uiScale = settings.KnownUiScaleFor(screenshot.Size, _store)
            ?? QuickslotDetection.Detect(screenshot, settings.ValidUiScale)?.UiScale
            ?? settings.ValidUiScale;
        SelectUiScale(uiScale);
    }

    private void StartSession()
    {
        if (_screenshot is null)
        {
            return;
        }
        _clipStepIndex = -1; // a recording belongs to the session it was made in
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

        // Icons from the calibrations at other sizes count here, scaled; they stay out of the wizard's way.
        _scaledFrom = ProfileResolver.ScalableIcons(_store, key).ToDictionary(i => i.IconId, StringComparer.Ordinal);
        _session = new CalibrationSession(_screenshot, SelectedUiScale, _requirements(), existing, _scaledFrom.Keys);
        StepPanel.Visibility = NavPanel.Visibility = Visibility.Visible;
        if (_session.Steps.Count == 0)
        {
            StepPanel.Visibility = NavPanel.Visibility = Visibility.Collapsed;
            Checklist.Children.Clear();
            SourceStatus.Text += " Nothing needs calibrating for the modules you have enabled.";
            return;
        }
        GoToStart(_session);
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
            && !AppDialog.Ask("Calibrate", "Changing this restarts the wizard and discards the boxes you've drawn.",
                "Restart", "Cancel", danger: true, owner: this))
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

    private void OnMoreClick(object sender, RoutedEventArgs e) => OpenToggle.Toggle(MoreButton, MoreMenu);

    private void OnTipsClick(object sender, RoutedEventArgs e) => OpenToggle.Toggle(TipsBox, TipsPopup);

    private void OnFineTuneClick(object sender, RoutedEventArgs e) => OpenToggle.Toggle(FineTune, FineTunePopup);

    // "Adjust in game": this window shrinks to a small bar over the game (as while recording) and the game comes to the front, so
    // the player can change something there. "Back to wizard" brings this window back at the same step with a new screenshot.
    private RecordingBar? _adjustBar;

    /// <summary>Test hook: true from "Adjust in game" until "Back to wizard".</summary>
    internal bool IsAdjusting => _adjustBar is not null;

    private void OnAdjustInGame(object sender, RoutedEventArgs e) => BeginAdjust();

    internal void BeginAdjust()
    {
        if (_adjustBar is not null || IsRecording || _screenshots is not IFrameStreamSource source)
        {
            return;
        }
        _adjustBar = new RecordingBar(EndAdjust, "Adjust in Game", "Back to Wizard")
        {
            Status = "Change what you need in the game, then press Back to Wizard. A new screenshot is taken when you come back.",
        };
        if (IsVisible)
        {
            ShowBarOverGame(_adjustBar, source);
        }
        Refresh();
    }

    /// <summary>Brings this window back from "Adjust in game" and takes a new screenshot at the step the player left.</summary>
    internal void EndAdjust()
    {
        if (_adjustBar is not { } bar)
        {
            return;
        }
        _adjustBar = null;
        bar.Dismiss();
        Show();
        Activate();
        Refresh();
        OnCapture(this, new RoutedEventArgs());
    }

    private void OnLoadPng(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        var dialog = new OpenFileDialog { Filter = "PNG screenshot (*.png)|*.png", Title = "Load a Screenshot of the Game" };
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

    private void OnIconPressed(object? sender, (int X, int Y) p)
    {
        if (_session is not { IsIconStep: true } session)
        {
            return;
        }
        if (session.CurrentBox is { } box && p.X >= box.X && p.X < box.Right && p.Y >= box.Y && p.Y < box.Bottom)
        {
            _dragGrab = (p.X - box.X, p.Y - box.Y); // pressed on the box: drag it from where it was taken
        }
        else
        {
            ErrorText.Text = session.PlaceIconBox(p.X, p.Y) ?? "";
            _dragGrab = session.CurrentBox is { } placed ? (p.X - placed.X, p.Y - placed.Y) : null;
        }
        Refresh();
    }

    private void OnIconDragged(object? sender, (int X, int Y) p)
    {
        if (_session is not { IsIconStep: true } session || _dragGrab is not { } grab || session.CurrentBox is not { } box)
        {
            return;
        }
        ErrorText.Text = session.MoveBox(p.X - grab.X - box.X, p.Y - grab.Y - box.Y) ?? "";
        Refresh();
    }

    /// <summary>The arrow keys nudge the box wherever the focus is, except while typing a size.</summary>
    private void OnArrowKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var (dx, dy) = e.Key switch
        {
            System.Windows.Input.Key.Left => (-1, 0),
            System.Windows.Input.Key.Right => (1, 0),
            System.Windows.Input.Key.Up => (0, -1),
            System.Windows.Input.Key.Down => (0, 1),
            _ => (0, 0),
        };
        if ((dx == 0 && dy == 0) || _session is not { IsReview: false }
            || System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox
            || ScrubFrame.IsKeyboardFocusWithin // there the arrows pick the frame
            || EdgeBox.IsDropDownOpen)
        {
            return;
        }
        Nudge(dx, dy, System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift));
        e.Handled = true;
    }

    internal void Nudge(int dx, int dy, bool shift)
    {
        if (_session is not { IsReview: false } session || session.CurrentBox is null)
        {
            return;
        }
        var step = BoxPlacement.Step(shift);
        var error = EdgeBox.SelectedIndex switch
        {
            1 => dx != 0 ? session.NudgeEdge(BoxEdge.Left, dx * step) : null,
            2 => dy != 0 ? session.NudgeEdge(BoxEdge.Top, dy * step) : null,
            3 => dx != 0 ? session.NudgeEdge(BoxEdge.Right, dx * step) : null,
            4 => dy != 0 ? session.NudgeEdge(BoxEdge.Bottom, dy * step) : null,
            _ => session.MoveBox(dx * step, dy * step),
        };
        ErrorText.Text = error ?? "";
        Refresh();
    }

    // Right or middle drag moves the screenshot; the left button draws.
    private void OnPanStart(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton is System.Windows.Input.MouseButton.Right or System.Windows.Input.MouseButton.Middle)
        {
            _pan = (e.GetPosition(Scroller), Scroller.HorizontalOffset, Scroller.VerticalOffset);
            Scroller.CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnPanMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        KeepMagnifierClear(e.GetPosition(Viewport));
        if (_pan is { } pan)
        {
            var moved = e.GetPosition(Scroller) - pan.From;
            Scroller.ScrollToHorizontalOffset(pan.X - moved.X);
            Scroller.ScrollToVerticalOffset(pan.Y - moved.Y);
        }
    }

    private void OnPanEnd(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_pan is not null)
        {
            _pan = null;
            Scroller.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void KeepMagnifierClear(System.Windows.Point mouse)
    {
        if (!MagnifierBorder.IsVisible)
        {
            return;
        }
        var area = new Rect(
            MagnifierBorder.TranslatePoint(new System.Windows.Point(), Viewport), MagnifierBorder.RenderSize);
        area.Inflate(48, 48);
        if (area.Contains(mouse))
        {
            MagnifierBorder.HorizontalAlignment = MagnifierBorder.HorizontalAlignment == System.Windows.HorizontalAlignment.Left
                ? System.Windows.HorizontalAlignment.Right
                : System.Windows.HorizontalAlignment.Left;
        }
    }

    private void OnKeepSquareChanged(object sender, RoutedEventArgs e)
    {
        if (_refreshing || _session is null)
        {
            return;
        }
        _session.KeepSquare = KeepSquareBox.IsChecked == true;
        if (_session.KeepSquare && _session.IsIconStep && _session.CurrentBox is { } box)
        {
            ErrorText.Text = _session.SetBox(BoxPlacement.MakeSquare(box, _session.Screenshot.Size)) ?? "";
        }
        Refresh();
    }

    private void OnSizeBoxKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            CommitSize(sender);
            _canvas.Focus();
            e.Handled = true;
        }
    }

    private void OnSizeBoxCommit(object sender, RoutedEventArgs e) => CommitSize(sender);

    /// <summary>Applies the typed width/height to the current box (the one the player edited decides both when the box is kept square).</summary>
    private void CommitSize(object sender)
    {
        if (_refreshing || _session is not { IsReview: false } session)
        {
            return;
        }
        var square = session.KeepSquare && session.IsIconStep;
        var current = session.CurrentBox;
        if (!int.TryParse(WidthBox.Text.Trim(), out var w) || !int.TryParse(HeightBox.Text.Trim(), out var h))
        {
            ErrorText.Text = "Type whole numbers for the width and height.";
            return;
        }
        if (square && ReferenceEquals(sender, HeightBox))
        {
            w = h;
        }
        if (current is { } box && box.Width == w && (square || box.Height == h))
        {
            return;
        }
        ErrorText.Text = session.SetBoxSize(w, h) ?? "";
        _forceSizeText = true;
        Refresh();
        _forceSizeText = false;
    }

    private void UpdateMagnifier()
    {
        Magnifier.Center = _magCenter;
        // The box still being dragged out is not in the session until the mouse is released.
        Magnifier.Box = _canvas.DraftBox ?? _session?.CurrentBox;
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _session?.ClearBox();
        ErrorText.Text = "";
        Refresh();
    }

    private void OnUndoStep(object sender, RoutedEventArgs e)
    {
        if (_session is { } session)
        {
            if (_clipStepIndex == session.CurrentIndex)
            {
                DropClip();
            }
            session.RevertStep();
            ErrorText.Text = "";
            Refresh();
        }
    }

    private void OnUndoAll(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        DropClip();
        _session?.RevertAll();
        ErrorText.Text = "";
        Refresh();
    }

    // A recording is hundreds of megabytes, and an app idling in the tray might not collect it for a long time.
    private void ReleaseRecording()
    {
        if (_recorder is null && _scrubber is null)
        {
            return;
        }
        _recorder = null;
        _scrubber = null;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private void DropClip()
    {
        _scrubber = null;
        _clipStepIndex = -1;
        RecordStatus.Text = "";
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

    private void Save(bool close = true)
    {
        if (_session is null)
        {
            return;
        }
        try
        {
            var profile = _session.BuildProfile();
            var missing = _session.FindMissing();
            _store.Save(profile);
            var calibration = _settings.Get<CalibrationSettings>();
            calibration.Remember(profile.Key.ClientSize, profile.Key.UiScale);
            _settings.Set(calibration);
            _saved = true;
            Saved?.Invoke(this, profile);
            Notify($"Saved the calibration for {profile.Key.ClientSize} ({profile.Key.UiScale})."
                + (missing.Count == 0 ? ""
                    : $"\n\nStill to do: {Names(missing)}. Features that need them stay off until you open calibration again and add them."));
            if (close)
            {
                Close();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CalibrationProfileException or InvalidOperationException)
        {
            ErrorText.Text = "Couldn't save the calibration: " + ex.Message;
        }
    }

    /// <summary>Updates the checklist, the step below the screenshot and the drawn boxes from the session.</summary>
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
        UiScaleBox.ToolTip = HasProgress ? "Undo All Changes (under ⋯) to switch" : null;
        System.Windows.Controls.ToolTipService.SetShowOnDisabled(UiScaleBox, true);
        UndoAllButton.IsEnabled = session.HasChanges && !IsRecording;
        UndoStepButton.IsEnabled = session.CanRevert && !IsRecording;
        UndoStepButton.Visibility = session.IsReview ? Visibility.Collapsed : Visibility.Visible;
        ClearButton.Visibility = UndoStepButton.Visibility;
        BackButton.IsEnabled = session.CurrentIndex > 0 && !IsRecording;
        AdjustButton.IsEnabled = _screenshots is IFrameStreamSource && !IsRecording && _adjustBar is null;
        // On the review the one button that saves is "Save" beside Back; the instruction and the list are in the overlay.
        NextButton.Visibility = session.IsReview ? Visibility.Collapsed : Visibility.Visible;
        ReviewOverlay.Visibility = session.IsReview ? Visibility.Visible : Visibility.Collapsed;
        StepTitle.Visibility = StepText.Visibility = session.IsReview ? Visibility.Collapsed : Visibility.Visible;
        ShowImage(session.CurrentImage);
        RefreshChecklist(session);
        RefreshRecordPanel(session);

        if (session.CurrentStep is { } step)
        {
            var scaledHere = session.IsScaled(session.CurrentIndex) && _scaledFrom.TryGetValue(step.Id, out var from) ? from : null;
            StepTitle.Text = step.Title + (scaledHere is not null ? " (scaled)"
                : !step.IsOptional ? ""
                : step.Id == KnownRegions.QuickslotGrid ? " (optional, only if preview didn't line up)"
                : " (optional)");
            StepText.Text = (scaledHere is not null
                ? $"SCALED: this icon is scaled from your {Describe(scaledHere.From)} calibration, so you can skip it. Box it here for an exact match. "
                : "") + step.Instructions;
            TipsText.Text = step.Tips;
            TipsBox.Visibility = Visibility.Visible;
            RefreshBoxTools(session);
            ClearButton.IsEnabled = session.CurrentBox is not null;
            NextButton.IsEnabled = session.CanAdvance && !IsRecording;
            NextButton.Content = session.CurrentBox is null && (step.IsOptional || session.IsScaled(session.CurrentIndex)) ? "Skip" : "Next";
            return;
        }

        RecordPanel.Visibility = Visibility.Collapsed;
        TipsPopup.IsOpen = FineTunePopup.IsOpen = false;
        TipsBox.Visibility = Visibility.Collapsed;
        FineTune.Visibility = Visibility.Collapsed;
        MagnifierBorder.Visibility = Visibility.Collapsed;
        SizeReadout.Text = "";
        _canvas.FixedMode = false;
        var problems = session.FindProblems();
        var missing = session.FindMissing();
        StepTitle.Text = $"Review: {session.Key.ClientSize}, UI Size \"{session.Key.UiScale}\"";
        StepText.Text = problems.Count > 0 ? "Fix these before saving: click an item in the list to redo it."
            : missing.Count > 0
                ? $"Still to do: {Names(missing)}. You can save now and add the rest later; features that need them stay off "
                    + "until then. Click an item in the list to do it."
                : "Everything is set. Saving replaces the saved calibration for this size. Click an item in the list to redo it.";
        if (Enumerable.Range(0, session.Steps.Count).Any(session.KeepsSaved))
        {
            StepText.Text += " Boxes you cleared and didn't redraw keep their saved version.";
        }
        var scaledNames = Enumerable.Range(0, session.Steps.Count).Where(session.IsScaled).Select(i => session.Steps[i].Title).ToList();
        if (scaledNames.Count > 0)
        {
            StepText.Text += $" Scaled from your calibrations at other sizes (not saved here): {string.Join(", ", scaledNames)}. "
                + "Click one in the list to box it at this size for an exact match.";
        }
        ErrorText.Text = string.Join(Environment.NewLine, problems);
        ClearButton.IsEnabled = false;
        ReviewTitle.Text = StepTitle.Text;
        ReviewText.Text = StepText.Text;
        NextButton.Content = "Save";
        NextButton.IsEnabled = session.CanSave && !IsRecording;
    }

    /// <summary>A calibration as the player knows it: the size, with the ratio where Default and Ideal differ.</summary>
    private static string Describe(ProfileKey key) =>
        UiLayout.UiScalesDiffer(key.ClientSize)
            ? $"{key.ClientSize} ({(key.UiScale == ProfileResolver.UiScales[1] ? "Ideal" : "Default")} ratio)"
            : key.ClientSize.ToString();

    private static string Names(IEnumerable<CalibrationStep> steps) => string.Join(", ", steps.Select(s => s.Title));

    private void RefreshChecklist(CalibrationSession session)
    {
        Checklist.Children.Clear();
        ReviewList.Children.Clear();
        var all = Enumerable.Range(0, session.Steps.Count).ToList();
        AddGroup("Areas", all.Where(i => session.Steps[i].Kind == CalibrationStepKind.Region).ToList()); // optional ones too
        AddGroup("Icons", all.Where(i => !session.Steps[i].IsOptional && session.Steps[i].Kind == CalibrationStepKind.Icon).ToList());
        AddGroup("Optional", all.Where(i => session.Steps[i].IsOptional && session.Steps[i].Kind == CalibrationStepKind.Icon).ToList());
        if (session.IsReview)
        {
            foreach (var i in all)
            {
                ReviewList.Children.Add(ChecklistItem(session, i, inMenu: false));
            }
        }
        // Not among the chips: with many items it would be pushed out of view.
        // One click opens the review; on the review the same button saves.
        var review = ChecklistButton(session, session.Steps.Count, session.IsReview ? "Save" : "Review and Save", session.IsReview ? "Primary" : null);
        if (session.IsReview)
        {
            review.IsEnabled = session.CanSave && !IsRecording;
        }
        ReviewHost.Content = review;

        void AddGroup(string name, IReadOnlyList<int> steps)
        {
            if (steps.Count > 0)
            {
                AddChip(session, name, steps);
            }
        }
    }

    /// <summary>One group of the checklist: a chip saying how far it is, which opens the group's items.</summary>
    private void AddChip(CalibrationSession session, string name, IReadOnlyList<int> steps)
    {
        var done = steps.Count(i => session.BoxAt(i) is not null || session.KeepsSaved(i) || session.IsScaled(i));
        // An optional item left out doesn't hold a group back.
        bool Done(int i) => session.BoxAt(i) is not null || session.KeepsSaved(i) || session.IsScaled(i);
        var colour = steps.All(i => session.Steps[i].IsOptional) && done < steps.Count ? "Theme.Muted"
            : steps.All(i => session.Steps[i].IsOptional || Done(i)) ? "Theme.Ok" : "Theme.Warn";
        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, colour);
        var label = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        label.Children.Add(dot);
        label.Children.Add(new System.Windows.Controls.TextBlock { Text = $"{name} {done}/{steps.Count}  ▾" });

        var chip = new System.Windows.Controls.Button
        {
            Content = label, IsEnabled = !IsRecording, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(10, 3, 10, 3),
            BorderThickness = new Thickness(1),
        };
        chip.SetResourceReference(StyleProperty, "Plain");
        chip.SetResourceReference(BorderBrushProperty, steps.Contains(session.CurrentIndex) ? "Theme.AccentLine" : "Theme.Line");

        var items = new System.Windows.Controls.StackPanel { MinWidth = 220, MaxWidth = 340 };
        var scroller = new System.Windows.Controls.ScrollViewer
        {
            Content = items, MaxHeight = 320, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
        };
        var box = new System.Windows.Controls.Border
        {
            Child = scroller, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4),
        };
        box.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Theme.Card");
        box.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "Theme.Control");
        box.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
        var menu = new System.Windows.Controls.Primitives.Popup
        {
            Child = box, PlacementTarget = chip, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true,
        };
        foreach (var i in steps)
        {
            var item = ChecklistItem(session, i, inMenu: true);
            item.Click += (_, _) => menu.IsOpen = false;
            items.Children.Add(item);
        }
        chip.Click += (_, _) => OpenToggle.Toggle(chip, menu);
        Checklist.Children.Add(chip);
        Checklist.Children.Add(menu);
    }

    /// <summary>One item of the checklist: a row of a group's dropdown, or of the review. Its word says where it stands.</summary>
    private System.Windows.Controls.Button ChecklistItem(CalibrationSession session, int i, bool inMenu)
    {
        var step = session.Steps[i];
        var (word, colour) = session.BoxAt(i) is not null ? ("Ready", "Theme.Ok")
            : session.KeepsSaved(i) ? ("Saved", "Theme.Muted")
            : session.IsScaled(i) ? ("Scaled", "Theme.Accent")
            : session.IsSkipped(i) ? ("Skipped", "Theme.Muted")
            : step.IsOptional ? ("Optional", "Theme.Muted")
            : ("Missing", "Theme.Warn");
        var status = new System.Windows.Controls.TextBlock
        {
            Text = word, Margin = new Thickness(8, 0, 0, 0), FontSize = inMenu ? 11 : 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        status.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, colour);
        System.Windows.Controls.DockPanel.SetDock(status, System.Windows.Controls.Dock.Right);
        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, colour);
        System.Windows.Controls.DockPanel.SetDock(dot, System.Windows.Controls.Dock.Left);
        var row = new System.Windows.Controls.DockPanel
        {
            Children =
            {
                status,
                dot,
                new System.Windows.Controls.TextBlock { Text = step.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var item = ChecklistButton(session, i, row, "Plain");
        item.Padding = new Thickness(7, 3, 7, 3);
        item.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch;
        item.ToolTip = session.IsScaled(i) && _scaledFrom.TryGetValue(step.Id, out var scaledFrom)
            ? $"{step.Title}: scaled from your {Describe(scaledFrom.From)} calibration. Click to box it here for an exact match."
            : step.Title;
        if (i == session.CurrentIndex)
        {
            item.SetResourceReference(BackgroundProperty, "Theme.AccentSoft");
            item.SetResourceReference(BorderBrushProperty, "Theme.AccentLine");
        }
        return item;
    }

    private System.Windows.Controls.Button ChecklistButton(CalibrationSession session, int index, object content, string? style)
    {
        var button = new System.Windows.Controls.Button { Content = content, IsEnabled = !IsRecording };
        if (style is not null)
        {
            button.SetResourceReference(StyleProperty, style);
        }
        button.Click += (_, _) =>
        {
            if (session.IsReview && index == session.Steps.Count)
            {
                Save();
                return;
            }
            session.GoTo(index);
            ErrorText.Text = "";
            Refresh();
        };
        return button;
    }

    /// <summary>The size readout and typing, "Fine-Tune" and the magnifier for the current step.</summary>
    private void RefreshBoxTools(CalibrationSession session)
    {
        var icon = session.IsIconStep;
        var box = session.CurrentBox;

        _refreshing = true;
        KeepSquareBox.Visibility = icon ? Visibility.Visible : Visibility.Collapsed;
        KeepSquareBox.IsChecked = session.KeepSquare;
        _refreshing = false;

        _canvas.FixedMode = icon;
        FineTune.Visibility = Visibility.Visible;
        MagnifierBorder.Visibility = Visibility.Visible;

        if (_forceSizeText || (!WidthBox.IsKeyboardFocused && !HeightBox.IsKeyboardFocused))
        {
            _refreshing = true;
            WidthBox.Text = box is { } w ? w.Width.ToString() : "";
            HeightBox.Text = box is { } h ? h.Height.ToString() : "";
            _refreshing = false;
        }
        HeightBox.IsEnabled = !(icon && session.KeepSquare);

        SizeReadout.Text = box is { } b
            ? $"{b.Width} × {b.Height} px" + (icon ? " (icon size)" : "")
            : icon ? $"Expected icon size: {session.IconSize.Width} × {session.IconSize.Height} px" : "";

        // Until the mouse has been over the screenshot, the magnifier shows the box.
        if (!_hovered && box is { } centred)
        {
            _magCenter = (centred.X + centred.Width / 2, centred.Y + centred.Height / 2);
        }
        UpdateMagnifier();
    }

    private void RefreshRecordPanel(CalibrationSession session)
    {
        var canRecord = session.IsIconStep && _screenshots is IFrameStreamSource;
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
            ScrubFrame.Maximum = Math.Max(1, scrubber.Clip.Count);
            ScrubFrame.Value = scrubber.Index + 1;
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
