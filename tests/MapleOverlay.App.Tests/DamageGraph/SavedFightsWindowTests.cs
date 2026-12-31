using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.App.Tests.DamageGraph;

public class SavedFightsWindowTests
{
    private readonly Store _store = new();
    private readonly List<string> _opened = [], _edited = [];
    private GraphPlace _place;
    private bool _yes = true;

    public SavedFightsWindowTests()
    {
        var today = DateTime.Today;
        Add("5", InventedFights.ThreePhases() with { Title = "First clear", Notes = "Died once in phase 2.\nBind came late, hold it for the second burst.", StartedUtc = today.AddHours(0.4) }, 1);
        Add("4", InventedFights.BusyBurst() with { StartedUtc = today.AddHours(0.2) }, 2);
        Add("3", InventedFights.OnePhase() with { StartedUtc = today.AddDays(-1).AddHours(20.5) }, 3);
        Add("2", InventedFights.OnePhase() with { Kind = FightKind.Run, BossHp = [], StartedUtc = today.AddDays(-1).AddHours(19) }, 0);
        _store.Fights["1"] = null; // can't be read
    }

    private void Add(string name, SavedFight fight, int picture)
    {
        _store.Fights[name] = fight;
        if (picture > 0)
        {
            _store.Pictures[name] = FightPicture.Encode(Scene(picture));
        }
    }

    [Fact]
    public void Lists_the_fights_that_can_be_read_and_picks_the_newest() => StaThread.Run(() =>
    {
        var window = Open();
        Assert.Equal(4, Rows(window).Count);
        Assert.Contains(All<TextBlock>(window), t => t.Text == "4 fights");
        Assert.Equal("5", window.Picked);
        Assert.Contains(All<TextBlock>(window), t => t.Text == "Today");
        Assert.Contains(All<TextBlock>(window), t => t.Text == "Yesterday");
        Assert.Contains("First clear", Name(Rows(window)[0]));
        Assert.Equal("First clear", Box(window).Text);
        Render(window, "40-saved-fights");

        window.Pick("2");
        Render(window, "41-saved-fights-no-picture");
        Assert.False(Button(window, "Delete Picture").IsEnabled);

        window.Pick("3");
        Press(Button(window, "Open Graph"));
        Assert.Equal(["3"], _opened);
        window.Close();
    });

    [Fact]
    public void A_temporary_fight_says_so_until_it_is_kept_and_a_videos_date_is_told_apart() => StaThread.Run(() =>
    {
        _store.Fights["5"] = _store.Fights["5"]! with { Title = null, Temporary = true };
        _store.Fights["4"] = _store.Fights["4"]! with { Temporary = true, MadeUtc = DateTime.Today.AddHours(0.3), StartedUtc = new DateTime(2026, 3, 4, 21, 5, 0, DateTimeKind.Local) };
        var window = Open();
        Assert.Contains("temporary", Name(Rows(window)[0]));
        Assert.Contains("video of 4 Mar 2026", Name(Rows(window)[1]));
        Assert.StartsWith("00:18", Name(Rows(window)[1]));
        Render(window, "42-temporary-fight");

        Press(Button(window, "Keep Fight"));
        Assert.False(_store.Fights["5"]!.Temporary);
        Assert.DoesNotContain("temporary", Name(Rows(window)[0]));
        Assert.Contains(window.MenuOf("4").OfType<MenuItem>(), i => i.ToString().Contains("Keep Fight", StringComparison.Ordinal));
        Assert.DoesNotContain(window.MenuOf("5").OfType<MenuItem>(), i => i.ToString().Contains("Keep Fight", StringComparison.Ordinal));
        window.Close();
    });

    [Fact]
    public void A_name_shows_in_the_list_at_once() => StaThread.Run(() =>
    {
        var window = Open();
        window.Pick("4");
        Box(window).Text = " Second try ";
        Box(window).RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, 0, Box(window), null) { RoutedEvent = System.Windows.Input.Keyboard.LostKeyboardFocusEvent });

