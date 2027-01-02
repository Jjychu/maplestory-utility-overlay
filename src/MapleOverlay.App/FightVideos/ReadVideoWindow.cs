using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Theme;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using Microsoft.Win32;

namespace MapleOverlay.App.FightVideos;

/// <summary>
/// Makes fight graphs from a video: the player picks the file and what to look for in it, and the fights found are
/// handed over to be saved and shown.
/// </summary>
internal sealed class ReadVideoWindow : Window
{
    private const string SomethingWrong = "Something went wrong. The reason is in log.txt in the settings folder.";

    private readonly Func<string, FightVideoJob> _jobFor;
    private readonly Func<string, FightVideoSetup> _setupOf;
    private readonly Func<IReadOnlyList<SavedFight>, Task> _keep;
    private readonly OwnVideoSetupStore? _setups;
    private readonly TextBlock _file = new() { Text = "No video picked", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly SectionPicker _section = new() { Width = 560 };
    private readonly StackPanel _choices = new();
    private readonly RadioButton _damage = Choice("Damage and Boss HP Only", isOn: true);
    private readonly RadioButton _slots = Choice("Also the Burst, Mini, Origin, Ascent and RoR");
    private readonly RadioButton _character = Choice("Everything Set Up for a Character");
    private readonly RadioButton _own = Choice("Burst, Mini, Origin, Ascent, RoR, Other Skills, Buffs and Bind");
    private readonly Button _setUp = new() { Content = "Set Up", Padding = new Thickness(12, 4, 12, 4), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _ownSum = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly ComboBox _characters = new() { Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Slot[] _picks = [.. OwnVideoSetup.Named.Select(s => new Slot(s.Id, s.Name)), new Slot(OwnVideoSetup.RingId, OwnVideoSetup.RingName)];
    private readonly StackPanel _slotRow = new() { Orientation = Orientation.Horizontal };
    private readonly ProgressBar _progress = new() { Height = 6, Maximum = 1, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button _browse = AppDialog.Button("Pick a Video", null);
    private FightVideoJob? _job;
    private FightVideoLayout? _layout;
    private OwnVideoSetup? _ownSetup, _slotSetup;
    private TimeSpan? _lookedAt; // where setting up was left, to go on there
    private CancellationTokenSource? _working;

    /// <param name="characters">The player's characters.</param>
    /// <param name="activeId">The character picked at first.</param>
    /// <param name="jobFor">What reads a file.</param>
    /// <param name="setupOf">What is set up for a character, by its id.</param>
    /// <param name="keep">Saves the fights found and shows them; may throw.</param>
    /// <param name="setups">Remembers what was set up from a video; null for nowhere.</param>
    public ReadVideoWindow(
        IReadOnlyList<(string Id, string Name)> characters, string activeId, Func<string, FightVideoJob> jobFor,
        Func<string, FightVideoSetup> setupOf, Func<IReadOnlyList<SavedFight>, Task> keep, OwnVideoSetupStore? setups = null)
    {
        (_jobFor, _setupOf, _keep, _setups) = (jobFor, setupOf, keep, setups);
        Title = "Read a Video";
        Width = 950;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        DarkTheme.Apply(this);

        foreach (var (id, name) in characters)
        {
            _characters.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = id == activeId });
        }
        AutomationProperties.SetName(_characters, "Character");
        _characters.SelectionChanged += (_, _) => _character.IsChecked = true;
        _browse.Click += (_, _) =>
        {
            if (PickVideo() is { } path)
            {
                _ = UseAsync(path);
            }
        };
        foreach (var pick in _picks)
        {
            pick.Button.Click += async (_, _) => await PickSlotAsync(pick);
            _slotRow.Children.Add(pick.View);
        }
        foreach (var choice in new[] { _damage, _slots, _own, _character })
        {
            choice.Checked += (_, _) => Refresh();
        }
        _setUp.Click += async (_, _) => await SetUpAsync();
        Start = AppDialog.Button("Read", "Primary");
        Start.Click += async (_, _) => await ReadAsync();
        Cancel = AppDialog.Button("Close", null);
        Cancel.Click += (_, _) =>
        {
            if (_working is { } working)
            {
                working.Cancel();
            }
            else
            {
                Close();
            }
        };
        Closed += (_, _) =>
        {
            _working?.Cancel();
            _section.Close();
        };

        _status.SetResourceReference(StyleProperty, "Muted");
        _ownSum.SetResourceReference(StyleProperty, "Muted");
        _progress.SetResourceReference(ForegroundProperty, "Theme.Accent");
        _progress.SetResourceReference(BackgroundProperty, "Theme.Control");
        DockPanel.SetDock(_browse, Dock.Right);
        var heading = new TextBlock { Text = "What to Look For", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) };
        _slotRow.Margin = new Thickness(24, 2, 0, 8);
        _characters.Margin = new Thickness(24, 2, 0, 0);
        DockPanel.SetDock(_setUp, Dock.Left);
        var ownLine = new DockPanel { Margin = new Thickness(24, 2, 0, 8), Children = { _setUp, _ownSum } };
        foreach (var child in new UIElement[]
        {
            heading, _damage, _slots, Note("Click one to go through the video and pick it where its icon is clean. RoR is found by its buff icon. Leave out what you don't have."), _slotRow,
            _own, Note("All of the above, any other skills, buffs and the bind, set up on the video's own pictures. The game and its calibration aren't needed."), ownLine,
            _character, Note("Its watched skills, buffs and binds, with the quickslots and icons set up for the game."), _characters,
        })
        {
            _choices.Children.Add(child);
        }
        _choices.Margin = new Thickness(22, 0, 0, 0);
        DockPanel.SetDock(_section, Dock.Left);
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new DockPanel { Children = { _browse, _file } },
                new DockPanel { Margin = new Thickness(0, 14, 0, 0), Children = { _section, _choices } },
                _progress, _status, AppDialog.Buttons(Cancel, Start),
            },
        };
        _status.Text = "The video has to show the whole game at its own size, with the Battle Analysis panel open. The better its quality, the fewer gaps.";
        Refresh();
    }

    internal Button Start { get; }

    internal Button Cancel { get; }

    internal string Status => _status.Text;

    internal SectionPicker Section => _section;

    internal RadioButton SlotsChoice => _slots;

    internal RadioButton CharacterChoice => _character;

    internal RadioButton OwnChoice => _own;

    internal string OwnSummary => _ownSum.Text;

    /// <summary>Lets the player set up what to look for on the video's pictures; null if that was cancelled.</summary>
    internal Func<VideoSetupWindow, OwnVideoSetup?> SetUp { get; set; } = window =>
    {
        window.ShowDialog();
        return window.IsDone ? window.Setup : null;
    };

    internal IReadOnlyList<Button> SlotButtons => [.. _picks.Select(p => p.Button)];

    /// <summary>Asks for a video file; null for none.</summary>
    internal Func<string?> PickVideo { get; set; } = () =>
    {
        var dialog = new OpenFileDialog { Title = "Pick a Video of a Fight", Filter = VideoTypes.Filter };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    };

    /// <summary>
    /// Takes a file; what was picked in another one no longer holds. It can be read at once, and whole; a section can be
    /// chosen when the task is done, which is once the video's length is known.
    /// </summary>
    internal async Task UseAsync(string path)
    {
        var job = _job = _jobFor(path);
        (_layout, _ownSetup, _slotSetup, _lookedAt) = (null, null, null, null);
        foreach (var pick in _picks)
        {
            pick.Set(null);
        }
        _file.Text = Path.GetFileName(path);
        _file.ToolTip = path;
        _status.Text = "";
        _section.Open(path);
        Refresh();
        string? wrong = null;
        try
        {
            var length = await job.LengthAsync();
            if (_job == job)
            {
                _section.Length = length;
            }
        }
        catch (VideoException ex)
        {
            Trace.TraceWarning($"Couldn't open a video: {ex}");
            wrong = ex.Message;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceError($"Opening a video failed: {ex}");
            wrong = SomethingWrong;
        }
        if (wrong is not null && _job == job && _working is null)
        {
            _status.Text = wrong;
        }
    }

    // These slots are picked where everything else is, so that a moment can be found at which their icons are clean.
    internal async Task PickSlotAsync(Slot pick)
    {
        _slots.IsChecked = true;
        if (await OpenSetUpAsync(_slotSetup, remembered: false, pick.Id) is not { } made)
        {
            return;
        }
        _slotSetup = made;
        foreach (var each in _picks)
        {
            each.Set(made.Skills.FirstOrDefault(s => s.Id == each.Id)?.Picture ?? made.Buffs.FirstOrDefault(b => b.Id == each.Id)?.Picture);
        }
        Refresh();
    }

    internal async Task SetUpAsync()
    {
        _own.IsChecked = true;
        if (await OpenSetUpAsync(_ownSetup, remembered: true, pick: null) is { } made)
        {
            _ownSetup = made;
            _setups?.Save(made);
            Refresh();
        }
    }

    /// <param name="start">What was set up before in this video; null for nothing.</param>
    /// <param name="remembered">Whether to begin with what was set up for the last video of this size.</param>
    /// <param name="pick">The id of the skill to pick first, for the main skills alone; null for everything.</param>
    private async Task<OwnVideoSetup?> OpenSetUpAsync(OwnVideoSetup? start, bool remembered, string? pick)
    {
        if (_job is not { } job || _working is not null)
        {
            return null;
        }
        var section = _section.Section;
        var length = _section.Length ?? TimeSpan.Zero;
        var at = _lookedAt ?? section.At(0.5, length);
        VideoPictures? pictures = null;
        if (!await WorkAsync("Looking for the quickslots...", async cancel =>
        {
            var layout = start is null ? _layout ??= await job.LayoutAsync(section, cancel) : new FightVideoLayout(start.UiScale, start.Bar);
            pictures = job.Pictures(section, layout.UiScale);
            if (start is null)
            {
                start = new OwnVideoSetup { UiScale = layout.UiScale, Bar = layout.Bar, Found = layout.Bar };
                // What was set up for the last video of this size, to be looked over for this one.
                if (remembered && _setups is not null && await pictures.FrameAsync(at, cancel) is { } picture && _setups.Load(picture.Image.Size) is { } last)
                {
                    start = last.For(layout);
                }
            }
        }))
        {
            pictures?.Dispose();
            return null;
        }
        using var closing = pictures;
        _status.Text = "";
        var window = new VideoSetupWindow(start!, length, at, pictures!, job.IconsFor, pick) { Owner = IsVisible ? this : null };
        var made = SetUp(window);
        _lookedAt = window.At;
        return made;
    }

    internal async Task ReadAsync()
    {
        if (_job is not { } job || _working is not null)
        {
            return;
        }
        FightVideoResult? result = null;
        var began = Stopwatch.GetTimestamp();
        var read = await WorkAsync("Reading...", async cancel =>
        {
            var progress = new Progress<double?>(done =>
            {
                if (_working is not null && done is { } share)
                {
                    (_progress.IsIndeterminate, _progress.Value) = (false, share);
                    _status.Text = TimeLeft(share, Stopwatch.GetElapsedTime(began));
                }
            });
            result = await job.ReadAsync(
                _section.Section, Setup(), (_own.IsChecked == true ? _ownSetup : _slots.IsChecked == true ? _slotSetup : null) is { } by ? new FightVideoLayout(by.UiScale, by.Bar) : _layout, progress, cancel);
            if (result.Fights.Count > 0)
            {
                await _keep(result.Fights);
            }
        });
        if (!read || result is null)
        {
            return;
        }
        _status.Text = result switch
        {
            { Fights.Count: 0, SawBossBar: false, SawDamage: false } =>
                "No fight found: neither a boss's HP bar nor the Battle Analysis panel could be read. The video has to show the whole game at its own size, "
                + "with nothing around it, and in good quality.",
            { Fights.Count: 0 } => $"No fight long enough to save was found{(_section.Section == VideoSection.Whole ? "" : " in this section")}.",
            { SawDamage: false } => $"{Count(result)} saved, but without damage: the Battle Analysis panel couldn't be read. It has to be open, and the video in good quality.",
            _ => $"{Count(result)} saved.",
        } + Cut(result) + (result is { NoIcons: true, Fights.Count: > 0 } ? NoIcons : "");
    }

    internal const string NoIcons = " Its buffs weren't looked for, as their icons aren't calibrated at this size; they can be set up from the video instead.";

    /// <summary>What to say about fights the section cuts; empty if it cuts none.</summary>
    internal static string Cut(FightVideoResult result)
    {
        var only = result.Fights.Count == 1;
        var (first, last) = only ? ("It", "It") : ("The first", "The last");
        const string Start = "was already going at the section's start", End = "was still going at its end";
        return result switch
        {
            { CutAtStart: true, CutAtEnd: true } when only => $" It {Start} and {End}: only the part in between is saved.",
            { CutAtStart: true, CutAtEnd: true } => $" {first} {Start}, and the last {End}: only their parts inside the section are saved.",
            { CutAtStart: true } => $" {first} {Start}: only the part after that is saved.",
            { CutAtEnd: true } => $" {last} was still going at the section's end: only the part up to there is saved.",
            _ => "",
        };
    }

    private static string Count(FightVideoResult result) => result.Fights.Count == 1 ? "1 fight" : $"{result.Fights.Count} fights";

    internal static string TimeLeft(double share, TimeSpan taken)
    {
        var percent = $"Reading... {Math.Floor(share * 100):0}%";
        if (share < 0.03 || taken < TimeSpan.FromSeconds(3))
        {
            return percent;
        }
        var left = taken * ((1 - share) / share);
        return left < TimeSpan.FromMinutes(1) ? $"{percent}, less than a minute left" : $"{percent}, about {Math.Ceiling(left.TotalMinutes):0} min left";
    }

    private FightVideoSetup Setup() =>
        _slots.IsChecked == true && _slotSetup is { } main ? main.ToReading()
        : _own.IsChecked == true && _ownSetup is { } own ? own.ToReading()
        : _character.IsChecked == true && (_characters.SelectedItem as ComboBoxItem)?.Tag is string id ? _setupOf(id)
        : FightVideoSetup.DamageOnly;

    // One piece of work at a time; false if it was cancelled or failed, which the status then says.
    private async Task<bool> WorkAsync(string doing, Func<CancellationToken, Task> work)
    {
        using var working = _working = new CancellationTokenSource();
        _section.Pause();
        _status.Text = doing;
        (_progress.IsIndeterminate, _progress.Value, _progress.Visibility) = (true, 0, Visibility.Visible);
        Refresh();
        try
        {
            await work(working.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Cancelled. Nothing was saved.";
        }
        catch (VideoException ex)
        {
            Trace.TraceWarning($"Couldn't read a video: {ex}");
            _status.Text = ex.Message;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceError($"Reading a video failed: {ex}");
            _status.Text = SomethingWrong;
        }
        finally
        {
            _working = null;
            (_progress.IsIndeterminate, _progress.Visibility) = (false, Visibility.Collapsed);
            Refresh();
        }
        return false;
    }

    private void Refresh()
    {
        var idle = _working is null;
        _browse.IsEnabled = _choices.IsEnabled = _section.IsEnabled = idle;
        foreach (var pick in _picks)
        {
            pick.Button.IsEnabled = _job is not null;
        }
        _setUp.IsEnabled = _job is not null;
        _ownSum.Text = _ownSetup?.Describe() is { Length: > 0 } sum ? $"Looks for {sum}." : "Nothing set up yet.";
        Start.IsEnabled = idle && _job is not null && (_slots.IsChecked != true || _picks.Any(p => p.Picked is not null))
            && (_own.IsChecked != true || _ownSetup?.Describe().Length > 0);
        Cancel.Content = idle ? "Close" : "Cancel";
    }

    private static RadioButton Choice(string text, bool isOn = false) =>
        new() { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = isOn, GroupName = "what", Margin = new Thickness(0, 6, 0, 2) };

    private static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24, 0, 0, 4) };
        note.SetResourceReference(StyleProperty, "Muted");
        return note;
    }

    /// <summary>One of the main skills: its name over the picture of its slot.</summary>
    internal sealed class Slot
    {
        public Slot(string id, string name)
        {
            (Id, Name) = (id, name);
            Button = new Button { Width = 46, Height = 46, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center, ToolTip = id == OwnVideoSetup.RingId ? $"Box the buff icon of \"{name}\"" : $"Pick the slot of \"{name}\"" };
            AutomationProperties.SetName(Button, name);
            var label = id switch { OwnVideoSetup.RingId => "RoR", DamageGraphModule.MiniBurstSkillId => "Mini", _ => name };
            View = new StackPanel { Width = 56, Children = { new TextBlock { Text = label, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) }, Button } };
            Set(null);
        }

        public string Id { get; }

        public string Name { get; }

        public Button Button { get; }

        public StackPanel View { get; }

        public TemplateImage? Picked { get; private set; }

        public void Set(TemplateImage? picked)
        {
            Picked = picked;
            Button.Content = picked is null ? "+" : new Image { Source = BitmapConversion.ToBitmapSource(picked), Width = 40, Height = 40 };
        }
    }
}
