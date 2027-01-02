using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Theme;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.FightVideos;

/// <summary>
/// Sets up what to look for in a video on the video's own pictures: a skill by a click on its quickslot, a buff or the
/// bind by a square on its icon, the buffs' area by dragging. Nothing here needs the game.
/// </summary>
internal sealed class VideoSetupWindow : Window
{
    private const int IconSize = 32; // of a buff or debuff, at a UI scale of 1
    private const double PanelWidth = 340;
    private const string Idle = "Go to a moment where the skill or buff can be seen, then press its button on the right.";

    private readonly VideoPictures _pictures;
    private readonly bool _mainOnly;
    private readonly Func<PixelSize, string, CalibratedIcons> _calibrated;
    private readonly BoxCanvas _canvas = new();
    private readonly ScrollViewer _scroller = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly MagnifierView _magnifier = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Slider _slider = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _fine = new() { VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, ToolTip = "Drag it to go through the pictures one by one" };
    private readonly System.Windows.Shapes.Path _playIcon = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _play = new() { Width = 40, Height = 28, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _time = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), MinWidth = 90, TextAlignment = TextAlignment.Right };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _promptText = new() { FontWeight = FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly Border _prompt = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(24), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly RowDefinition _screenRow = new();
    private readonly Button _placed = new() { Content = "Use This Icon", Visibility = Visibility.Collapsed, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _stop = new() { Content = "Cancel", Visibility = Visibility.Collapsed, Margin = new Thickness(6, 0, 0, 0) };
    private readonly StackPanel _list = new() { Margin = new Thickness(0, 0, 8, 0) };
    private readonly CancellationTokenSource _closing = new();
    private TemplateImage? _picture;
    private Task _showing = Task.CompletedTask;
    private CancellationTokenSource? _waiting; // for a picture that isn't there yet
    private TimeSpan? _wanted;
    private TimeSpan _at;
    private TimeSpan _length;
    private bool _playing, _placing;
    private WriteableBitmap? _moving;
    private Action? _after; // what was asked for before the picture was there
    private Picking? _picking;
    private PixelRect? _box;
    private (int X, int Y)? _grab;
    private double? _zoom;
    private int _nextId = 1;

    private enum What
    {
        Slot,
        NewSkill,
        Icon,
        Area,
    }

    /// <summary>What the mouse picks on the picture now.</summary>
    private sealed record Picking(What What, string Id = "", string Name = "", Picking? Then = null);

    /// <param name="length">The video's length.</param>
    /// <param name="calibrated">The icons the player has calibrated for the game, as they look at a size and UI size.</param>
    /// <param name="pictures">The video's pictures; closed with the window.</param>
    /// <param name="pick">The id of the one to pick first, for a window with only the <see cref="OwnVideoSetup.Named"/> skills and the ring.</param>
    public VideoSetupWindow(OwnVideoSetup setup, TimeSpan length, TimeSpan at, VideoPictures pictures,
        Func<PixelSize, string, CalibratedIcons>? calibrated = null, string? pick = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        (Setup, _pictures, _calibrated) = (setup, pictures, calibrated ?? ((_, _) => CalibratedIcons.None));
        foreach (var id in setup.Skills.Select(s => s.Id).Concat(setup.Buffs.Select(b => b.Id)))
        {
            _nextId = Math.Max(_nextId, int.TryParse(id[(id.LastIndexOf('-') + 1)..], out var number) ? number + 1 : 1);
        }
        _mainOnly = pick is not null;
        Title = _mainOnly ? "Pick Slots from the Video" : "Set Up from the Video";
        (Width, Height, MinWidth, MinHeight) = (1180, 740, 860, 560);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DarkTheme.Apply(this);

        _time.SetResourceReference(StyleProperty, "Muted");
        _prompt.Child = _promptText;
        _prompt.SetResourceReference(Border.BackgroundProperty, "Theme.Accent");
        _promptText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.AccentText");
        _placed.SetResourceReference(StyleProperty, "Primary");
        _scroller.Content = _canvas;
        _canvas.HorizontalAlignment = HorizontalAlignment.Center;
        _canvas.VerticalAlignment = VerticalAlignment.Center;
        _canvas.PixelPressed += (_, p) => Press(p.X, p.Y);
        _canvas.PixelDragged += (_, p) => Drag(p.X, p.Y);
        _canvas.PixelHovered += (_, p) => _magnifier.Center = p;
        _canvas.BoxDrawn += (_, box) => Drawn(box);
        _canvas.ZoomRequested += (_, delta) => ZoomBy(delta > 0 ? 1.25 : 0.8);
        _scroller.SizeChanged += (_, _) => Fit();
        PreviewKeyDown += OnKey;
        _placed.Click += (_, _) => UseIcon();
        _stop.Click += (_, _) => Pick(null);
        _length = TimeSpan.FromSeconds(Math.Max(0, length.TotalSeconds - 0.1));
        _slider.Maximum = _length.TotalSeconds;
        (_slider.SmallChange, _slider.LargeChange) = (1, 5);
        _slider.IsMoveToPointEnabled = true;
        AutomationProperties.SetName(_slider, "Moment of the video");
        _slider.ValueChanged += (_, _) =>
        {
            if (!_placing)
            {
                Show(TimeSpan.FromSeconds(_slider.Value));
            }
        };
        AutomationProperties.SetName(_fine, "Picture near this moment");
        _fine.ValueChanged += (_, _) =>
        {
            if (!_placing)
            {
                Show(TimeSpan.FromSeconds(_fine.Value), fine: true);
            }
        };
        // Let go near an end, it goes on from there.
        _fine.PreviewMouseLeftButtonUp += (_, _) => Dispatcher.BeginInvoke(() => Place(_at));
        _fine.PreviewKeyDown += OnFineKey;
        _play.Content = _playIcon;
        _playIcon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Theme.Text");
        _play.Click += (_, _) => TogglePlay();
        ShowPlaying(false);
        _pictures.OnTheWay += OnTheWay;
        _pictures.Played += OnPlayed;
        _pictures.Ended += OnEnded;

        Button Jump(string text, int seconds) => Small(text, () => Show(_at + TimeSpan.FromSeconds(seconds)), seconds < 0 ? $"Back {-seconds} s" : $"On {seconds} s");
        var back = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 0), Children = { _play, Jump("−5 s", -5), Jump("−1 s", -1) } };
        var on = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), Children = { Jump("+1 s", 1), Jump("+5 s", 5) } };
        var (previous, next) = (Small("‹", () => StepPicture(-1), "Previous picture (←)"), Small("›", () => StepPicture(1), "Next picture (→)"));
        previous.Margin = new Thickness(0, 0, 10, 0);
        next.Margin = new Thickness(10, 0, 0, 0);
        var zoom = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0),
            Children = { Small("−", () => ZoomBy(0.8), "Zoom out"), Small("Fit", ZoomFit, "Show the whole picture"), Small("+", () => ZoomBy(1.25), "Zoom in (Ctrl + mouse wheel)") },
        };
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(_time, Dock.Right);
        DockPanel.SetDock(on, Dock.Right);
        var fineWord = Muted("Fine");
        fineWord.VerticalAlignment = VerticalAlignment.Center;
        fineWord.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(fineWord, Dock.Left);
        DockPanel.SetDock(previous, Dock.Left);
        DockPanel.SetDock(zoom, Dock.Right);
        DockPanel.SetDock(next, Dock.Right);
        var bar = new StackPanel
        {
            Margin = new Thickness(0, 10, 0, 0),
            Children =
            {
                new DockPanel { Children = { back, _time, on, _slider } },
                new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { fineWord, previous, zoom, next, _fine } },
            },
        };

        DockPanel.SetDock(_stop, Dock.Right);
        DockPanel.SetDock(_placed, Dock.Right);
        _stop.VerticalAlignment = _placed.VerticalAlignment = VerticalAlignment.Center;
        // Room for two lines from the start, so that the picture stays where it is while the text changes.
        var line = new DockPanel { MinHeight = 44, Margin = new Thickness(0, 10, 0, 0), Children = { _stop, _placed, _hint } };
        var screen = new Border { ClipToBounds = true, Child = new Grid { Children = { _scroller, _magnifier, _prompt } } };
        screen.SetResourceReference(Border.BackgroundProperty, "Theme.Panel");
        // The picture is at the top and no taller than it needs; what room is left is under everything.
        var left = new Grid
        {
            RowDefinitions = { _screenRow, new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = new GridLength(0.001, GridUnitType.Star) } },
            Children = { screen, bar, line },
        };
        System.Windows.Controls.Grid.SetRow(bar, 1);
        System.Windows.Controls.Grid.SetRow(line, 2);

        Done = AppDialog.Button("Done", "Primary");
        Done.Click += (_, _) =>
        {
            if (!Setup.HasArea && Setup.Buffs.Any(b => b.Picture is not null))
            {
                Pick(new(What.Area)); // without it no buff would be looked for
                return;
            }
            IsDone = true;
            Close();
        };
        var cancel = AppDialog.Button("Cancel", null);
        cancel.Click += (_, _) => Close();
        var note = Muted("Only for reading videos. What is calibrated for the game stays as it is.");
        note.Margin = new Thickness(0, 10, 0, 0);
        var buttons = AppDialog.Buttons(cancel, Done);
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(note, Dock.Bottom);
        var right = new DockPanel
        {
            Width = PanelWidth, Margin = new Thickness(16, 0, 0, 0),
            Children = { buttons, note, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list } },
        };
        DockPanel.SetDock(right, Dock.Right);
        Content = new DockPanel { Margin = new Thickness(16), Children = { right, left } };

        Closed += (_, _) =>
        {
            _closing.Cancel();
            _pictures.Dispose();
        };
        Pick(pick == OwnVideoSetup.RingId ? IconIn(pick, OwnVideoSetup.RingName)
            : pick is not null && Setup.Bar is not null ? new(What.Slot, pick, OwnVideoSetup.Named.First(s => s.Id == pick).Name) : null);
        Show(at);
    }

    /// <summary>As the player has it now.</summary>
    public OwnVideoSetup Setup { get; private set; }

    /// <summary>Whether it was closed with "Done".</summary>
    public bool IsDone { get; private set; }

    internal Button Done { get; }

    /// <summary>Ends once the picture asked for last is shown.</summary>
    internal Task Showing => _showing;

    internal string Hint => _hint.Text;

    /// <summary>What is written over the picture; empty for nothing.</summary>
    internal string Prompt => _prompt.Visibility == Visibility.Visible ? _promptText.Text : "";

    private double Scale => _picture is { } p ? UiLayout.Scale(p.Size, Setup.UiScale) ?? 1 : 1;

    private QuickslotGrid? Grid => _picture is { } p && Setup.Bar is { } bar && UiLayout.Quickslots(p.Size, Setup.UiScale, bar) is { } grid
        && grid.Bounds.FitsInside(p.Size) ? grid : null;

    // ---- The picture

    // Goes to a moment; what is playing stops. One picture at a time: while one is being got only the newest wish is kept.
    private void Show(TimeSpan at, bool fine = false)
    {
        if (_playing)
        {
            _playing = false;
            ShowPlaying(false);
        }
        Place(at, fine);
        _wanted = _at;
        _waiting?.Cancel();
        if (_showing.IsCompleted)
        {
            _showing = ShowWantedAsync();
        }
    }

    // The sliders and the time. The fine one stays where it is while it is used and has room.
    private void Place(TimeSpan at, bool fine = false)
    {
        _at = at < TimeSpan.Zero ? TimeSpan.Zero : at > _length ? _length : at;
        _placing = true;
        var seconds = _at.TotalSeconds;
        _slider.Value = seconds;
        var around = VideoPictures.Around.TotalSeconds;
        const double Room = 0.2;
        if (!fine && (seconds < _fine.Minimum + Room || seconds > _fine.Maximum - Room || _fine.Maximum - _fine.Minimum > 2.1 * around))
        {
            (_fine.Minimum, _fine.Maximum) = (0, _slider.Maximum); // so that neither end is refused
            _fine.Value = seconds;
            (_fine.Minimum, _fine.Maximum) = (Math.Max(0, seconds - around), Math.Min(_slider.Maximum, seconds + around));
        }
        _fine.Value = seconds;
        _placing = false;
        _time.Text = Written(_at);
    }

    private static string Written(TimeSpan at) => VideoSection.Written(at.TotalSeconds) + $".{(int)(at.TotalSeconds * 100) % 100:00}";

    private async Task ShowWantedAsync()
    {
        while (_wanted is { } at && !_closing.IsCancellationRequested)
        {
            _wanted = null;
            using var waiting = _waiting = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
            try
            {
                if (await _pictures.FrameAsync(at, waiting.Token) is { } frame && !_closing.IsCancellationRequested && !_playing)
                {
                    var first = _picture is null;
                    _picture = frame.Image;
                    Setup = Setup with { Size = frame.Image.Size };
                    if (first)
                    {
                        Refresh(); // which calibrated icons there are is known now
                    }
                    Put(BitmapConversion.ToBitmapSource(frame.Image));
                    Redraw();
                }
            }
            catch (OperationCanceledException)
            {
                // Another one is wanted, or none any more.
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Trace.TraceWarning($"Couldn't show a picture of a video: {ex}");
                _hint.Text = ex is VideoException ? ex.Message : "This moment of the video couldn't be shown.";
                _after = null;
            }
            finally
            {
                _waiting = null;
            }
        }
        if (!_playing && _after is { } after && !_closing.IsCancellationRequested)
        {
            _after = null;
            _showing = Task.CompletedTask; // the picture is there now
            after();
        }
    }

    private void Put(BitmapSource picture)
    {
        var fits = _canvas.Image is { } last && (last.PixelWidth, last.PixelHeight) == (picture.PixelWidth, picture.PixelHeight);
        _canvas.Image = _magnifier.Image = picture;
        if (!fits)
        {
            Fit();
        }
    }

    // A picture has to be there, and stand still, to take something from it: if not yet, it is done once it is.
    private bool Waits(Action then)
    {
        if (_playing)
        {
            _after = then;
            _ = PauseAsync();
            return true;
        }
        if (!_showing.IsCompleted)
        {
            _after = then;
            return true;
        }
        return false;
    }

    /// <summary>Goes one picture back or on.</summary>
    internal void StepPicture(int direction) =>
        Show(_pictures.Beside(_at, direction) ?? _at + TimeSpan.FromSeconds(direction / 60.0));

    private void OnFineKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            StepPicture(e.Key is Key.Left or Key.Down ? -1 : 1);
            e.Handled = true;
        }
    }

    internal bool IsPlaying => _playing;

    internal TimeSpan At => _at;

    internal Slider Fine => _fine;

    internal void TogglePlay()
    {
        if (_playing)
        {
            _ = PauseAsync();
            return;
        }
        if (_at >= _length)
        {
            Place(TimeSpan.Zero);
        }
        (_playing, _after) = (true, null);
        ShowPlaying(true);
        _wanted = null;
        _waiting?.Cancel();
        try
        {
            _pictures.Play(_at);
        }
        catch (Exception ex) when (ex is VideoException or InvalidOperationException)
        {
            OnEnded();
        }
    }

    private async Task PauseAsync()
    {
        var at = await _pictures.StopAsync();
        if (_playing && !_closing.IsCancellationRequested) // else it has gone elsewhere meanwhile
        {
            Show(at ?? _at);
        }
    }

    private void OnEnded() => Dispatcher.BeginInvoke(() =>
    {
        if (_playing && !_closing.IsCancellationRequested)
        {
            Show(_at);
        }
    });

    private void OnPlayed(TimeSpan at, PixelSize size, byte[] pixels) => Dispatcher.Invoke(() =>
    {
        if (!_playing || _closing.IsCancellationRequested)
        {
            return;
        }
        if (_moving is null || (_moving.PixelWidth, _moving.PixelHeight) != (size.Width, size.Height))
        {
            _moving = new WriteableBitmap(size.Width, size.Height, 96, 96, PixelFormats.Bgr32, null);
        }
        _moving.WritePixels(new Int32Rect(0, 0, size.Width, size.Height), pixels, size.Width * TemplateImage.BytesPerPixel, 0);
        if (_canvas.Image != _moving)
        {
            Put(_moving);
        }
        Place(at);
    }, DispatcherPriority.Render);

    private void OnTheWay(VideoFrame frame)
    {
        var picture = BitmapConversion.ToBitmapSource(frame.Image);
        Dispatcher.BeginInvoke(() =>
        {
            if (!_playing && !_showing.IsCompleted && !_closing.IsCancellationRequested)
            {
                Put(picture);
            }
        });
    }

    private void ShowPlaying(bool playing)
    {
        _playIcon.Data = Geometry.Parse(playing ? "M1,0 H4 V12 H1 Z M8,0 H11 V12 H8 Z" : "M1,0 L11,6 L1,12 Z");
        _play.ToolTip = playing ? "Pause" : "Play, without sound";
        AutomationProperties.SetName(_play, playing ? "Pause" : "Play");
    }

    private void Fit()
    {
        if (_canvas.Image is { PixelWidth: var width, PixelHeight: var height } && _scroller.ActualWidth > 0)
        {
            _screenRow.MaxHeight = _scroller.ActualWidth * height / width;
            _canvas.Zoom = _zoom ?? Math.Min((_scroller.ActualWidth - 2) / width, (_scroller.ActualHeight - 2) / height);
            _magnifier.Width = _magnifier.Height = MagnifierView.SizeFor(_scroller.ActualWidth, _scroller.ActualHeight);
        }
    }

    private void ZoomFit()
    {
        _zoom = null;
        Fit();
    }

    private void ZoomBy(double by)
    {
        _zoom = Math.Clamp(_canvas.Zoom * by, 0.1, 8);
        Fit();
    }

    // ---- Picking on it

    private void Pick(Picking? picking)
    {
        (_picking, _box, _grab) = (picking, null, null);
        if (picking is { What: What.Icon })
        {
            _box = picking.Id == BossBind ? Setup.Bind?.Box : Setup.Buffs.FirstOrDefault(b => b.Id == picking.Id)?.Box;
        }
        _canvas.FixedMode = picking?.What != What.Area;
        _hint.Text = picking switch
        {
            { What: What.Slot, Id: RecordedSkill.AscentId } => $"Click the slot of \"{picking.Name}\" in the picture, at a moment when its icon isn't darkened. Its uses are counted by the number on it.",
            { What: What.Slot } => $"Click the slot of \"{picking.Name}\" in the picture, at a moment when its icon is clean: not darkened and without a number on it.",
            { What: What.NewSkill } => "Click each skill to look for in the picture. Click it again to take it away.",
            { What: What.Icon } => $"Click the icon of \"{picking.Name}\" while it is fresh and not darkened. Drag the square or use the arrow keys to fit it exactly.",
            { What: What.Area, Id: Favorites } => "Drag a box around the whole panel of favorite buffs, with room for more.",
            { What: What.Area } => "Drag a box around the whole area where your buffs show, with room for more.",
            _ => _mainOnly ? "Go to a moment where the icon is clean, then press its button on the right." : Idle,
        };
        // Over the picture, as the button that was pressed is far from where to click next.
        _promptText.Text = picking switch
        {
            { What: What.Slot } => $"Click the Slot of \"{picking.Name}\" Below",
            { What: What.NewSkill } => "Click the Skills to Add Below",
            { What: What.Icon } => $"Click the Icon of \"{picking.Name}\"",
            { What: What.Area, Id: Favorites } => "Drag a Box Around the Favorites Panel",
            { What: What.Area } => "Drag a Box Around Your Buffs",
            _ => "",
        };
        _prompt.Visibility = picking is null || _box is not null ? Visibility.Collapsed : Visibility.Visible;
        _stop.Visibility = picking is null ? Visibility.Collapsed : Visibility.Visible;
        _stop.Content = picking?.What == What.NewSkill ? "Finished" : "Cancel";
        Redraw();
        Refresh();
    }

    internal void Press(int x, int y)
    {
        switch (_picking)
        {
            case { What: What.Slot or What.NewSkill } picking when SlotAt(x, y) is { } slot:
                if (Waits(() => Press(x, y)))
                {
                    break;
                }
                TakeSlot(picking, slot);
                break;
            case { What: What.Icon }:
                if (_box is { } on && on.Contains(new PixelRect(x, y, 1, 1)))
                {
                    _grab = (x - on.X, y - on.Y);
                    break;
                }
                var size = (int)Math.Round(IconSize * Scale, MidpointRounding.AwayFromZero);
                _grab = (size / 2, size / 2);
                Move(x - _grab.Value.X, y - _grab.Value.Y, size);
                break;
        }
    }

    private void Drag(int x, int y)
    {
        if (_picking is { What: What.Icon } && _grab is { } grab && _box is { } box)
        {
            Move(x - grab.X, y - grab.Y, box.Width);
        }
    }

    private void Move(int x, int y, int size)
    {
        if (_picture is { } picture && size <= picture.Width && size <= picture.Height)
        {
            _prompt.Visibility = Visibility.Collapsed;
            _box = new PixelRect(Math.Clamp(x, 0, picture.Width - size), Math.Clamp(y, 0, picture.Height - size), size, size);
            Redraw();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var (dx, dy) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        if (Keyboard.FocusedElement is TextBox or ComboBoxItem or ComboBox || _slider.IsKeyboardFocusWithin || _fine.IsKeyboardFocusWithin)
        {
            return;
        }
        if ((dx, dy) != (0, 0) && _picking is { What: What.Icon } && _box is { } box)
        {
            Move(box.X + dx, box.Y + dy, box.Width);
            e.Handled = true;
        }
        else if (dx != 0)
        {
            StepPicture(dx);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _picking is not null)
        {
            Pick(null);
            e.Handled = true;
        }
    }

    private QuickslotSlot? SlotAt(int x, int y)
    {
        if (Grid is { } grid)
        {
            for (var row = 0; row < UiLayout.QuickslotRows; row++)
            {
                for (var column = 0; column < grid.Columns; column++)
                {
                    if (grid.Cell(row, column).Contains(new PixelRect(x, y, 1, 1)))
                    {
                        return new QuickslotSlot(row, column);
                    }
                }
            }
        }
        return null;
    }

    private void TakeSlot(Picking picking, QuickslotSlot slot)
    {
        var there = Setup.Skills.FirstOrDefault(s => s.Slot == slot);
        var picture = _picture!.Crop(Grid!.Cell(slot.Row, slot.Column));
        if (picking.What == What.NewSkill)
        {
            if (there is not null)
            {
                if (OwnVideoSetup.Named.All(n => n.Id != there.Id))
                {
                    Setup = Setup with { Skills = [.. Setup.Skills.Where(s => s != there)] };
                }
            }
            else
            {
                var number = _nextId++;
                Setup = Setup with { Skills = [.. Setup.Skills, new VideoSkill(OwnVideoSetup.SkillPrefix + number, $"Skill {number}", slot, picture)] };
            }
            Redraw();
            Refresh();
            return;
        }
        if (there is not null && there.Id != picking.Id)
        {
            _hint.Text = $"That slot is already picked for \"{there.Name}\".";
            return;
        }
        // An Ascent counts its uses down in the slot's corner instead of going dark.
        var skill = new VideoSkill(picking.Id, picking.Name, slot, picture, HasCharges: picking.Id == RecordedSkill.AscentId);
        Setup = Setup with { Skills = [.. Setup.Skills.Where(s => s.Id != picking.Id), skill] };
        Pick(null);
    }

    internal void UseIcon()
    {
        if (_picking is not { What: What.Icon } picking || _box is not { } box || _picture is not { } picture)
        {
            return;
        }
        if (Waits(UseIcon))
        {
            return;
        }
        var icon = new VideoIcon(picking.Id, picking.Name, box, picture.Crop(box));
        Setup = picking.Id == BossBind ? Setup with { Bind = icon } : Setup.Buffs.Any(b => b.Id == icon.Id) ? Setup with { Buffs = [.. Setup.Buffs.Select(b => b.Id == icon.Id ? icon : b)] }
            : Setup with { Buffs = [icon, .. Setup.Buffs] };
        Pick(null);
        if (icon.Id != BossBind && Setup.HasArea && !new[] { Setup.BuffArea, Setup.Favorites }.OfType<PixelRect>().Any(a => a.Contains(box)))
        {
            _hint.Text = $"\"{icon.Name}\" is outside the areas drawn for buffs, where it is looked for. Redraw the one it shows in, or draw the favorites panel.";
        }
    }

    private void Drawn(PixelRect box)
    {
        if (_picking is { What: What.Area } picking && _picture is { } picture)
        {
            if (box.Width < IconSize * Scale || box.Height < IconSize * Scale || !box.FitsInside(picture.Size))
            {
                _hint.Text = "That box is smaller than one buff icon. Drag around the whole area where your buffs show.";
                return;
            }
            Setup = picking.Id == Favorites ? Setup with { Favorites = box } : Setup with { BuffArea = box };
            Pick(picking.Then);
        }
    }

    // A buff's icon, after the area buffs show in if there is none yet.
    private Picking IconIn(string id, string name)
    {
        var icon = new Picking(What.Icon, id, name);
        return Setup.HasArea ? icon : new(What.Area, Then: icon);
    }

    private void Redraw()
    {
        var boxes = new List<PixelRect>();
        var slots = new List<PixelRect>();
        if (Grid is { } grid && (_picking?.What is null or What.Slot or What.NewSkill))
        {
            for (var row = 0; row < UiLayout.QuickslotRows; row++)
            {
                for (var column = 0; column < grid.Columns; column++)
                {
                    slots.Add(grid.Cell(row, column));
                }
            }
        }
        if (_picking?.What is null or What.Icon or What.Area)
        {
            boxes.AddRange(new[] { Setup.BuffArea, Setup.Favorites }.OfType<PixelRect>());
        }
        // A skill is picked by a click on one of them; else they only show that the bar is right.
        var picksSlot = _picking is { What: What.Slot or What.NewSkill };
        var wanted = picksSlot ? slots : [];
        if (!_canvas.Targets.SequenceEqual(wanted))
        {
            _canvas.Targets = wanted;
        }
        _canvas.OtherBoxes = picksSlot ? [] : [.. slots, .. boxes];
        _canvas.CurrentBox = _magnifier.Box = _box;
        _placed.Visibility = _box is null || _picking is null ? Visibility.Collapsed : Visibility.Visible;
        _magnifier.Visibility = _picking is { What: What.Icon } ? Visibility.Visible : Visibility.Collapsed;
        if (_box is { } shown)
        {
            _magnifier.Center = (shown.X + (shown.Width / 2), shown.Y + (shown.Height / 2));
        }
    }

    // ---- The list

    private const string Favorites = "favorites"; // of the two areas, the one that isn't the buff bar

    private const string BossBind = Vision.BossBar.BossBindDetector.IconId;

    private void Refresh()
    {
        _list.Children.Clear();
        _list.Children.Add(Heading("Quickslot Bar"));
        _list.Children.Add(BarLine());
        _list.Children.Add(Heading("Skills"));
        foreach (var (id, name) in OwnVideoSetup.Named)
        {
            var skill = Setup.Skills.FirstOrDefault(s => s.Id == id);
            var pick = Small(skill is null ? "Pick Slot" : "Change", () => Pick(new(What.Slot, id, name)), $"Pick the slot of {name}");
            pick.IsEnabled = Setup.Bar is not null;
            _list.Children.Add(Row(skill?.Picture, Label(name), pick, skill is null ? null : Remove(name, () => Setup = Setup with { Skills = [.. Setup.Skills.Where(s => s != skill)] }), id));
        }
        if (_mainOnly)
        {
            AddBuffRows();
            return;
        }
        foreach (var skill in Setup.Skills.Where(s => OwnVideoSetup.Named.All(n => n.Id != s.Id)))
        {
            var most = Combo($"Most charges of {skill.Name}", [.. Enumerable.Range(1, RecordedSkill.ChargesLimit).Select(n => $"{n}")], skill.MostCharges - 1, 56);
            most.Margin = new Thickness(0, 0, 6, 0);
            most.ToolTip = "The most charges it can have";
            most.Visibility = skill.HasCharges ? Visibility.Visible : Visibility.Collapsed;
            most.SelectionChanged += (_, _) => Change(skill.Id, s => s with { MostCharges = most.SelectedIndex + 1 });
            var charges = new CheckBox { Content = "Charges", IsChecked = skill.HasCharges, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Its slot shows how many uses are left and doesn't go dark on every use" };
            charges.Click += (_, _) => Change(skill.Id, s => s with { HasCharges = charges.IsChecked == true });
            charges.Click += (_, _) => most.Visibility = charges.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            var counting = new StackPanel { Orientation = Orientation.Horizontal, Children = { charges, most } };
            _list.Children.Add(Row(skill.Picture, NameBox(skill.Name, name => Change(skill.Id, s => s with { Name = name })), counting,
                Remove(skill.Name, () => Setup = Setup with { Skills = [.. Setup.Skills.Where(s => s.Id != skill.Id)] })));
        }
        var add = Small("+ Add Skills", () => Pick(new(What.NewSkill)));
        add.IsEnabled = Setup.Bar is not null;
        _list.Children.Add(Under(add));

        AddBuffRows();
        foreach (var buff in Setup.Buffs.Where(b => b.Id != OwnVideoSetup.RingId))
        {
            _list.Children.Add(Row(buff.Picture,
                NameBox(buff.Name, name => Setup = Setup with { Buffs = [.. Setup.Buffs.Select(b => b.Id == buff.Id ? b with { Name = name } : b)] }),
                Small(buff.Picture is null ? "Box Icon" : "Redo", () => Pick(new(What.Icon, buff.Id, buff.Name)), $"Box the icon of {buff.Name}"),
                Remove(buff.Name, () => Setup = Setup with { Buffs = [.. Setup.Buffs.Where(b => b.Id != buff.Id)] })));
        }
        var addBuff = Under(Small("+ Add Buff", AddBuff));
        var calibrated = Calibrated();
        if (calibrated.Icons.Any(i => i.Id != BossBind && Setup.Buffs.All(b => b.Id != i.Id)))
        {
            var button = Small("+ Calibrated Buff", () => { }, "Look for a buff whose icon you have calibrated for the game");
            button.Click += (_, _) => Offer(button, calibrated);
            addBuff.Children.Add(button);
        }
        _list.Children.Add(addBuff);

        _list.Children.Add(Heading("Bind"));
        _list.Children.Add(Row(Setup.Bind?.Picture, Label("Bind", "Its icon under the boss's HP bar"),
            Small(Setup.Bind is null ? "Box Icon" : "Redo", () => Pick(new(What.Icon, BossBind, "Bind")), "Box the icon of the bind"),
            Setup.Bind is null ? null : Remove("Bind", () => Setup = Setup with { Bind = null })));
        if (Setup.Bind is null && calibrated.Icons.FirstOrDefault(i => i.Id == BossBind) is { } bind)
        {
            _list.Children.Add(Under(Small("Use the Calibrated Icon", () => UseCalibrated(bind), "Look for the bind by the icon you have calibrated for the game")));
        }
    }

    // The areas and the ring, which has its row in both kinds of window.
    private void AddBuffRows()
    {
        _list.Children.Add(Heading("Buffs"));
        if (Setup.Buffs.Count > 0 || Setup.HasArea)
        {
            _list.Children.Add(Row(null, Label("Buff Area", Setup.BuffArea is not null ? "Drawn" : Setup.HasArea ? "Not drawn" : "Needed to find buffs"),
                Small(Setup.BuffArea is null ? "Draw" : "Redraw", () => Pick(new(What.Area)), "Draw where buffs show"),
                Setup.BuffArea is null ? null : Remove("the buff area", () => Setup = Setup with { BuffArea = null }), picture: false));
            _list.Children.Add(Row(null, Label("Favorites Panel", Setup.Favorites is null ? "If your favorite buffs show apart" : "Drawn"),
                Small(Setup.Favorites is null ? "Draw" : "Redraw", () => Pick(new(What.Area, Favorites)), "Draw where favorite buffs show"),
                Setup.Favorites is null ? null : Remove("the favorites panel", () => Setup = Setup with { Favorites = null }), picture: false));
        }
        var ring = Setup.Buffs.FirstOrDefault(b => b.Id == OwnVideoSetup.RingId);
        _list.Children.Add(Row(ring?.Picture, Label(OwnVideoSetup.RingName, "Its buff icon"),
            Small(ring?.Picture is null ? "Box Icon" : "Redo", () => BoxRing(), $"Box the buff icon of {OwnVideoSetup.RingName}"),
            ring is null ? null : Remove(OwnVideoSetup.RingName, () => Setup = Setup with { Buffs = [.. Setup.Buffs.Where(b => b != ring)] })));
    }

    private CalibratedIcons Calibrated() => _picture is { } picture ? _calibrated(picture.Size, Setup.UiScale) : CalibratedIcons.None;

    private void Offer(Button under, CalibratedIcons icons)
    {
        var menu = new ContextMenu { PlacementTarget = under, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.SetResourceReference(StyleProperty, "ThemedMenu");
        foreach (var icon in icons.Icons.Where(i => i.Id != BossBind && Setup.Buffs.All(b => b.Id != i.Id)))
        {
            var item = new MenuItem
            {
                Header = new TextBlock { Text = icon.Name },
                Icon = new Image { Source = BitmapConversion.ToBitmapSource(icon.Picture!), Width = 18, Height = 18 },
            };
            item.Click += (_, _) => UseCalibrated(icon);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    /// <summary>Takes a copy of a calibrated icon; the calibration stays as it is.</summary>
    internal void UseCalibrated(VideoIcon icon)
    {
        Setup = icon.Id == BossBind ? Setup with { Bind = icon with { Name = "Bind" } }
            : Setup with { Buffs = [.. Setup.Buffs, icon] };
        if (!Setup.HasArea && Calibrated() is var calibrated)
        {
            Setup = Setup with { BuffArea = calibrated.BuffArea, Favorites = calibrated.Favorites };
        }
        Pick(icon.Id != BossBind && !Setup.HasArea ? new(What.Area) : null);
    }

    private void Change(string id, Func<VideoSkill, VideoSkill> to) =>
        Setup = Setup with { Skills = [.. Setup.Skills.Select(s => s.Id == id ? to(s) : s)] };

    internal void AddBuff()
    {
        var number = _nextId++;
        var buff = new VideoIcon(OwnVideoSetup.BuffPrefix + number, $"Buff {Setup.Buffs.Count(b => b.Id != OwnVideoSetup.RingId) + 1}", null, null);
        Setup = Setup with { Buffs = [.. Setup.Buffs, buff] };
        Pick(IconIn(buff.Id, buff.Name));
    }

    internal void BoxRing() => Pick(IconIn(OwnVideoSetup.RingId, OwnVideoSetup.RingName));

    internal void PickSlot(string id, string name) => Pick(new(What.Slot, id, name));

    internal void AddSkills() => Pick(new(What.NewSkill));

    internal void BoxIcon(string id, string name) => Pick(new(What.Icon, id, name));

    internal void DrawArea(PixelRect area, bool favorites = false)
    {
        Pick(new(What.Area, favorites ? Favorites : ""));
        Drawn(area);
    }

    private StackPanel BarLine()
    {
        var side = Combo("Side of the quickslot bar", ["Left", "Right"], Setup.Bar is not { } bar ? -1 : bar.Alignment == QuickslotAlignment.Left ? 0 : 1, 84);
        var columns = Combo("Columns of the quickslot bar", [.. Enumerable.Range(1, UiLayout.MaxQuickslotColumns).Select(n => $"{n} columns")], (Setup.Bar?.Columns ?? UiLayout.MaxQuickslotColumns) - 1, 108);
        var ui = Combo("UI size of the video", ["Default", "Ideal"], Setup.UiScale == UiLayout.IdealUi ? 1 : 0, 88);
        foreach (var box in new[] { side, columns, ui })
        {
            box.SelectionChanged += (_, _) =>
            {
                if (side.SelectedIndex >= 0) // not chosen yet for a bar that wasn't found
                {
                    SetBar(
                        new QuickslotBarSetup(side.SelectedIndex == 0 ? QuickslotAlignment.Left : QuickslotAlignment.Right, columns.SelectedIndex + 1),
                        ui.SelectedIndex == 1 ? UiLayout.IdealUi : UiLayout.DefaultUi);
                }
            };
        }
        var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { side, columns, ui } };
        return new StackPanel
        {
            Children =
            {
                Muted(Setup.Bar is null ? "Not found in the video. Choose its side, then the rest until the boxes in the picture line up with the slots." : "If the boxes in the picture don't line up with the slots, change this."),
                line,
            },
        };
    }

    internal void SetBar(QuickslotBarSetup bar, string uiScale)
    {
        // The slots picked before were cut out of other places.
        Setup = Setup with { Bar = bar, UiScale = uiScale, Skills = bar == Setup.Bar && uiScale == Setup.UiScale ? Setup.Skills : [] };
        Dispatcher.BeginInvoke(() => Pick(null)); // the boxes are drawn anew: not while one of them is telling of its change
    }

    private static ComboBox Combo(string name, string[] choices, int selected, double width)
    {
        var box = new ComboBox { Width = width, ItemsSource = choices, SelectedIndex = selected, Margin = new Thickness(0, 4, 6, 0) };
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static Border Row(TemplateImage? image, FrameworkElement text, FrameworkElement action, FrameworkElement? remove, string? id = null, bool picture = true)
    {
        var line = new DockPanel { Tag = id };
        if (picture)
        {
            var frame = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 10, 0), Child = image is null ? null : new Image { Source = BitmapConversion.ToBitmapSource(image), Width = 32, Height = 32 } };
            frame.SetResourceReference(Border.BackgroundProperty, "Theme.Control");
            DockPanel.SetDock(frame, Dock.Left);
            line.Children.Add(frame);
        }
        if (remove is not null)
        {
            DockPanel.SetDock(remove, Dock.Right);
            line.Children.Add(remove);
        }
        DockPanel.SetDock(action, Dock.Right);
        line.Children.Add(action);
        line.Children.Add(text);
        return new Border { Padding = new Thickness(0, 4, 0, 4), Child = line };
    }

    private static StackPanel Label(string name, string? note = null)
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = name } } };
        if (note is not null)
        {
            panel.Children.Add(Muted(note));
        }
        return panel;
    }

    private static TextBox NameBox(string name, Action<string> renamed)
    {
        var box = new TextBox { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), MaxLength = 40 };
        AutomationProperties.SetName(box, $"Name of {name}");
        box.TextChanged += (_, _) =>
        {
            if (box.Text.Trim() is { Length: > 0 } clean)
            {
                renamed(clean);
            }
        };
        return box;
    }

    private Button Remove(string name, Action remove) => Small("×", () =>
    {
        remove();
        Pick(null);
    }, $"Remove {name}");

    private static Button Small(string text, Action click, string? tip = null)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
        if (tip is not null)
        {
            AutomationProperties.SetName(button, tip);
        }
        button.Click += (_, _) => click();
        return button;
    }

    private static StackPanel Under(Button button) => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { button } };

    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) };

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(StyleProperty, "Muted");
        return block;
    }
}