        Assert.Equal("Second try", _store.Fights["4"]!.Title);
        Assert.Contains("Second try", Name(Rows(window)[1]));
        Assert.Equal(["4"], _edited);
        window.Close();
    });

    [Fact]
    public void Enter_and_a_click_elsewhere_let_go_of_the_name_and_leaving_the_notes_saves_them() => StaThread.Run(() =>
    {
        var window = Open();
        (window.WindowStartupLocation, window.Left, window.Top, window.ShowActivated, window.ShowInTaskbar) = (WindowStartupLocation.Manual, -9000, -9000, false, false);
        window.Show();
        Wait();
        Assert.Same(window.Content, FocusManager.GetFocusedElement(window));

        var name = Box(window);
        name.Focus();
        Assert.Same(name, FocusManager.GetFocusedElement(window));
        name.Text = "Again";
        name.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(name)!, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Assert.Same(window.Content, FocusManager.GetFocusedElement(window));
        Assert.Equal("Again", _store.Fights["5"]!.Title);

        var notes = Box(window, "Notes");
        Assert.StartsWith("Died once", notes.Text);
        notes.Focus();
        notes.Text = " Two lines\nof notes ";
        ((UIElement)window.Content).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });
        Assert.Same(window.Content, FocusManager.GetFocusedElement(window));
        Assert.Equal("Two lines\nof notes", _store.Fights["5"]!.Notes);

        Box(window, "Notes").Focus();
        Box(window, "Notes").Text = "";
        window.Close(); // saves too
        Assert.Null(_store.Fights["5"]!.Notes);
    });

    [Fact]
    public void Deletes_only_after_a_yes_and_goes_on_to_the_next_older_fight() => StaThread.Run(() =>
    {
        var window = Open();
        window.Pick("4");
        _yes = false;
        Press(Button(window, "Delete Fight"));
        Press(Button(window, "Delete Picture"));
        Assert.Equal(5, _store.Fights.Count);
        Assert.Equal(3, _store.Pictures.Count);

        _yes = true;
        Press(Button(window, "Delete Picture"));
        Assert.False(_store.Pictures.ContainsKey("4"));
        Assert.Equal("4", window.Picked);
        Press(Button(window, "Delete Fight"));
        Wait();
        Assert.False(_store.Fights.ContainsKey("4"));
        Assert.Equal("3", window.Picked);
        Assert.Equal(3, Rows(window).Count);
        window.Close();
    });

    [Fact]
    public void Says_so_when_deleting_fails_and_when_there_is_nothing() => StaThread.Run(() =>
    {
        var window = Open();
        _store.Fails = true;
        Press(Button(window, "Delete Fight"));
        Assert.Contains(All<TextBlock>(window), t => t.Text.StartsWith("Couldn't delete fight", StringComparison.Ordinal));
        Assert.Empty(_edited);

        _store.Fights.Clear();
        window.Refresh();
        Assert.Contains(All<TextBlock>(window), t => t.Text == "No fight saved yet.");
        window.Close();
    });

    [Fact]
    public void Recent_and_the_groups_are_chosen_in_their_own_column() => StaThread.Run(() =>
    {
        _store.Fights["2"] = _store.Fights["2"]! with { Group = "Training" };
        var window = Open();
        Assert.Equal(["Recent, 4 fights", "Group Training, 1 fight"], Places(window).Select(Name));
        Assert.Equal(4, Rows(window).Count); // in Recent also those in groups
        Assert.EndsWith("Training", Name(Rows(window)[3]));

        window.MoveTo(["4", "3"], "Bosses");
        window.MoveTo(["5"], "bosses"); // the same one
        Assert.Equal(["Recent, 4 fights", "Group Bosses, 3 fights", "Group Training, 1 fight"], Places(window).Select(Name));
        Assert.Equal("Bosses", _store.Fights["5"]!.Group);
        Assert.Equal(4, Rows(window).Count);
        Press(Places(window)[1]);
        Assert.Equal((3, "5"), (Rows(window).Count, window.Picked));
        Render(window, "42-groups");

        Choose(window.MenuOfGroup("Training"), "Pick All Fights in It");
        Assert.Equal(["2"], window.AllPicked);
        Choose(window.MenuOfGroup("Training"), "Rename Group");
        All<TextBox>(window).Single(b => Name(b) == "Name of the Group").Text = "Dummies";
        Press(Button(window, "Rename"));
        Assert.Equal("Dummies", _store.Fights["2"]!.Group);
        Assert.Single(Rows(window)); // still in it

        // Out of the group that is listed: it goes from the list, and with its last fight the group goes too.
        Choose(window.MenuOfGroup("Dummies"), "Remove Group, Keep Its Fights");
        Wait();
        Assert.Null(_store.Fights["2"]!.Group);
        Assert.Equal(["Recent, 4 fights", "Group Bosses, 3 fights"], Places(window).Select(Name));
        Assert.Equal((4, "5"), (Rows(window).Count, window.Picked));

        Press(Places(window)[1]);
        window.Pick("5");
        Choose(window.GroupMenu(["5"]), "No Group");
        Assert.Equal((2, "4"), (Rows(window).Count, window.Picked));

        Choose(window.GroupMenu(["4"]), "New Group");
        All<TextBox>(window).Single(b => Name(b) == "Name of the Group").Text = " First clears ";
        Press(Button(window, "Create"));
        Assert.Equal("First clears", _store.Fights["4"]!.Group);
        Assert.Equal(3, Places(window).Count);
        window.Close();
    });

    [Fact]
    public void A_recording_is_linked_to_the_picked_fight_watched_and_unlinked() => StaThread.Run(() =>
    {
        const string Video = @"C:\nowhere\fight.mp4";
        var window = Open();
        window.Recording.PickVideo = () => Video;
        Press(Button(window, "Link Recording"));
        Assert.Equal((Video, Video), (_store.Fights["5"]!.Recording, window.Recording.Shown!.Player.Path));
        Assert.Equal(["5"], _edited);
        Assert.Equal(Video, Button(window, "Recording  ▾").ToolTip);
        Assert.Contains(window.MenuOf("5").OfType<MenuItem>(), i => i.Header as string == "Watch the Recording" || (i.Header as TextBlock)?.Text == "Watch the Recording");
        Render(window, "45-recording-linked");

        window.Recording.Menu("5", _store.Fights["5"]!)[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal((null, null), (_store.Fights["5"]!.Recording, window.Recording.Shown));
        Assert.NotNull(Button(window, "Link Recording"));
        window.Close();
    });

    [Fact]
    public void The_character_and_the_boss_show_with_a_fight_and_the_boss_can_be_named() => StaThread.Run(() =>
    {
        _store.Fights["5"] = _store.Fights["5"]! with { Character = "character-1" };
        _store.Fights["4"] = _store.Fights["4"]! with { Character = "character-9" }; // deleted since
        var window = Open();
        Assert.EndsWith("  •  Hero", Name(Rows(window)[0]));
        Assert.Contains(All<TextBlock>(window), t => t.Text.EndsWith("\nRecorded on Hero", StringComparison.Ordinal));

        var boss = Box(window, "Boss");
        boss.Text = " Big Slime ";
        boss.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, boss, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
        Assert.Equal("Big Slime", _store.Fights["5"]!.Boss);
        Assert.EndsWith("Hero  •  Big Slime", Name(Rows(window)[0]));
        Assert.Equal(["5"], _edited);
        Render(window, "44-character-and-boss");
        window.BossMenu("5")[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(("Slime King", "Slime King"), (_store.Fights["5"]!.Boss, Box(window, "Boss").Text));

        window.Pick("4");
        Assert.DoesNotContain(All<TextBlock>(window), t => t.Text.Contains("Recorded on", StringComparison.Ordinal));
        window.Pick("2"); // a run has no boss
        Assert.DoesNotContain(All<TextBox>(window), b => Name(b) == "Boss");
        window.Close();
    });

    [Fact]
    public void Several_fights_are_picked_with_ctrl_and_shift_and_opened_together() => StaThread.Run(() =>
    {
        var window = Open();
        window.Clicked("4", System.Windows.Input.ModifierKeys.None);
        window.Clicked("2", System.Windows.Input.ModifierKeys.Shift);
        Assert.Equal(["4", "3", "2"], window.AllPicked);
        window.Clicked("3", System.Windows.Input.ModifierKeys.Control);
        Assert.Equal(["4", "2"], window.AllPicked);
        window.Clicked("5", System.Windows.Input.ModifierKeys.Control);
        Assert.Equal(["4", "2", "5"], window.AllPicked);
        Render(window, "43-several-picked");

        Press(Button(window, "Open in One Window"));
        Assert.Equal((GraphPlace.OneWindow, 3), (_place, _opened.Count));
        Choose(window.MenuOf("4"), "Open in Own Windows");
        Assert.Equal((GraphPlace.OwnWindows, 6), (_place, _opened.Count));

        Press(Button(window, "Delete Fights"));
        Wait();
        Assert.Equal(["1", "3"], _store.Fights.Keys.Order());
        Assert.Equal("3", window.Picked);
        Assert.Equal(["4", "2", "5"], _edited);
        window.Close();
    });

    [Fact]
    public void The_menus_of_a_fight_close_with_the_next_click_on_their_button() => StaThread.Run(() =>
    {
        _store.Fights["5"] = InventedFights.ThreePhases() with { Recording = "C:\\fight.mp4" };
        var window = Open();
        Press(Rows(window)[0]);
        Clicks.Toggle(window, () => All<Button>(window).Single(b => Name(b) == "Group"));
        Clicks.Toggle(window, () => All<Button>(window).Single(b => Name(b) == "Boss names used before"));
        Clicks.Toggle(window, () => Button(window, "Recording  ▾"));
        window.Close();
    });

    private static void Choose(IEnumerable<Control> menu, string text) =>
        menu.OfType<MenuItem>().Single(i => (i.Header as TextBlock)?.Text == text).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    private static List<Button> Places(DependencyObject from) =>
        [.. All<Button>(from).Where(b => Name(b).StartsWith("Group ", StringComparison.Ordinal) || Name(b).StartsWith("Recent, ", StringComparison.Ordinal))];

    [Fact]
    public void The_picture_is_a_small_jpeg_no_wider_than_1280() => StaThread.Run(() =>
    {
        var file = FightPicture.Encode(new TemplateImageData(2560, 1440, new byte[2560 * 1440 * 4]));
        var picture = Assert.IsAssignableFrom<BitmapSource>(FightPicture.Decode(file));
        Assert.Equal((1280, 720), (picture.PixelWidth, picture.PixelHeight));
        Assert.Null(FightPicture.Decode([1, 2, 3]));
        Assert.Null(FightPicture.Decode(null));
    });

    private SavedFightsWindow Open()
    {
        var window = new SavedFightsWindow(_store, (names, place) =>
        {
            _opened.AddRange(names);
            _place = place;
        }, _edited.Add, (_, _, _) => _yes, id => id == "character-1" ? "Hero" : null, () => ["Slime King"]);
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        Wait();
        return window;
    }

    private static void Wait() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Render(SavedFightsWindow window, string name)
    {
        var size = new Size(944, 641);
        var root = (FrameworkElement)window.Content;
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        Wait();
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("Theme.Bg"), null, new Rect(size));
        }
        picture.Render(back);
        picture.Render(root);
        Directory.CreateDirectory(folder);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using var file = File.Create(Path.Combine(folder, $"{name}.png"));
        png.Save(file);
    }

    /// <summary>A made-up scene in place of the game: sky, hills and a bar on top.</summary>
    private static TemplateImageData Scene(int kind)
    {
        const int Width = 1280, Height = 720;
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var hill = 480 + (70 * Math.Sin((x / 190.0) + kind)) + (30 * Math.Sin(x / 57.0));
                var (r, g, b) = y is > 20 and < 40 && x is > 300 and < 980 ? (200, 40, 50)
                    : y > hill ? (40 + (kind * 15), 90 - (kind * 12), 70) : (60 + (y / 8), 50 + (kind * 20), 110 + (y / 6));
                var at = ((y * Width) + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = ((byte)b, (byte)g, (byte)r, 255);
            }
        }
        return new TemplateImageData(Width, Height, pixels);
    }

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string Name(DependencyObject element) => AutomationProperties.GetName(element);

    private static TextBox Box(DependencyObject from, string name = "Name of the Fight") => All<TextBox>(from).Single(b => Name(b) == name);

    private static Button Button(DependencyObject from, string content) => All<Button>(from).Single(b => Equals(b.Content, content));

    private static List<Button> Rows(DependencyObject from) => [.. All<Button>(from).Where(b => b.Content is DockPanel)];

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    private sealed class Store : IFightStore
    {
        public Dictionary<string, SavedFight?> Fights { get; } = [];

        public Dictionary<string, byte[]> Pictures { get; } = [];

        public bool Fails { get; set; }

        public string Folder => "";

        public IReadOnlyList<string> List() => [.. Fights.Keys.OrderDescending(StringComparer.Ordinal)];

        public SavedFight? Load(string name) => Fights.GetValueOrDefault(name);

        public SavedFight? LoadLast() => null;

        public byte[]? Picture(string name) => Pictures.GetValueOrDefault(name);

        public void Rename(string name, string? title) => Fights[name] = Fights[name]! with { Title = title };

        public void Keep(string name) => Fights[name] = Fights[name]! with { Temporary = false };

        public void SetNotes(string name, string? notes) => Fights[name] = Fights[name]! with { Notes = notes };

        public void SetGroup(string name, string? group) => Fights[name] = Fights[name]! with { Group = group };

        public void SetBoss(string name, string? boss) => Fights[name] = Fights[name]! with { Boss = boss };

        public void SetRecording(string name, string? path, double? start) => Fights[name] = Fights[name]! with { Recording = path, RecordingStart = start };

        public void Delete(string name)
        {
            if (Fails)
            {
                throw new IOException("In use.");
            }
            Fights.Remove(name);
            Pictures.Remove(name);
        }

        public void DeletePicture(string name) => Pictures.Remove(name);

        public void Save(SavedFight fight) => throw new NotSupportedException();
    }
}
