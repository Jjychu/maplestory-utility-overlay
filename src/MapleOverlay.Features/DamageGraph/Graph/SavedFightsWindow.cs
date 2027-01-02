using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Where graphs are opened.</summary>
internal enum GraphPlace
{
    /// <summary>Each in a window of its own.</summary>
    OwnWindows,

    /// <summary>Together in a new window.</summary>
    OneWindow,

    /// <summary>With the graphs of the window last used.</summary>
    OpenWindow,
}

/// <summary>
/// All saved fights: at the left "Recent", the characters or bosses the fights are grouped by and the player's groups to choose from, then the fights of the chosen one by day,
/// character or boss, newest first, with the picture taken at their start. The picked ones can be named, put in a group, opened as graphs and deleted. The fights are read one by one while the
/// window has nothing else to do.
/// </summary>
internal sealed partial class SavedFightsWindow : Window
{
    private const double SmallWidth = 96, SmallHeight = 54;

    private readonly IFightStore _store;
    private readonly Action<IReadOnlyList<string>, GraphPlace> _openGraphs;
    private readonly Action<string> _edited;
    private readonly Func<string, string, string, bool> _confirm;
    private readonly Func<string, string?>? _characterName;
    private readonly Func<IReadOnlyList<string>> _bossNames;
    private readonly Dictionary<string, (FightLine? Line, ImageSource? Small)> _read = [];
    private readonly Dictionary<string, Button> _shown = [];
    private readonly StackPanel _places = new(), _rows = new(); // a panel for each section in the latter
    private readonly FloatingCard _card = new();
    private readonly Grid _root = new() { Focusable = true, FocusVisualStyle = null };
    private readonly ContentControl _side = new() { Focusable = false };
    private readonly TextBlock _count = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private FrameworkElement? _temporary; // says that the picked fight is
    private int _round;

