using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Quickslots;
using MapleOverlay.App.Theme;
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
    private readonly TextBlock _file = new() { Text = "No video picked", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly SectionPicker _section = new() { Width = 560 };
    private readonly StackPanel _choices = new();
    private readonly RadioButton _damage = Choice("Damage and boss HP only", isOn: true);
    private readonly RadioButton _slots = Choice("Also the burst, mini burst and origin");
    private readonly RadioButton _character = Choice("Everything set up for a character");
    private readonly ComboBox _characters = new() { Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Slot[] _picks = [new("Burst"), new("Mini burst"), new("Origin")];
    private readonly StackPanel _slotRow = new() { Orientation = Orientation.Horizontal };
    private readonly ProgressBar _progress = new() { Height = 6, Maximum = 1, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button _browse = AppDialog.Button("Pick a video", null);
    private FightVideoJob? _job;
    private VideoSlots? _seen;
    private CancellationTokenSource? _working;

    /// <param name="characters">The player's characters.</param>
    /// <param name="activeId">The character picked at first.</param>
    /// <param name="jobFor">What reads a file.</param>
    /// <param name="setupOf">What is set up for a character, by its id.</param>
    /// <param name="keep">Saves the fights found and shows them; may throw.</param>
    public ReadVideoWindow(
        IReadOnlyList<(string Id, string Name)> characters, string activeId, Func<string, FightVideoJob> jobFor,
        Func<string, FightVideoSetup> setupOf, Func<IReadOnlyList<SavedFight>, Task> keep)
    {
        (_jobFor, _setupOf, _keep) = (jobFor, setupOf, keep);
        Title = "Read a video";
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
        foreach (var choice in new[] { _damage, _slots, _character })
        {
            choice.Checked += (_, _) => Refresh();
        }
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
        _progress.SetResourceReference(ForegroundProperty, "Theme.Accent");
        _progress.SetResourceReference(BackgroundProperty, "Theme.Control");
        DockPanel.SetDock(_browse, Dock.Right);
        var heading = new TextBlock { Text = "What to Look For", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) };
        _slotRow.Margin = new Thickness(24, 2, 0, 8);
        _characters.Margin = new Thickness(24, 2, 0, 0);
        foreach (var child in new UIElement[]
        {
            heading, _damage, _slots, Note("Click each one and pick its slot from a picture of the video. Leave out what you don't have."), _slotRow,
            _character, Note("Its watched skills, buffs and binds, with the quickslots where they are in the app now."), _characters,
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

    internal IReadOnlyList<Button> SlotButtons => [.. _picks.Select(p => p.Button)];

    /// <summary>Asks for a video file; null for none.</summary>
    internal Func<string?> PickVideo { get; set; } = () =>
    {
        var dialog = new OpenFileDialog { Title = "Pick a video of a fight", Filter = VideoTypes.Filter };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    };

    /// <summary>Lets the player pick one slot; null for none.</summary>
    internal Func<SlotPickRequest, VideoSlots, PickedSlot?> PickSlot { get; set; } = (request, slots) =>
    {
        var picker = new SlotPickerWindow(request, slots.Columns, slots.Pictures);
        picker.ShowDialog();
        return picker.Picked.Count > 0 ? picker.Picked[0] : null;
    };

    /// <summary>
    /// Takes a file; what was picked in another one no longer holds. It can be read at once, and whole; a section can be
    /// chosen when the task is done, which is once the video's length is known.
    /// </summary>
    internal async Task UseAsync(string path)
    {
        var job = _job = _jobFor(path);
        _seen = null;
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

    internal async Task PickSlotAsync(Slot pick)
    {
        _slots.IsChecked = true;
        if (_job is not { } job || _working is not null)
        {
            return;
        }
        if (_seen is null && !await WorkAsync("Looking for the quickslots...", async cancel => _seen = await job.SlotsAsync(_section.Section, cancel)))
        {
            return;
        }
        if (_seen is not { } slots)
        {
            _status.Text = "The quickslots weren't found in this video. They have to be in sight for most of the section that is read, at the game's own size.";
            return;
        }
        var taken = _picks.Where(p => p != pick).Select(p => p.Picked?.Slot).OfType<QuickslotSlot>().ToHashSet();
        var request = new SlotPickRequest(
            $"{pick.Name}: pick its slot", $"Click the {pick.Name.ToLowerInvariant()}'s slot.", taken, pick.Picked?.Slot, Multiple: false, Room: 1, TakenNote: "already picked");
        if (PickSlot(request, slots) is { } picked)
        {
            pick.Set(picked);
        }
        Refresh();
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
            result = await job.ReadAsync(_section.Section, Setup(), _seen?.Layout, progress, cancel);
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
        } + Cut(result);
    }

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
        _slots.IsChecked == true ? FightVideoSetup.Slots(_picks[0].Picked?.Slot, _picks[1].Picked?.Slot, _picks[2].Picked?.Slot)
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
        Start.IsEnabled = idle && _job is not null && (_slots.IsChecked != true || _picks.Any(p => p.Picked is not null));
        Cancel.Content = idle ? "Close" : "Cancel";
    }

    private static RadioButton Choice(string text, bool isOn = false) =>
        new() { Content = text, IsChecked = isOn, GroupName = "what", Margin = new Thickness(0, 6, 0, 2) };

    private static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24, 0, 0, 4) };
        note.SetResourceReference(StyleProperty, "Muted");
        return note;
    }

    /// <summary>One of the three skills: its name over the picture of its slot.</summary>
    internal sealed class Slot
    {
        public Slot(string name)
        {
            Name = name;
            Button = new Button { Width = 46, Height = 46, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = $"Pick the {name.ToLowerInvariant()}'s slot" };
            AutomationProperties.SetName(Button, name);
            View = new StackPanel { Margin = new Thickness(0, 0, 18, 0), Children = { new TextBlock { Text = name, Margin = new Thickness(0, 0, 0, 4) }, Button } };
            Set(null);
        }

        public string Name { get; }

        public Button Button { get; }

        public StackPanel View { get; }

        public PickedSlot? Picked { get; private set; }

        public void Set(PickedSlot? picked)
        {
            Picked = picked;
            Button.Content = picked?.Picture is { } picture ? new Image { Source = SlotPictures.ToSource(picture), Width = 40, Height = 40 } : picked is null ? "+" : "Set";
        }
    }
}