    /// <param name="edited">Called with the name of a fight that was renamed or deleted, or whose picture was.</param>
    /// <param name="confirm">Asks before deleting: title, question, name of the button.</param>
    /// <param name="characterName">The name of a character by its id; null for one that isn't there any more.</param>
    /// <param name="bossNames">The names given to bosses so far.</param>
    /// <param name="by">What the fights are under at first.</param>
    /// <param name="byChosen">Keeps what the player chose for that.</param>
    public SavedFightsWindow(IFightStore store, Action<IReadOnlyList<string>, GraphPlace> openGraphs, Action<string> edited, Func<string, string, string, bool> confirm,
        Func<string, string?>? characterName = null, Func<IReadOnlyList<string>>? bossNames = null,
        FightsBy by = FightsBy.Day, Action<FightsBy>? byChosen = null)
    {
        (_store, _openGraphs, _edited, _confirm, _characterName) = (store, openGraphs, edited, confirm, characterName);
        _bossNames = bossNames ?? (() => []);
        _by = by;
        Recording = new LinkedRecording(this, store, (name, what, change) =>
        {
            if (!Edit(name, what, change))
            {
                return false;
            }
            if (_picked.Count == 1 && Picked == name)
            {
                ShowPicked();
            }
            return true;
        });
        Closed += (_, _) => Recording.Close();
        Title = "Saved Fights";
        Width = 960;
        Height = 680;
        MinWidth = 720;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;

        var folder = new Button { Content = "Open Folder", ToolTip = "The saved fights and their pictures, as files", HorizontalAlignment = HorizontalAlignment.Left };
        folder.Click += (_, _) => OpenFolder(_store.Folder);
        _count.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        DockPanel.SetDock(folder, Dock.Right);
        var foot = new DockPanel { Margin = new Thickness(6, 8, 8, 0), Children = { folder, _count } };
        DockPanel.SetDock(foot, Dock.Bottom);
        var list = new DockPanel { Children = { foot, ByChoice(byChosen), new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _rows } } };
        var page = new Grid
        {
            Margin = new Thickness(12),
            ColumnDefinitions = { new() { Width = new GridLength(190) }, new(), new() { Width = new GridLength(290) } },
        };
        Grid.SetColumn(list, 1);
        Grid.SetColumn(_side, 2);
        page.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _places });
        page.Children.Add(list);
        page.Children.Add(_side);
        _root.Children.Add(page);
        _root.Children.Add(_card);
        Content = _root;
        PreviewMouseDown += (_, e) =>
        {
            if (Keyboard.FocusedElement is TextBox { IsMouseOver: false })
            {
                LetGo(); // a click on nothing in particular leaves the focus where it was
            }
            _card.Pressed(e);
        };
        Loaded += (_, _) => LetGo();
        Closing += (_, _) => LetGo(); // keeps what is being typed
        SizeChanged += (_, _) => _card.Place();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _card.About is not null)
            {
                _card.Close();
                e.Handled = true;
            }
        };
        Closed += (_, _) => _round++; // the rest isn't read
        Refresh();
    }

    /// <summary>The name of the fight picked last, or null.</summary>
    internal string? Picked => _picked.LastOrDefault();

    /// <summary>Lists the fights anew, after one was saved or deleted. The picked one stays picked if it is still there.</summary>
    public void Refresh()
    {
        _round++;
        _rows.Children.Clear();
        _shown.Clear();
        var names = _store.List();
        _count.Text = "";
        _picked.RemoveAll(p => !names.Contains(p) || !IsHere(p));
        ShowPlaces();
        if (names.Count == 0)
        {
            ShowNote("No fight saved yet.");
        }
        else if (Picked is null)
        {
            ShowNote("");
        }
        Next(new Queue<string>(names), _round);
    }

    private void Next(Queue<string> names, int round)
    {
        // What was read before is there at once.
        while (names.TryPeek(out var known) && _read.ContainsKey(known))
        {
            Add(names.Dequeue());
        }
        if (names.Count == 0)
        {
            if ((_place is not null || _within != default) && _shown.Count == 0)
            {
                Go(null); // what was listed went with its last fight
            }
            return;
        }
        Dispatcher.InvokeAsync(() =>
        {
            if (round == _round)
            {
                Read(names.Peek());
                ShowPlaces();
                Next(names, round);
            }
        }, DispatcherPriority.Background);
    }

    private void Read(string name) => _read[name] = _store.Load(name) is { } fight
        ? (FightLine.Of(fight, NameOfCharacter(fight)), FightPicture.Decode(_store.Picture(name), (int)SmallWidth * 2))
        : (null, null);

    // Looked up each time: a saved fight holds the id alone.
    private string? NameOfCharacter(SavedFight fight) => fight.Character is { } id ? _characterName?.Invoke(id) : null;

    private void Add(string name)
    {
        if (_read[name].Line is not { } line)
        {
            return; // can't be read
        }
        if (!IsHere(name))
        {
            return;
        }
        var row = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6), Margin = new Thickness(0, 0, 8, 2) };
        row.SetResourceReference(StyleProperty, "Plain");
        row.Click += (_, _) => Clicked(name, Keyboard.Modifiers);
        row.MouseDoubleClick += (_, _) => _openGraphs([name], GraphPlace.OwnWindows);
        Menus.Add(row, () => MenuOf(name));
        LetDrag(row, name);
        _shown[name] = row;
        Fill(name);
        SectionFor(line).Children.Add(row);
        _count.Text = _shown.Count == 1 ? "1 fight" : $"{_shown.Count} fights";
        if (Picked is null)
        {
            Pick(name); // the newest
        }
        else if (_picked.Contains(name))
        {
            Mark(row, true);
        }
    }

    // The row's own things, also after its fight was renamed or its picture deleted.
    private void Fill(string name)
    {
        var (line, small) = _read[name];
        var row = _shown[name];
        var time = line!.Made.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (_by != FightsBy.Day)
        {
            time = $"{FightList.Day(line.Made.Date, DateTime.Today)} {time}"; // no heading says it
        }
        var details = $"{line.Length}, {(line.Damage == "not read" ? "damage not read" : line.Damage)}";
        var last = Muted(string.Join("  •  ", new[] { line.VideoDate, line.BossHp, _place is null ? line.Group : null, _by is FightsBy.Character or FightsBy.CharacterAndBoss ? null : line.Character, _by is FightsBy.Boss or FightsBy.CharacterAndBoss ? null : line.Boss }.Where(t => !string.IsNullOrEmpty(t))));
        var second = Muted(details);
        if (line.Temporary)
        {
            var temporary = new System.Windows.Documents.Run("Temporary");
            temporary.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Warn");
            second.Text = "";
            second.Inlines.AddRange(new System.Windows.Documents.Inline[] { temporary, new System.Windows.Documents.Run("  •  " + details) });
            details = "temporary, " + details;
        }
        var words = new StackPanel
        {
            Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = $"{time}  {line.Kind}", FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = line.Title },
                second, last,
            },
        };
        var picture = Frame(small, SmallWidth, SmallHeight, "No picture");
        DockPanel.SetDock(picture, Dock.Left);
        row.Content = new DockPanel { Children = { picture, words } };
        row.ToolTip = line.Notes;
        AutomationProperties.SetName(row, string.Join(", ", new[] { time, line.Kind, details, last.Text }.Where(t => t.Length > 0)));
    }

    private static void Mark(Button row, bool picked)
    {
        if (picked)
        {
            row.SetResourceReference(BackgroundProperty, "Theme.AccentSoft");
        }
        else
        {
            row.ClearValue(BackgroundProperty);
        }
    }

    private void ShowPicked()
    {
        if (_picked.Count > 1)
        {
            ShowSeveral();
            return;
        }
        var name = Picked!;
        if (_store.Load(name) is not { } fight)
        {
            ShowNote("This fight can't be read.");
            return;
        }
        var file = _store.Picture(name);
        var large = FightPicture.Decode(file);

        var deletePicture = Plain("Delete Picture", () => DeletePictures([name]));
        deletePicture.IsEnabled = file is not null;
        var buttons = new WrapPanel
        {
            Margin = new Thickness(0, 12, 0, 0),
            Children =
            {
                Primary("Open Graph", () => _openGraphs([name], GraphPlace.OwnWindows)), AddToOpen([name]), RecordingButton(name, fight), GroupButton([name]),
                deletePicture, Danger("Delete Fight", () => DeleteFights([name])),
            },
        };

        var label = new TextBlock { Text = "Name", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(label, Dock.Left);
        var naming = new DockPanel
        {
            Children =
            {
                label,
                TextKept("Name of the Fight", fight.Title, "What this fight is called in the lists. Enter saves it, Esc puts the old name back.",
                    text => Edit(name, "rename the fight", () => _store.Rename(name, text))),
            },
        };
        var notesLabel = new TextBlock { Text = "Notes", VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0), Width = 40 };
        label.Width = notesLabel.Width;
        label.Margin = default;
        DockPanel.SetDock(notesLabel, Dock.Left);
        var notes = TextKept("Notes", fight.Notes, "Anything you want to remember about this fight. Saved when you click elsewhere; Esc puts the old text back.",
            text => Edit(name, "save the notes", () => _store.SetNotes(name, text)), lines: true);
        var noting = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { notesLabel, notes } };
        var described = (fight with { Title = null }).Describe();
        var about = Muted(NameOfCharacter(fight) is { } character ? $"{described}\nRecorded on {character}" : described);
        about.TextWrapping = TextWrapping.Wrap;
        about.Margin = new Thickness(0, 10, 0, 0);

        var picture = new Border { Margin = new Thickness(0, 0, 0, 12), Child = Frame(large, 0, 0, fight.Kind == FightKind.Boss ? "No picture was kept of this fight" : "Pictures are taken of boss fights only") };
        var side = new Grid { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, RowDefinitions = { new(), new() { Height = GridLength.Auto } } };
        var words = new StackPanel { Children = { naming, noting, about } };
        _temporary = null;
        if (fight.Temporary)
        {
            var why = Muted("Temporary: a newer boss fight will replace it. Keep it, name it or add anything to it, and it stays.");
            (why.TextWrapping, why.Margin) = (TextWrapping.Wrap, new Thickness(0, 0, 0, 6));
            why.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
            var keep = Primary("Keep Fight", () => KeepFights([name]));
            keep.HorizontalAlignment = HorizontalAlignment.Left;
            _temporary = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Children = { why, keep } };
            words.Children.Add(_temporary);
        }
        words.Children.Add(buttons);
        if (fight.Kind == FightKind.Boss)
        {
            var bossLabel = new TextBlock { Text = "Boss", VerticalAlignment = VerticalAlignment.Center, Width = notesLabel.Width };
            DockPanel.SetDock(bossLabel, Dock.Left);
            var boss = TextKept("Boss", fight.Boss, "Which boss it was.",
                text => Edit(name, "name the boss", () => _store.SetBoss(name, text)));
            var used = new Button { Content = "▾", ToolTip = "Names used before", Margin = new Thickness(4, 0, 0, 0), Visibility = _bossNames().Count > 0 ? Visibility.Visible : Visibility.Collapsed };
            AutomationProperties.SetName(used, "Boss names used before");
            used.Click += (_, _) => Menus.Toggle(used, BossMenu(name));
            DockPanel.SetDock(used, Dock.Right);
            words.Children.Insert(1, new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { bossLabel, used, boss } });
        }
        Grid.SetRow(words, 1);
        side.Children.Add(picture);
        side.Children.Add(words);
        _side.Content = side;
    }

    /// <summary>The names used before, to pick a fight's boss from.</summary>
    internal IReadOnlyList<Control> BossMenu(string name) => [.. _bossNames().Select(boss => Menus.Item(boss, () =>
    {
        if (Edit(name, "name the boss", () => _store.SetBoss(name, boss)) && _picked.Count == 1 && Picked == name)
        {
            ShowPicked(); // the box says it too
        }
    }))];

    /// <summary>Takes the focus out of the text box that has it.</summary>
    internal void LetGo() => _root.Focus();

    // A box whose text is saved when it is left; Enter leaves it too, unless it has several lines.
    private TextBox TextKept(string label, string? now, string tip, Func<string?, bool> save, bool lines = false)
    {
        var box = new TextBox { Text = now ?? "", MaxLength = lines ? 2000 : 60, ToolTip = tip };
        if (lines)
        {
            (box.AcceptsReturn, box.TextWrapping, box.VerticalScrollBarVisibility, box.MinLines, box.MaxLines) = (true, TextWrapping.Wrap, ScrollBarVisibility.Auto, 3, 6);
        }
        AutomationProperties.SetName(box, label);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                box.Text = now ?? "";
            }
            else if (e.Key != Key.Enter || (lines && Keyboard.Modifiers != ModifierKeys.Control))
            {
                return;
            }
            Keep();
            LetGo();
            e.Handled = true;
        };
        box.LostKeyboardFocus += (_, _) => Keep();
        return box;

        void Keep()
        {
            var wanted = string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();
            if (wanted != now && save(wanted))
            {
                now = wanted;
            }
        }
    }

    private bool Edit(string name, string what, Action change)
    {
        if (!Try(what, change))
        {
            return false;
        }
        Reread(name);
        _edited(name);
        return true;
    }

    internal LinkedRecording Recording { get; }

    private Button RecordingButton(string name, SavedFight fight)
    {
        if (fight.Recording is not { } path)
        {
            var link = Plain("Link Recording", () => Recording.Link(name, fight));
            link.ToolTip = "Link a video of this fight, to watch it here or beside its graph";
            return link;
        }
        Button? button = null;
        button = Plain("Recording  ▾", () => Menus.Toggle(button!, Recording.Menu(name, fight)));
        button.ToolTip = path;
        return button;
    }

    /// <summary>Something was saved with a fight in a graph window.</summary>
    public void Changed(string name)
    {
        Reread(name);
        if (_picked.Count == 1 && Picked == name)
        {
            ShowPicked();
        }
    }

    // After a change to one fight, its row alone.
    private void Reread(string name)
    {
        var before = _read.GetValueOrDefault(name).Line;
        Read(name);
        if (_picked.Count == 1 && Picked == name && _temporary is not null && _read[name].Line is { Temporary: false })
        {
            _temporary.Visibility = Visibility.Collapsed; // a name or a note was enough
        }
        if (_shown.ContainsKey(name) && _read[name].Line is not null)
        {
            Fill(name);
            if (before is not null && !SectionsOf(before).SequenceEqual(SectionsOf(_read[name].Line!)))
            {
                Refresh(); // its boss was named: it goes under that one
            }
        }
    }

    private bool Try(string what, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning($"Couldn't {what}: {ex.Message}");
            _count.Text = $"Couldn't {what}. The reason is in log.txt.";
            return false;
        }
    }

    private void ShowNote(string text)
    {
        var note = Muted(text);
        (note.HorizontalAlignment, note.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _side.Content = note;
    }

    private static Button Plain(string text, Action click)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6) };
        button.Click += (_, _) => click();
        return button;
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return block;
    }

    // A width of 0 takes the room there is.
    private static FrameworkElement Frame(ImageSource? picture, double width, double height, string without)
    {
        if (picture is not null)
        {
            var image = new Image { Source = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            (image.Width, image.Height) = width > 0 ? (width, height) : (double.NaN, double.NaN);
            return image;
        }
        var note = Muted(without);
        (note.FontSize, note.HorizontalAlignment, note.VerticalAlignment) = (width > 0 ? 10 : 12, HorizontalAlignment.Center, VerticalAlignment.Center);
        var empty = new Border { Child = note, CornerRadius = new CornerRadius(4) };
        empty.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        (empty.Width, empty.Height) = width > 0 ? (width, height) : (double.NaN, 150);
        return empty;
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't open the fights folder: {ex.Message}");
        }
    }
}
