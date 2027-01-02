using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>
/// The graph window with invented fights and the app's theme. With MAPLEOVERLAY_RENDER_DIR set, each picture is also saved there.
/// </summary>
public class FightGraphWindowTests
{
    private const int Width = 1180, Height = 740;

    public static TheoryData<string> Pictures => new(Views.Keys.ToArray());

    private static readonly Dictionary<string, (Func<SavedFight> Fight, GraphOptions Options, Action<FightGraphWindow>? Then)> Views = new()
    {
        ["1-one-phase"] = (InventedFights.OnePhase, new(), null),
        ["2-three-phases"] = (InventedFights.ThreePhases, new(), null),
        ["3-zoomed-in"] = (InventedFights.ThreePhases, new(), w => w.Pane.View.Zoom(6, 500)),
        ["4-pointing"] = (InventedFights.BusyBurst, new(), w => w.Pane.View.PointAt(24.4)),
        ["5-total-with-hp-flipped"] = (InventedFights.OnePhase, new() { FlipBossHp = true, Shown = { [GraphKeys.Total] = true } }, null),
        ["6-hp-in-own-graph"] = (InventedFights.ThreePhases, new() { SeparateBossHp = true, JoinPhases = false }, null),
        ["7-table-open"] = (InventedFights.ThreePhases, new() { TableOpen = true }, null),
        ["8-show-and-colours"] = (InventedFights.BusyBurst, new() { Shown = { [GraphKeys.Bind] = true }, OpenLists = { "Skills", "Buffs and summons", "Unused" }, Unused = { "skill:skill-notifier-5", "buff:charge-1" }, Opacities = { [GraphKeys.Damage] = 0.5 } }, w =>
        {
            w.Pane.ShowOptions(true);
            Arrange(w);
            All<Button>(w).Single(b => Name(b) == "Colour of Boss HP").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }),
        ["9-one-skill-stands-out"] = (InventedFights.BusyBurst, new(), w => w.Pane.View.Highlighted = "skill-notifier-1"),
        ["10-rows-moved"] = (InventedFights.ThreePhases, new() { Rows = { [""] = MovedRows() } }, null),
        ["23-narrow-names-low-chart"] = (InventedFights.ThreePhases, new() { NamesWidth = 60, ChartHeight = 300, Rows = { [""] = MovedRows() } }, w => w.Pane.View.PointerMoved(new Point(w.Pane.View.ChartArea.Right + 2, 100), pressed: false)),
        ["24-small-window"] = (InventedFights.ThreePhases, new(), null),
        ["25-one-line-and-stacked"] = (InventedFights.ThreePhases, new() { Rows = { [""] =
        [
            new() { Items = ["bind", "buff:fatal", "buff:charge-1", "buff:summon-janus"], Height = 26 },
            new() { Items = ["skill:skill-notifier-1"] },
        ] } }, null),
        ["29-folded-transitions"] = (InventedFights.ThreePhases, new() { FoldTransitions = true }, w =>
        {
            w.Pane.PickPhases(null);
            (w.Pane.View.Sections, w.Pane.View.Playing) = ([new Span(126, 156)], 170);
        }),
        ["26-phases-start-over"] = (InventedFights.ThreePhases, new() { JoinPhases = false }, w => w.Pane.PickPhases(null)),
        ["27-phases-1-and-3"] = (InventedFights.ThreePhases, new(), w =>
        {
            w.Pane.PickPhases(null);
            Click(All<CheckBox>(w).Single(b => Name(b).StartsWith("Phase 2,", StringComparison.Ordinal)));
        }),
        ["28-phase-2-alone-starting-over"] = (InventedFights.ThreePhases, new() { JoinPhases = false }, w =>
        {
            w.Pane.PickPhases(null);
            Click(All<CheckBox>(w).Single(b => Name(b).StartsWith("Phase 1,", StringComparison.Ordinal)));
            Click(All<CheckBox>(w).Single(b => Name(b).StartsWith("Phase 3,", StringComparison.Ordinal)));
            w.Pane.View.PointerMoved(new Point(w.Pane.View.Left + 300, 200), pressed: false);
        }),
        ["29-phases-share-the-bar"] = (InventedFights.SharedBar, new(), w => w.Pane.View.PointAt(64)),
        ["20-lines-only"] = (InventedFights.OnePhase, new() { FillDamage = false, RowLines = false, Grid = GridLines.None }, w => w.Pane.PickGrid(null)),
        ["21-panel-as-it-opens"] = (InventedFights.BusyBurst, new(), w => w.Pane.ShowOptions(true)),
        ["16-buffs-in-the-panel"] = (InventedFights.BusyBurst, new() { OpenLists = { "Buffs and summons" } }, w =>
        {
            w.Pane.ShowOptions(true);
            Arrange(w);
            All<Button>(w).Single(b => Name(b) == "Colour of Fatal").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }),
        ["13-dots-with-counts"] = (InventedFights.BusyBurst, new() { Rows = { [""] =
        [
            new() { Items = ["skill:skill-notifier-1"], Place = RowPlace.Over, At = 0.9, Height = 30, Dots = true },
            new() { Items = ["skill:skill-notifier-2"], Height = 30, Dots = true },
            new() { Items = ["skill:charge-3"], Height = 30, Dots = true },
        ] } }, null),
        ["14-all-on-the-chart"] = (InventedFights.ThreePhases, new() { Rows = { [""] =
        [
            new() { Items = ["buff:fatal"], Place = RowPlace.Over, At = 0.84 },
            new() { Items = ["bind", "buff:summon-janus"], Place = RowPlace.Over, At = 0.93 },
            new() { Items = ["skill:skill-notifier-1", "skill:skill-notifier-4"], Place = RowPlace.Over, At = 0.76 },
            new() { Items = ["skill:charge-3"], Place = RowPlace.Over, At = 0.25 },
        ] } }, null),
        ["17-picking-a-fight"] = (InventedFights.ThreePhases, new(), w => w.Pane.PickFight()),
        ["18-many-grid-lines-whole-fight-dps"] = (InventedFights.OnePhase, new() { Grid = GridLines.Many, DpsOfWholeFight = true, Locked = true }, w => w.Pane.PickDps(w.Pane.View)),
        ["19-pointing-at-a-name"] = (InventedFights.ThreePhases, new(), w => w.Pane.View.PointerMoved(new Point(w.Pane.View.LaidRows[0].Area.Right + 14, Middle(w, 0, 0).Y), pressed: false)),
        ["11-pointing-at-a-row"] = (InventedFights.ThreePhases, new(), w => w.Pane.View.PointerMoved(Middle(w, 0, 300), pressed: false)),
        ["12-dragging-a-skill"] = (InventedFights.BusyBurst, new(), w =>
        {
            w.Pane.View.Press(Use(w.Pane.View, "skill:skill-notifier-1"));
            w.Pane.View.PointerMoved(new Point(420, w.Pane.View.ChartArea.Top + 330), pressed: true);
        }),
    };

    [Fact]
    public void Bursts_go_by_their_buttons_by_default_and_a_temporary_fight_can_be_kept() => StaThread.Run(() =>
    {
        var fight = InventedFights.ThreePhases();
        FightMark[] icon = [new(20, FightMarkTypes.BuffAppeared, "skill-notifier-burst-character-1"), new(50, FightMarkTypes.BuffDisappeared, "skill-notifier-burst-character-1")];
        var store = new Store { ["a"] = fight with { Marks = [.. fight.Marks, .. icon], Temporary = true } };
        var window = Open(store, new GraphOptions(), _ => { });
        window.Pane.PickBursts(null);
        Arrange(window);
        string Chosen(string name) => All<ComboBox>(window).Single(b => Name(b) == name).SelectedItem.ToString()!;
        Assert.Equal(("The burst button", "After a set time"), (Chosen("Burst Starts With"), Chosen("Burst Ends")));
        Assert.Equal(("The mini burst button", "After a set time"), (Chosen("Mini Burst Starts With"), Chosen("Mini Burst Ends")));
        Render(window, "62-bursts-by-default");

        var keep = All<Button>(window).Single(b => Equals(b.Content, "Keep Fight"));
        Assert.Equal(Visibility.Visible, keep.Visibility);
        keep.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(store["a"]!.Temporary);
        Assert.Equal(Visibility.Collapsed, keep.Visibility);
        window.Close();
    });

    [Fact]
    public void What_counts_as_a_burst_is_chosen_for_the_character_and_saved() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var saved = "";
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, o => saved = System.Text.Json.JsonSerializer.Serialize(o));
        Arrange(window);
        window.Pane.PickBursts(null);
        Arrange(window);
        ComboBox Start(string kind) => All<ComboBox>(window).Single(b => Name(b) == $"{kind} Starts With");
        ComboBox End(string kind) => All<ComboBox>(window).Single(b => Name(b) == $"{kind} Ends");
        void Pick(ComboBox box, string name) => box.SelectedItem = box.Items.Cast<object>().Single(i => i.ToString() == name);
        var usual = All<Button>(window).Single(b => Equals(b.Content, "Back to the Usual"));
        Assert.Equal(("The burst button", "After a set time", false), (Start("Burst").SelectedItem.ToString(), End("Burst").SelectedItem.ToString(), usual.IsEnabled));

        Pick(Start("Burst"), "Fatal");
        Pick(End("Burst"), "Fatal disappears");
        Pick(Start("Mini Burst"), "Skill 33");

        Assert.Equal(new BurstRules { Burst = new() { Start = "buff:fatal", EndsWith = "buff:fatal" }, MiniBurst = new() { Start = "skill:skill-notifier-33" } }, options.Bursts[""]);
        Assert.Equal(options.Bursts[""], System.Text.Json.JsonSerializer.Deserialize<GraphOptions>(saved)!.Bursts[""]);
        window.Pane.View.PointAt(new FightGraph(InventedFights.ThreePhases(), options.Bursts[""]).Bursts[1].Time.From + 4);
        Render(window, "61-what-a-burst-is");

        usual.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Empty(options.Bursts);
        Assert.Equal("The burst button", Start("Burst").SelectedItem.ToString());
        window.Close();
    });

    internal static List<GraphRow> MovedRows() =>
    [
        new() { Items = ["skill:skill-notifier-1"], Place = RowPlace.Over, At = 0.86, Height = 26, Dots = true },
        new() { Items = ["skill:charge-3", "skill:skill-notifier-2"], Place = RowPlace.Above, Height = 22, Dots = true },
        new() { Items = ["skill:skill-notifier-4", "skill:skill-notifier-33"] },
        new() { Items = ["bind"], Height = 14 },
        new() { Items = ["buff:fatal", "buff:charge-1", "buff:summon-janus"], Height = 30 },
    ];

    [Theory]
    [MemberData(nameof(Pictures))]
    public void A_fight_is_drawn(string name) => StaThread.Run(() =>
    {
        var (fight, options, then) = Views[name];
        var window = Open(new Store { ["a"] = fight() }, options, _ => { });
        Arrange(window);
        then?.Invoke(window);

        var pixels = Render(window, name);

        Assert.True(pixels.Distinct().Count() > 50); // lines, text and pictures, not an empty box
        window.Close();
    });

    [Fact]
    public void Older_and_newer_step_over_files_that_cannot_be_read_and_stop_at_the_ends() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.OnePhase(), ["2"] = null, ["3"] = InventedFights.BusyBurst() }, new(), _ => { });
        var (older, newer) = (Button(window, "‹"), Button(window, "›"));
        Assert.Equal((true, false), (older.IsEnabled, newer.IsEnabled));
        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains("1:20 long"));

        older.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal((false, true), (older.IsEnabled, newer.IsEnabled));
        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains("1:52 long"));
        window.Close();
    });

    [Fact]
    public void Skills_have_the_colours_of_their_icons_but_not_those_of_the_active_character_in_a_fight_of_another() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var fight = InventedFights.ThreePhases();
        string? Icon() => options.SkillShades["me"]["skill-notifier-4"].Icon;
        Open(new Store { ["a"] = fight with { Character = "me" } }, options, _ => { }, character: "other").Close();
        Assert.Null(Icon());

        Open(new Store { ["a"] = fight with { Character = "me" } }, options, _ => { }, character: "me").Close();

        Assert.NotNull(Icon());
        Assert.Equal(options.SkillShades["me"].Count, options.SkillShades["me"].Values.Select(s => s.Color).Distinct().Count());
    });

    [Fact]
    public void What_is_shown_and_the_options_are_saved_at_each_change() => StaThread.Run(() =>
    {
        var saved = new List<string>();
        var options = new GraphOptions();
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options,
            o => saved.Add($"{o.SeparateBossHp} {o.JoinPhases} {string.Join(",", o.Shown.Select(s => $"{s.Key}={s.Value}"))}"));
        Arrange(window);
        Assert.Single(saved); // the colours the skills were given
        saved.Clear();
        window.Pane.ShowOptions(true);

        Click(Box(window, "Separate HP"));
        window.Pane.PickPhases(null);
        All<RadioButton>(window).Single(b => Equals(b.Content, "Start Over in Each Phase")).IsChecked = true;
        Click(All<CheckBox>(window).First(c => Name(c) == "Total Damage")); // the quick button
        Click(Box(window, "Skill 33"));

        Assert.Equal(["True True ", "True False ", "True False total=False", "True False total=False,skill:skill-notifier-33=False"], saved);
        Assert.All(All<CheckBox>(window).Where(c => Name(c) == "Total Damage"), c => Assert.False(c.IsChecked));
        window.Close();
    });

    [Fact]
    public void What_is_not_used_moves_to_its_own_list_and_out_of_the_graph_until_it_is_used_again() => StaThread.Run(() =>
    {
        var options = new GraphOptions { Shown = { [GraphKeys.Bind] = true } };
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, _ => { });
        Arrange(window);
        window.Pane.ShowOptions(true);
        IEnumerable<string> Drawn() => window.Pane.View.LaidRows.SelectMany(r => r.Items);
        string Lists() => string.Join(" ", All<Expander>(window).Where(e => Name(e) != "").Select(e => e.Header));
        void Press(string name) => All<Button>(window).Single(b => Name(b) == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.DoesNotContain("Unused", Lists());
        var before = Drawn().ToList();

        Press("Don't use Skill 33");
        Press("Don't use Bind");

        Assert.Equal(before.Except(["skill:skill-notifier-33", "bind"]), Drawn());
        Assert.False(options.IsShown(GraphKeys.Bind) || options.IsShown("bar:bind"));
        Assert.EndsWith("Unused (2)", Lists());
        Assert.DoesNotContain(window.Pane.MenuAt(new Point(window.Pane.View.Left + 20, window.Pane.View.ChartArea.Top + 10)), i => Text(i) == "Show Again");
        Press("Use Skill 33");
        Press("Use Bind");
        Assert.Equal(before, Drawn());
        Assert.True(options.IsShown(GraphKeys.Bind));
        Choose(window.Pane.MenuAt(Use(window.Pane.View, "skill:skill-notifier-33")), "Move \"Skill 33\" to Unused");
        Assert.Equal(["skill:skill-notifier-33"], options.Unused);
        window.Close();
    });

    [Fact]
    public void Use_shows_what_was_hidden_before_it_went_to_unused() => StaThread.Run(() =>
    {
        const string Skill = "skill:skill-notifier-33", Buff = "buff:fatal";
        var options = new GraphOptions { Unused = { Skill, Buff }, Shown = { [Skill] = false, [Buff] = false, [GraphKeys.Bar(Buff)] = false }, OpenLists = { "Unused" } };
        var fight = InventedFights.ThreePhases();
        fight = fight with { Marks = [.. fight.Marks, new(12, FightMarkTypes.BuffAppeared, "fatal"), new(14, FightMarkTypes.BuffDisappeared, "fatal")] };
        var window = Open(new Store { ["a"] = fight }, options, _ => { });
        Arrange(window);
        window.Pane.ShowOptions(true);
        Arrange(window);
        for (var i = 0; i < 2; i++)
        {
            Press(All<Button>(window).First(b => Name(b).StartsWith("Use ", StringComparison.Ordinal)));
            Arrange(window);
        }
        Assert.Empty(options.Unused);
        Assert.Superset(new HashSet<string> { Skill, Buff }, window.Pane.View.LaidRows.SelectMany(r => r.Items).ToHashSet());
        Assert.False(options.IsShown(Buff)); // its bar is enough
        window.Close();
    });

    [Fact]
    public void Origin_is_in_one_place_and_its_box_is_right_about_its_marks_also_for_settings_that_hid_them() => StaThread.Run(() =>
    {
        const string Skill = "skill:big-one";
        var fight = InventedFights.ThreePhases();
        fight = fight with { Marks = [.. fight.Marks, new(10, FightMarkTypes.SkillUsed, "big-one")] };
        // As saved by the version in which "Use" left the marks hidden.
        var options = new GraphOptions { Shown = { [Skill] = false }, Stats = { [""] = new StatChoices { Origin = "big-one" } }, OpenLists = { "Skills", "Unused" } };
        var window = Open(new Store { ["1"] = fight }, options, _ => { });
        Arrange(window);
        var pane = window.Pane;
        pane.ShowOptions(true);
        Arrange(window);
        bool Marks() => pane.View.LaidRows.Any(r => r.Items.Contains(Skill));
        bool Shaded() => Enumerable.Range(0, (int)pane.View.ActualWidth).Any(x => pane.View.FullLabelAt(new Point(x, pane.View.ChartArea.Top - 12))?.Contains("(O)", StringComparison.Ordinal) == true);
        List<string> Places() => [.. All<Button>(All<ShowPanel>(window).Single()).Select(Name).Where(n => n is "Colour of Origin" or "Use Big one" or "Don't use Big one")];
        void Is(bool shown, string place)
        {
            Arrange(window);
            Assert.Equal((shown, shown, place), (Marks(), Shaded(), string.Join(",", Places())));
            if (place == "Colour of Origin")
            {
                Assert.Equal(shown, Box(window, "Origin").IsChecked);
            }
        }
        Is(true, "Colour of Origin");

        Choose(pane.MenuAt(Use(pane.View, Skill)), "Hide \"Big one\"");
        Is(false, "Colour of Origin");
        Click(Box(window, "Origin"));
        Is(true, "Colour of Origin");

        Choose(pane.MenuAt(Use(pane.View, Skill)), "Move \"Big one\" to Unused");
        Is(false, "Use Big one");
        Press(All<Button>(window).Single(b => Name(b) == "Use Big one"));
        Is(true, "Colour of Origin");
        window.Close();
        pane.Leave();
    });

    [Fact]
    public void Origin_used_outside_a_burst_shows_its_use() => StaThread.Run(() =>
    {
        const string Skill = "skill:damage-graph-origin";
        var fight = InventedFights.ThreePhases();
        foreach (var bursts in new[] { true, false })
        {
            var marks = fight.Marks.Where(m => bursts || m.Id?.Contains("burst", StringComparison.Ordinal) != true).ToList();
            var graph = new FightGraph(fight with { Marks = marks });
            var at = Enumerable.Range(1, (int)fight.Seconds).First(s => graph.IsShown(s) && !graph.Bursts.Any(b => s > b.Time.From - 20 && s < b.Time.To + 1));
            // Hidden as a skill, as saved before.
            var options = new GraphOptions { Shown = { [Skill] = false } };
            var window = Open(new Store { ["1"] = fight with { Marks = [.. marks.Append(new(at, FightMarkTypes.SkillUsed, "damage-graph-origin")).OrderBy(m => m.Seconds)] } }, options, _ => { });
            Arrange(window);
            var view = window.Pane.View;
            Assert.Contains(view.LaidRows, r => r.Items.Contains(Skill));
            Assert.Equal(Skill, view.Find(Use(view, Skill)).Key); // it is drawn there
            window.Pane.ShowOptions(true);
            Arrange(window);
            Assert.True(Box(window, "Origin").IsChecked);
            window.Close();
        }
    });

    [Fact]
    public void The_drop_downs_stay_as_they_were_left() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, options, _ => { });
        window.Pane.ShowOptions(true);
        var skills = All<Expander>(window).Single(e => Name(e) == "Skills");
        Assert.False(skills.IsExpanded);

        skills.IsExpanded = true;

        window.Pane.ShowOptions(false);
        window.Pane.ShowOptions(true);
        Assert.True(All<Expander>(window).Single(e => Name(e) == "Skills").IsExpanded);
        Assert.Equal(["Skills"], options.OpenLists);
        window.Close();
    });

    [Fact]
    public void Show_and_colours_can_have_its_own_window_and_go_back() => StaThread.Run(() =>
    {
        var options = new GraphOptions { OpenLists = { "Skills" } };
        var window = Open(new Store { ["a"] = InventedFights.BusyBurst() }, options, _ => { });
        Arrange(window);
        window.Pane.ShowOptions(true);
        Assert.Null(window.Pane.PanelWindow);

        All<Button>(window).Single(b => Name(b) == "Close Show and Colours").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(Visibility.Collapsed, All<ShowPanel>(window).Single().Visibility);
        window.Pane.ShowOptions(true);
        Button Move(Window where, string name) => All<Button>(All<ShowPanel>(where).Single()).Single(b => Name(b) == name);
        Move(window, "Open in a window of its own").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.True(options.ShowInWindow);
        var own = window.Pane.PanelWindow!;
        own.Resources.MergedDictionaries.Add(window.Resources.MergedDictionaries[0]);
        own.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        Assert.Empty(All<ShowPanel>(window));
        ArrangeIn(own, new Size(344, 590));
        Assert.Equal(Visibility.Collapsed, All<Button>(own).Single(b => Name(b) == "Close Show and Colours").Visibility); // the window has its own
        Save((Visual)own.Content, new Size(344, 590), "22-panel-in-its-own-window-alone");
        All<Button>(own).Single(b => Name(b) == "Colour of Boss HP").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.NotNull(own.Card.About); // over the panel, not over the chart
        ArrangeIn(own, new Size(344, 590));
        Save((Visual)own.Content, new Size(344, 590), "22-panel-in-its-own-window");
        // The options of a part lie side by side once there is room, the parts stay under each other.
        Point At(string text) => All<TextBlock>(own).First(t => t.Text == text).TranslatePoint(default, All<ShowPanel>(own).Single());
        Assert.True(At("Skill 2").X == At("Skill 1").X && At("Skill 2").Y > At("Skill 1").Y);
        own.Card.Close();
        window.Pane.ShowOptions(true);
        All<Expander>(own).Single(e => Name(e) == "Buffs and Summons").IsExpanded = true;
        ArrangeIn(own, new Size(1000, 480));
        Assert.True(At("Skill 2").X > At("Skill 1").X && At("Skill 2").Y == At("Skill 1").Y);
        Assert.True(At("Shaded Times").X == At("Lines").X && At("Shaded Times").Y > At("Lines").Y);
        // All parts have the same columns, as wide as the buffs with their buttons need.
        double[] second = [At("Total Damage").X, At("No Damage").X, At("Skill 1").X];
        Assert.Single(second.Distinct());
        var both = second[0];
        double Swatch(string name) => All<Button>(own).Single(b => Name(b) == "Colour of " + name).TranslatePoint(default, All<ShowPanel>(own).Single()).X;
        Assert.Equal(Swatch("Skill 1"), Swatch("Fatal"));
        Save((Visual)own.Content, new Size(1000, 480), "29-panel-in-a-wide-window");
        // Too narrow for a second column of buffs: none for the skills either.
        ArrangeIn(own, new Size(400, 590));
        Assert.Equal(At("Skill 1").X, At("Skill 2").X);
        All<Expander>(own).Single(e => Name(e) == "Buffs and Summons").IsExpanded = false;
        ArrangeIn(own, new Size(1000, 480));
        Assert.True(At("Skill 1").X < both);
        Save((Visual)own.Content, new Size(1000, 480), "30-only-skills-open");
        ArrangeIn(own, new Size(344, 590));
        Assert.Equal(At("Skill 1").X, At("Skill 2").X);
        Click(Box(own, "Skill 1"));
        Assert.DoesNotContain(window.Pane.View.LaidRows, r => r.Items.Contains("skill:skill-notifier-1"));

        own.Close();
        Assert.Null(window.Pane.PanelWindow);
        window.Pane.ShowOptions(true);
        Assert.NotNull(window.Pane.PanelWindow);
        Move(window.Pane.PanelWindow!, "Put back over the graph").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Null(window.Pane.PanelWindow);
        Assert.Equal(Visibility.Visible, All<ShowPanel>(window).Single().Visibility);
        Assert.False(options.ShowInWindow);
        window.Close();
    });

    [Fact]
    public void The_window_of_show_and_colours_lies_beside_the_graph_keeps_its_place_and_closes_with_it() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, new() { ShowInWindow = true }, _ => { });
        // Off the screens and without taking the focus.
        (window.WindowStartupLocation, window.Left, window.Top, window.ShowActivated, window.ShowInTaskbar) = (WindowStartupLocation.Manual, -9000, -9000, false, false);
        window.Show();
        window.Pane.ShowOptions(true);
        var own = window.Pane.PanelWindow!;
        Assert.True(own.IsVisible);
        Assert.Same(window, own.Owner);
        Assert.True(own.Left >= window.Left + window.ActualWidth);
        own.Top = -8800;
        own.Close();
        window.Pane.ShowOptions(true);
        Assert.Equal(-8800, window.Pane.PanelWindow!.Top, 0);
        own = window.Pane.PanelWindow;

        window.Close();

        Assert.False(own.IsVisible);
        Assert.Null(window.Pane.PanelWindow);
    });

    private static void ArrangeIn(Window window, Size size)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
    }

    [Fact]
    public void The_lines_of_the_rows_the_grid_and_the_fill_can_be_left_out() => StaThread.Run(() =>
    {
        var options = new GraphOptions { RowLines = true };
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, options, _ => { });
        var all = Render(window, null);
        Click(Box(window, "Row Lines"));
        var noRowLines = Render(window, null);
        Click(Box(window, "Fill DPS"));
        var noFill = Render(window, null);
        window.Pane.PickGrid(null);
        All<RadioButton>(window).Single(b => Equals(b.Content, "None")).IsChecked = true;

        Assert.Equal((false, false, GridLines.None), (options.RowLines, options.FillDamage, options.Grid));
        Assert.False(all.SequenceEqual(noRowLines) || noRowLines.SequenceEqual(noFill));
        window.Close();
    });

    [Fact]
    public void A_picked_colour_is_kept_and_default_takes_it_back() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        MapleOverlay.Core.Alerts.IGlowColorChoice? choice = null;
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, options, _ => { }, colorChoice: c => choice = c);
        window.Pane.ShowOptions(true);
        var swatch = All<Button>(window).Single(b => Name(b) == "Colour of Boss HP");
        swatch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        choice!.GlowColor = "#112233";

        Assert.Equal("#112233", options.Colors[GraphKeys.BossHp]);
        Assert.Equal(Color.FromRgb(0x11, 0x22, 0x33), ((SolidColorBrush)All<Button>(window).Single(b => Name(b) == "Colour of Boss HP").Background).Color);
        Button(window, "Default").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Empty(options.Colors);
        window.Close();
    });

    [Fact]
    public void Zooming_keeps_the_moment_pointed_at_and_stays_in_the_fight() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        var view = window.Pane.View;
        Assert.Equal((0, 286), (view.From, view.Shown));
        var width = view.ActualWidth - view.Left - view.Right;

        view.Zoom(3, view.Left + (width / 2));
        Assert.Equal(143, view.From + (view.Shown / 2), 6);
        view.Zoom(50, view.Left);
        Assert.Equal(FightGraphView.MinShown, view.Shown);
        view.From = 1000;
        Assert.Equal(276, view.From, 6);
        All<Button>(window).Single(b => b.ToolTip is "Show the whole fight").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((0, 286), (view.From, view.Shown));
        window.Close();
    });

    [Fact]
    public void Dragging_moves_combines_and_resizes_rows_and_keeps_them_for_the_character() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var saves = 0;
        var fight = InventedFights.ThreePhases() with { Character = "character-2" };
        var window = Open(new Store { ["a"] = fight }, options, _ => saves++);
        Arrange(window);
        (var view, saves) = (window.Pane.View, 0);
        var (skills, bind) = (view.LaidRows[0], view.LaidRows[1]);
        Assert.True(skills.Row.IsSkills);

        // One skill, pulled out of its row by one of its uses, onto the chart.
        var use = Use(view, skills.Items[0]);
        view.Press(use);
        view.PointerMoved(new Point(use.X, view.ChartArea.Top + (view.ChartArea.Height / 2)), pressed: true);
        view.Release();
        var over = Assert.Single(view.LaidRows, r => r.Row.Place == RowPlace.Over);
        Assert.Equal([skills.Items[0]], over.Items);
        Assert.Equal(view.ChartArea.Top + (view.ChartArea.Height / 2), over.Area.Top + (over.Area.Height / 2), 3);

        // The bind by its grip above the chart, then onto a buff.
        Drag(view, Grip(view, bind.Row), new Point(8, 5));
        Assert.Equal(RowPlace.Above, bind.Row.Place);
        var buff = view.LaidRows.First(r => !r.Row.IsSkills && r.Row != bind.Row);
        Drag(view, Grip(view, bind.Row), new Point(8, buff.Area.Top + (buff.Area.Height / 2)));
        Assert.Equal([buff.Items[0], "bind"], buff.Row.Items);

        // Its lower edge.
        var laid = view.LaidRows.Single(r => r.Row == buff.Row);
        var height = buff.Row.Height;
        Drag(view, new Point(300, laid.Area.Bottom - 1), new Point(300, laid.Area.Bottom + 14));
        Assert.Equal(height + 15, buff.Row.Height, 6);

        // The button beside a row of skills.
        var row = view.LaidRows.Single(r => r.Row == skills.Row);
        Assert.False(view.Press(new Point(50, row.Area.Top + (row.Area.Height / 2))));
        Assert.True(skills.Row.Dots);

        Assert.Equal(5, saves);
        Assert.Equal(view.LaidRows.Select(r => r.Row).ToHashSet(), options.Rows["character-2"].ToHashSet());

        window.Pane.ShowOptions(true);
        Button(window, "Reset Rows").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Empty(options.Rows);
        Assert.All(view.LaidRows, r => Assert.Equal(RowPlace.Below, r.Row.Place));
        window.Close();
    });

    [Fact]
    public void The_chart_is_made_wider_and_lower_by_its_edges_and_kept_so() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var saves = 0;
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, _ => saves++);
        Arrange(window);
        var view = window.Pane.View;
        saves = 0;
        var (chart, left) = (view.ChartArea, view.Left);

        Drag(view, new Point(chart.Right + 2, chart.Top + 50), new Point(chart.Right + 72, chart.Top + 90));
        Drag(view, new Point(400, chart.Bottom + 2), new Point(440, chart.Bottom - 98));
        Arrange(window);

        Assert.Equal((chart.Width + 70, chart.Height - 100), (view.ChartArea.Width, view.ChartArea.Height));
        Assert.Equal((2, 80, 0d), (saves, options.NamesWidth, view.From));
        Drag(view, new Point(chart.Right + 72, chart.Top + 50), new Point(5000, chart.Top + 50));
        Assert.Equal(FightGraphView.MinRight, view.Right);
        Drag(view, new Point(400, view.ChartArea.Bottom + 2), new Point(400, 5000));
        Assert.Equal(0, options.ChartHeight); // all the room there is, also in a larger window

        // Cancelled, locked and reset.
        view.Press(new Point(400, view.ChartArea.Bottom + 2));
        view.PointerMoved(new Point(400, view.ChartArea.Bottom - 60), pressed: true);
        Assert.True(options.ChartHeight > 0);
        Assert.True(view.CancelDrag());
        Assert.Equal(0, options.ChartHeight);
        options.Locked = true;
        Drag(view, new Point(view.ChartArea.Right + 2, 100), new Point(view.ChartArea.Right - 200, 100));
        Assert.Equal(FightGraphView.MinRight, view.Right);
        options.Locked = false;
        Choose(window.Pane.MenuAt(new Point(left + 30, 60)), "Reset the Chart's Size");
        Assert.Equal(chart, view.ChartArea);
        window.Close();
    });

    [Fact]
    public void Buffs_that_share_a_row_are_on_one_line_until_they_are_stacked() => StaThread.Run(() =>
    {
        var rows = new List<GraphRow> { new() { Items = ["buff:fatal", "buff:summon-janus"] } };
        var options = new GraphOptions { Rows = { [""] = rows } };
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, _ => { });
        var oneLine = Render(window, null);
        var view = window.Pane.View;
        FightGraphView.LaidRow Shared() => view.LaidRows.Single(r => r.Items.Contains("buff:fatal"));
        var area = Shared().Area;
        Point At(double seconds, double part) => new(view.Left + (seconds / 286 * view.ChartArea.Width), area.Top + (area.Height * part));
        // Fatal is up from the start; Janus joins it at 0:12: each has half of the line then.
        Assert.Equal(("buff:fatal", "buff:fatal"), (view.Find(At(5, 0.3)).Key, view.Find(At(5, 0.7)).Key));
        Assert.Equal(("buff:fatal", "buff:summon-janus"), (view.Find(At(17, 0.3)).Key, view.Find(At(17, 0.7)).Key));

        Assert.False(view.Press(new Point(50, area.Top + (area.Height / 2))));

        Assert.True(Shared().Row.Stacked);
        Assert.False(oneLine.SequenceEqual(Render(window, null)));
        Choose(window.Pane.MenuAt(Grip(view, Shared().Row)), "Show on One Line");
        Assert.False(Shared().Row.Stacked);
        window.Close();
    });

    [Fact]
    public void The_eye_beside_the_grip_hides_a_row_and_shows_it_again() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new(), _ => { });
        Render(window, null);
        var view = window.Pane.View;
        var row = view.LaidRows.Single(r => r.Items.Contains("buff:fatal"));
        var height = row.Area.Height;
        FightGraphView.LaidRow Now() => view.LaidRows.Single(r => r.Items.Contains("buff:fatal"));
        void PressEye() => Assert.False(view.Press(new Point(25, Now().Area.Top + (Now().Area.Height / 2))));

        PressEye();
        Assert.True(Now().Row.Hidden);
        Assert.True(Now().Area.Height < height);
        Render(window, "40-hidden-row");
        PressEye();
        Assert.Equal((false, height), (Now().Row.Hidden, Now().Area.Height));
        window.Close();
    });

    [Fact]
    public void A_phase_that_is_left_out_takes_no_room_and_the_last_one_stays() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        var view = window.Pane.View;
        var phases = new FightGraph(InventedFights.ThreePhases()).Phases;
        window.Pane.PickPhases(null);
        CheckBox Phase(int n) => All<CheckBox>(window).Single(b => Name(b).StartsWith($"Phase {n},", StringComparison.Ordinal));
        double? At(double part) => view.Find(new Point(view.Left + (part * view.ChartArea.Width), view.ChartArea.Top + 5)).Seconds;

        Click(Phase(2));

        Assert.Equal(phases[0].Seconds + phases[2].Seconds, view.Shown, 6);
        Assert.Equal((0, phases[2].To), (At(0)!.Value, Math.Round(At(1)!.Value, 6)));
        Assert.Equal(phases[2].From + 1, At((phases[0].Seconds + 1) / view.Shown)!.Value, 6);
        Assert.Contains(All<Button>(window), b => Name(b) == "Phases (2 of 3)");
        Click(Phase(1));
        Assert.False(Phase(3).IsEnabled);
        Assert.Equal(phases[2].Seconds, view.Shown, 6);
        Click(Phase(1));
        Click(Phase(2));
        Assert.Equal((InventedFights.ThreePhases().Seconds, true), (view.Shown, Phase(3).IsEnabled));
        window.Close();
    });

    [Theory]
    [InlineData(-3)]
    [InlineData(3)]
    [InlineData(12)]
    [InlineData(28)]
    public void A_row_of_skills_can_be_put_right_under_the_chart(double y) => StaThread.Run(() =>
    {
        const string One = "skill:skill-notifier-1", Two = "skill:skill-notifier-2";
        var options = new GraphOptions { Rows = { [""] = [new() { Items = [One] }, new() { Items = [Two] }, new() { Items = ["bind"] }] } };
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, _ => { });
        Arrange(window);
        var view = window.Pane.View;
        List<GraphRow> Below() => [.. view.LaidRows.Where(r => r.Row.Place == RowPlace.Below).Select(r => r.Row)];
        GraphRow Of(string key) => view.LaidRows.Single(r => r.Items.Contains(key)).Row;

        Drag(view, Grip(view, Of(Two)), new Point(300, view.ChartArea.Bottom + y));
        Assert.Equal(Two, Below()[0].Items[0]);
        Assert.True(view.LaidRows.Single(r => r.Row == Below()[0]).Area.Top > view.ChartArea.Bottom + 20); // under the times, like every row

        // Also where another row lies at the chart's lower edge.
        view.Change(rows => rows.Move(Of(One), null, new RowDrop(RowPlace.Over, At: 1)));
        view.Change(rows => rows.Move(Of("bind"), null, new RowDrop(RowPlace.Below, Below()[0])));
        Drag(view, Grip(view, Of(Two)), new Point(300, view.ChartArea.Bottom + Math.Max(y, -3)));
        Assert.Equal((Two, RowPlace.Over), (Below()[0].Items[0], Of(One).Place));

        Choose(window.Pane.MenuAt(Grip(view, Of("bind"))), "Move Right Under the Chart");
        Assert.Equal("bind", Below()[0].Items[0]);
        Assert.DoesNotContain("Move Right Under the Chart", window.Pane.MenuAt(Grip(view, Of("bind"))).Select(Text));
        window.Close();
    });

    [Fact]
    public void The_phases_button_is_always_there_and_says_why_it_is_off() => StaThread.Run(() =>
    {
        foreach (var (fight, on, tip) in new[] { (InventedFights.ThreePhases(), true, "Which"), (InventedFights.OnePhase(), false, "only one phase"), (InventedFights.OnePhase() with { BossHp = [] }, false, "wasn't read") })
        {
            var window = Open(new Store { ["a"] = fight }, new(), _ => { });
            Arrange(window);
            var button = All<Button>(window).Single(b => Name(b) == "Phases");
            Assert.Equal(on, button.IsEnabled);
            Assert.Contains(tip, (string)button.ToolTip);
            window.Close();
        }
    });

    [Fact]
    public void A_locked_chart_keeps_its_rows_but_still_zooms_and_moves_along() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, _ => { });
        Arrange(window);
        var view = window.Pane.View;
        Click(All<ToggleButton>(window).Single(b => Name(b) == "Lock the chart"));
        Assert.True(options.Locked);
        var before = view.LaidRows.Select(r => (r.Row, r.Area, r.Row.Dots)).ToList();

        Drag(view, Grip(view, before[1].Row), new Point(8, view.ChartArea.Top + 80));
        Drag(view, new Point(300, before[0].Area.Bottom - 1), new Point(300, before[0].Area.Bottom + 20));
        Drag(view, new Point(30, before[0].Area.Top + 8), new Point(30, before[0].Area.Top + 8));

        Assert.Equal(before, view.LaidRows.Select(r => (r.Row, r.Area, r.Row.Dots)));
        Assert.DoesNotContain("Move Onto the Chart", window.Pane.MenuAt(Grip(view, before[1].Row)).Select(Text));
        view.ZoomMiddle(5);
        var from = view.From;
        Drag(view, new Point(400, view.ChartArea.Top + 50), new Point(300, view.ChartArea.Top + 50));
        Assert.True(view.From > from);
        window.Close();
    });

    [Fact]
    public void The_buttons_beside_the_bar_zoom_and_move_along() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        ButtonBase Named(string name) => All<ButtonBase>(window).Single(b => Name(b) == name);
        void Press(string name) => Named(name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(Named("Zoom out").IsEnabled || Named("Later").IsEnabled || Named("Earlier").IsEnabled);

        Press("Zoom in");
        var (from, shown) = (window.Pane.View.From, window.Pane.View.Shown);
        Assert.Equal(143, from + (shown / 2), 6);
        Press("Later");
        Assert.Equal(from + (shown / 10), window.Pane.View.From, 6);
        Press("Earlier");
        Assert.Equal(from, window.Pane.View.From, 6);
        Press("Zoom out");
        Assert.Equal((0, 286), (window.Pane.View.From, window.Pane.View.Shown));
        window.Close();
    });

    [Fact]
    public void A_fight_is_picked_from_the_list_of_all_that_can_be_read() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.OnePhase(), ["2"] = null, ["3"] = InventedFights.BusyBurst() }, new(), _ => { });
        Arrange(window);
        window.Pane.PickFight();
        Arrange(window);

        var list = All<FightList>(window).Single();
        var fights = All<Button>(list).ToList();
        Assert.Equal(2, fights.Count);
        Assert.Contains("1:20", Name(fights[0]));
        fights[1].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains("1:52 long"));
        Assert.Empty(All<FightList>(window));

        // The window with all of them is a click away.
        var asked = 0;
        window.SavedFightsAsked += () => asked++;
        window.Pane.PickFight();
        Arrange(window);
        Render(window, "84-list-of-fights");
        double Top(Visual part) => part.TransformToAncestor(window.Pane).Transform(default).Y;
        Assert.True(Top(Button(window, "Open Saved Fights")) < Top(All<FightList>(window).Single())); // on the title's line: a long list doesn't push it down
        Button(window, "Open Saved Fights").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(1, asked);
        Assert.Empty(All<FightList>(window));
        window.Close();
    });

    [Fact]
    public void How_dps_is_counted_is_kept_and_drawn() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, options, _ => { });
        Arrange(window);
        window.Pane.PickDps(null);

        All<MapleOverlay.Features.Common.NumberBox>(window).Single(b => b.Label == "Seconds").Value = 12;
        Assert.Equal(new DpsWay(12), options.Dps);
        Assert.Contains(All<Button>(window), b => Equals(b.Content, "Last 12 s  ▾"));
        All<RadioButton>(window.Pane).Single(b => (b.Content as string)?.StartsWith("Average of the Whole", StringComparison.Ordinal) == true).IsChecked = true;
        Assert.Equal(DpsWay.WholeFight, options.Dps);
        Assert.Contains(All<Button>(window), b => Equals(b.Content, "Whole Fight  ▾"));
        window.Close();
    });

    [Theory]
    [InlineData(RowPlace.Below)]
    [InlineData(RowPlace.Above)]
    [InlineData(RowPlace.Over)]
    public void A_row_keeps_its_picture_wherever_it_lies_also_when_shared(RowPlace place) => StaThread.Run(() =>
    {
        foreach (var items in new List<string>[] { ["bind"], ["bind", "buff:fatal"] })
        {
            var rows = new List<GraphRow> { new() { Items = items, Place = place, At = 0.5 } };
            var looks = new SamePictureLooks();
            var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new() { Rows = { [""] = rows } }, _ => { }, looks);
            var pixels = Render(window, null);
            var area = window.Pane.View.LaidRows.Single(r => r.Items.Contains("bind")).Area;
            var page = (UIElement)window.Content;
            var at = window.Pane.View.TranslatePoint(new Point(area.Right + 14, area.Top + (area.Height / 2)), page);

            Assert.Equal(SamePictureLooks.Pixel, pixels[((int)(at.Y * 2) * Width * 2) + (int)(at.X * 2)]);
            window.Close();
        }
    });

    /// <summary>Gives everything the same picture, in one colour nothing else has.</summary>
    private sealed class SamePictureLooks : ISkillLooks
    {
        public const int Pixel = unchecked((int)0xFF01FE02);

        private readonly ImageSource _same = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new[] { Pixel }, 4);

        public string Name(string? id, SavedFight fight) => id ?? "Bind";

        public ImageSource? Picture(string? id, SavedFight fight) => _same;
    }

    [Fact]
    public void Right_clicking_offers_what_fits_the_thing_and_does_it() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, _ => { });
        Arrange(window);
        var view = window.Pane.View;
        var skills = view.LaidRows[0].Row;
        var count = skills.Items.Count;

        // A shared row: split, then combined again.
        var menu = window.Pane.MenuAt(Grip(view, skills));
        Assert.DoesNotContain("Show as Lines", menu.Select(Text));
        Choose(menu, "Split Into Separate Rows");
        Assert.Equal(count, view.LaidRows.Count(r => r.Row.IsSkills));
        var first = view.LaidRows[0].Row;
        var combine = window.Pane.MenuAt(Grip(view, first)).OfType<MenuItem>().Single(i => Text(i) == "Combine With");
        Assert.Equal(count - 1, combine.Items.Count); // skills only
        Choose(combine.Items.OfType<Control>().ToList(), Text((Control)combine.Items[0]!));
        Assert.Equal(count - 1, view.LaidRows.Count(r => r.Row.IsSkills));

        // The bind's row, which has one thing in it.
        var bind = view.LaidRows.First(r => !r.Row.IsSkills).Row;
        Choose(window.Pane.MenuAt(Grip(view, bind)), "Move Onto the Chart");
        Assert.Equal(RowPlace.Over, bind.Place);
        Click(Toggle(window.Pane.MenuAt(Grip(view, bind)), "Shade Bind"));
        Assert.True(options.IsShown(GraphKeys.Bind));

        // The chart, in the first burst (0:05 to 0:35), and one use of a skill.
        var x = view.Left + (20d / 286 * view.ChartArea.Width);
        Choose(window.Pane.MenuAt(new Point(x, view.ChartArea.Top + 10)), "Zoom to This Burst");
        Assert.Equal((3, 34), (Math.Round(view.From), Math.Round(view.Shown)));
        Choose(window.Pane.MenuAt(new Point(x, view.ChartArea.Top + 10)), "Show the Whole Fight");
        Assert.Equal(286, view.Shown);
        Choose(window.Pane.MenuAt(Use(view, "skill:skill-notifier-33")), "Hide \"Skill 33\"");
        Assert.False(options.IsShown("skill:skill-notifier-33"));

        // A buff can be hidden from its row, and comes back from the chart's menu.
        var row = view.LaidRows.First(r => r.Items.Contains("buff:charge-1")).Row;
        var split = window.Pane.MenuAt(Grip(view, row));
        if (row.Items.Count > 1)
        {
            Choose(split, "Split Into Separate Rows");
        }
        Click(Toggle(window.Pane.MenuAt(Grip(view, view.LaidRows.First(r => r.Items.Contains("buff:charge-1")).Row)), "Row Charge 1"));
        Assert.DoesNotContain(view.LaidRows, r => r.Items.Contains("buff:charge-1"));
        var again = window.Pane.MenuAt(new Point(x, view.ChartArea.Top + 10)).OfType<MenuItem>().Single(i => Text(i) == "Show Again");
        Choose([.. again.Items.OfType<Control>()], "Charge 1");
        Assert.Contains(view.LaidRows, r => r.Items.Contains("buff:charge-1"));

        Choose(window.Pane.MenuAt(new Point(x, view.ChartArea.Top + 10)), "Reset All Rows");
        Assert.Empty(options.Rows);
        window.Close();
    });

    [Fact]
    public void Opacity_is_kept_for_each_thing_and_reset_with_the_colours() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, options, _ => { });
        window.Pane.ShowOptions(true);
        All<Button>(window).Single(b => Name(b) == "Colour of Bind").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        MapleOverlay.Features.Common.NumberBox Slider(string label) => All<MapleOverlay.Features.Common.NumberBox>(window).Single(b => b.Label == label);
        Assert.Equal((100, 16), (Slider("Opacity of Bind").Value, Slider("Opacity of the shading of Bind").Value));
        Slider("Opacity of Bind").Value = 40;
        Slider("Background of Rows on the Chart").Value = 25;

        Assert.Equal((0.4, 0.16, 0.25), (options.Opacity("bar:bind"), options.Opacity(GraphKeys.Bind), options.Opacity(GraphKeys.RowVeil)));
        Button(window, "Reset Colours").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Empty(options.Opacities);
        window.Close();
    });

    [Fact]
    public void The_menu_has_the_apps_look() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        var menu = new ContextMenu { Style = (Style)window.FindResource("ThemedMenu") };
        menu.Resources.MergedDictionaries.Add(window.Resources.MergedDictionaries[0]);
        foreach (var item in window.Pane.MenuAt(Grip(window.Pane.View, window.Pane.View.LaidRows.First(r => !r.Row.IsSkills).Row)).SkipWhile(i => i is Separator))
        {
            menu.Items.Add(item);
        }
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();

        Assert.True(menu.DesiredSize.Width > 100);
        Save(menu, menu.DesiredSize, "15-menu");
        window.Close();
    });

    private static void Save(Visual visual, Size size, string name)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            var picture = new RenderTargetBitmap((int)Math.Ceiling(size.Width * 2), (int)Math.Ceiling(size.Height * 2), 192, 192, PixelFormats.Pbgra32);
            picture.Render(visual);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            using var file = File.Create(Path.Combine(folder, $"{name}.png"));
            png.Save(file);
        }
    }

    private static string Text(Control item) => item is MenuItem { Header: TextBlock text } ? text.Text : (item as MenuItem)?.Header as string ?? "";

    private static ToggleButton Toggle(IReadOnlyList<Control> menu, string name) =>
        menu.OfType<MenuItem>().Select(i => i.Header).OfType<DockPanel>().SelectMany(p => p.Children.OfType<ToggleButton>()).Single(t => Name(t) == name);

    private static void Choose(IReadOnlyList<Control> menu, string text) =>
        menu.Single(i => Text(i) == text).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    [Fact]
    public void A_drag_that_is_cancelled_or_goes_nowhere_changes_nothing() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options, _ => { });
        Arrange(window);
        var view = window.Pane.View;
        var skills = view.LaidRows[0];

        view.Press(Grip(view, skills.Row));
        view.PointerMoved(new Point(8, view.ChartArea.Top + 100), pressed: true);
        Assert.True(view.CancelDrag());
        view.Release();
        Drag(view, Grip(view, skills.Row), new Point(8, -20)); // outside
        Drag(view, Grip(view, skills.Row), Grip(view, view.LaidRows[1].Row)); // skills and bars don't mix: it goes beside

        Assert.True(options.Rows[""].Count == view.LaidRows.Count);
        Assert.Equal(RowPlace.Below, skills.Row.Place);
        window.Close();
    });

    [Fact]
    public void The_chart_keeps_a_height_of_its_own_however_high_the_rows() => StaThread.Run(() =>
    {
        var rows = MovedRows();
        rows.ForEach(r => (r.Height, r.Place) = (GraphRows.MaxHeight, r.Place == RowPlace.Over ? RowPlace.Below : r.Place));
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new() { TableOpen = true, Rows = { [""] = rows } }, _ => { });
        Arrange(window);

        Assert.True(window.Pane.View.ChartArea.Height >= 160);
        Assert.All(window.Pane.View.LaidRows, r => Assert.True(r.Area.Bottom <= window.Pane.View.ActualHeight + 0.01));
        window.Close();
    });

    private static void Drag(FightGraphView view, Point from, Point to)
    {
        view.PointerMoved(from, pressed: false);
        view.Press(from);
        view.PointerMoved(to, pressed: true);
        view.Release();
    }

    /// <summary>A place where one use of a skill is pointed at.</summary>
    private static Point Use(FightGraphView view, string key)
    {
        var area = view.LaidRows.Single(r => r.Items.Contains(key)).Area;
        return Enumerable.Range((int)area.Left, (int)area.Width).Select(x => new Point(x, area.Top + (area.Height / 2))).First(p => view.Find(p).Key == key);
    }

    private static Point Grip(FightGraphView view, GraphRow row)
    {
        var area = view.LaidRows.Single(r => r.Row == row).Area;
        return new Point(8, area.Top + (area.Height / 2));
    }

    private static Point Middle(FightGraphWindow window, int row, double x)
    {
        var area = window.Pane.View.LaidRows[row].Area;
        return new Point(x, area.Top + (area.Height / 2));
    }

    [Fact]
    public void A_run_without_a_boss_offers_nothing_about_hp() => StaThread.Run(() =>
    {
        var run = InventedFights.OnePhase() with { Kind = FightKind.Run, BossHp = [] };
        var window = Open(new Store { ["a"] = run }, new() { SeparateBossHp = true }, _ => { });
        window.Pane.ShowOptions(true);
        Render(window, null);

        Assert.DoesNotContain(All<CheckBox>(window), c => Name(c).Contains("HP"));
        window.Close();
    });

    /// <summary>Saves a picture of the window with a fight.</summary>
    [Fact]
    public void A_window_shows_two_fights_that_share_the_options() => StaThread.Run(() =>
    {
        var store = new Store { ["a"] = InventedFights.OnePhase(), ["b"] = InventedFights.ThreePhases(), ["c"] = InventedFights.BusyBurst(), ["d"] = InventedFights.BusyBurst(), ["e"] = InventedFights.OnePhase(), ["bad"] = null };
        var options = new GraphOptions();
        var saves = 0;
        var window = Open(store, options, _ => saves++);
        var told = 0;
        window.OptionsChanged += _ => told++;
        Assert.False(window.Add("bad"));
        Assert.True(window.Add("b"));
        Assert.Equal(["e", "b"], window.Panes.Select(p => p.FightName));
        Render(window, "50-two-graphs");
        Assert.True(window.Panes[1].TranslatePoint(default, window.Panes[0]).Y > 100);

        // A change in one shows in the other.
        (saves, told) = (0, 0);
        Click(Box(window.Panes[0], "Row Lines"));
        Assert.True(options.RowLines);
        Assert.Equal(true, Box(window.Panes[1], "Row Lines").IsChecked);
        Assert.Equal((1, 1), (saves, told));

        Click(All<RadioButton>(window).Single(b => Equals(b.Content, "Side by Side")));
        Assert.True(options.SideBySide);
        Render(window, "51-side-by-side");
        Assert.True(window.Panes[1].TranslatePoint(default, window.Panes[0]).X > 100);

        Assert.False(window.Add("c")); // no room

        string? apart = null;
        window.OpenApart += name => apart = name;
        Button(window.Panes[1], "Own Window").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal("b", apart);
        Assert.True(window.Add("c"));
        All<Button>(window.Panes[0]).Single(b => Name(b) == "Close this graph").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(["c"], window.Panes.Select(p => p.FightName));
        Assert.Equal(80, window.Pane.View.Shown); // alone again, no longer as long as the other
        window.Close();
    });

    [Fact]
    public void Two_graphs_are_pointed_at_together_and_moved_by_one_bar_the_same_time_only_when_in_sync() => StaThread.Run(() =>
    {
        // 1:52 above 4:46.
        var options = new GraphOptions();
        var saves = 0;
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases(), ["b"] = InventedFights.OnePhase() }, options, _ => saves++);
        window.Add("a");
        Render(window, "50-two-graphs");
        var (one, two) = (window.Panes[0].View, window.Panes[1].View);
        ButtonBase Named(string name) => All<ButtonBase>(window).Single(b => Name(b) == name);
        void Press(string name) => Named(name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var bar = All<ScrollBar>(window).Single(b => Name(b) == "Move both graphs");
        (double, double) At(FightGraphView view) => (Math.Round(view.From, 6), Math.Round(view.Shown, 6));

        // The shorter fight has empty time after it, so both have the same scale.
        Assert.Equal((0, 286), At(one));
        Assert.Equal((0, 286), At(two));
        Assert.Equal(one.Left, two.Left);

        one.Zoom(6, 300);
        Assert.Equal(At(one), At(two));
        Assert.True(one.Shown < 100);
        bar.Value = 60;
        Assert.Equal(60, one.From, 6);
        Assert.Equal(At(one), At(two));

        // Pointing at one reads both at the same time.
        double? told = null;
        one.Pointed += part => told = part;
        one.PointerMoved(new Point(one.Left + 200, 150), pressed: false);
        Assert.InRange(told!.Value, 0.01, 0.99);
        Assert.False(VisualTreeHelper.GetDrawing((Visual)VisualTreeHelper.GetChild(two, 2)).Bounds.IsEmpty);
        Render(window, "52-pointing-at-both");
        one.PointerMoved(new Point(5, 150), pressed: false);
        Assert.True(VisualTreeHelper.GetDrawing((Visual)VisualTreeHelper.GetChild(two, 2)) is null or { Bounds.IsEmpty: true });

        // Out of sync each moves alone, and the bar moves both by as much.
        var before = saves;
        ((ToggleButton)Named("Sync")).IsChecked = false;
        Press("Sync");
        Assert.Equal((false, before + 1), (options.Sync, saves));
        var apart = two.From;
        window.Panes[0].Look(10, one.Shown);
        Assert.Equal((10, apart), (one.From, two.From));
        Assert.Equal(10, bar.Value, 6);
        bar.Value = 25;
        Assert.Equal((25, apart + 15), (Math.Round(one.From, 6), Math.Round(two.From, 6)));
        bar.Value = bar.Maximum; // until the first is at its end
        Assert.Equal(one.MaxFrom, one.From, 6);
        Assert.Equal(apart - 10, two.From - one.From, 6);
        Render(window, "53-out-of-sync");

        // Zooming with the bar for both gives them the same scale, also out of sync, until one is zoomed alone.
        one.Zoom(3, 300);
        Assert.NotEqual(one.Shown, two.Shown, 3);
        var further = Math.Max(one.Shown, two.Shown);
        Press("Zoom out in both, to the same scale");
        Assert.Equal(one.Shown, two.Shown, 6);
        Assert.True(one.Shown > further);
        one.Zoom(2, 300);
        Press("Zoom in in both, to the same scale");
        Assert.Equal(one.Shown, two.Shown, 6);
        for (var i = 0; i < 20; i++)
        {
            Press("Zoom out in both, to the same scale");
        }
        Assert.Equal((0, 286), At(one)); // the shorter one with empty time after it
        Assert.Equal((0, 286), At(two));
        Press("Zoom in in both, to the same scale");
        var together = one.Shown;
        two.Zoom(4, 300);
        Assert.True(two.Shown < together && one.Shown <= together);

        // In sync again: both where the one last clicked or opened is, here the second.
        var there = At(two);
        ((ToggleButton)Named("Sync")).IsChecked = true;
        Press("Sync");
        Assert.Equal(there, At(two));
        Assert.Equal(At(one), At(two));
        Press("Show all of both fights, at the same scale");
        Assert.Equal((0, 286), At(one));
        window.Close();
    });

    [Fact]
    public void Another_fight_is_picked_from_the_list_for_this_window_or_a_new_one() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.OnePhase(), ["b"] = InventedFights.ThreePhases() }, new(), _ => { });
        string? apart = null;
        window.OpenApart += name => apart = name;
        Arrange(window);
        window.Pane.PickAnother();
        Arrange(window);
        Render(window, "54-another-graph");
        List()[1].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(["b", "a"], window.Panes.Select(p => p.FightName));

        window.Panes[0].PickAnother();
        Arrange(window);
        Box(window.Panes[0], "In a New Window").IsChecked = true;
        List()[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal("b", apart);
        Assert.Equal(2, window.Panes.Count);
        window.Close();

        List<Button> List() => [.. All<Button>(window.Panes[0]).Where(b => b.Content is Grid)];
    });

    [Fact]
    public void A_look_can_be_saved_and_used_on_other_graphs() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var saved = 0;
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, options, _ => saved++);
        Arrange(window);
        var pane = window.Pane;
        Assert.Contains(pane.SetupMenu(), i => i is MenuItem { IsEnabled: false }); // none yet
        Click(Box(pane, "Row Lines"));
        options.Colors["damage"] = "#FF0000";
        var row = pane.View.Rows.All[0];
        pane.View.Change(_ => row.Dots = true);
        Choose(pane.SetupMenu(), "Save This Look as a Setup");
        Render(window, "60-save-a-setup");
        All<TextBox>(pane).Single(b => Name(b) == "Name of the Setup").Text = " Boss ";
        Button(pane, "Save").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal("Boss", Assert.Single(options.Setups).Name);

        Click(Box(pane, "Row Lines"));
        options.Colors.Clear();
        pane.View.Change(rows => rows.All[0].Dots = false);
        // As it comes back from the settings file.
        options.Setups = System.Text.Json.JsonSerializer.Deserialize<List<GraphSetup>>(System.Text.Json.JsonSerializer.Serialize(options.Setups))!;
        saved = 0;
        Choose(pane.SetupMenu(), "Boss");
        Arrange(window);
        Assert.True(saved > 0);
        Assert.Equal((true, "#FF0000", true), (options.RowLines, options.Colors["damage"], pane.View.Rows.All[0].Dots));
        Assert.Equal(true, Box(pane, "Row Lines").IsChecked);

        // What is changed afterwards leaves the setup as it was, and another character's rows stay.
        options.Colors["damage"] = "#00FF00";
        Assert.Equal("#FF0000", options.Setups[0].Look.Colors["damage"]);
        options.Rows["other"] = [new GraphRow { Items = ["skill:x"] }];
        options.Use(options.Setups[0], "other");
        Assert.Equal("skill:x", options.Rows["other"][0].Items[0]);

        options.SaveSetup("boss", "other");
        Assert.Equal("boss", Assert.Single(options.Setups).Name);
        options.DeleteSetup("BOSS");
        Assert.Empty(options.Setups);
        window.Close();
    });

    [Fact]
    public void Graphs_open_in_their_own_window_together_or_in_the_one_last_used() => StaThread.Run(() =>
    {
        var store = new Store();
        foreach (var name in new[] { "a", "b", "c", "d", "e", "f" })
        {
            store[name] = InventedFights.OnePhase();
        }
        var module = new DamageGraphModule(store, () => throw new InvalidOperationException()) { ShowWindow = _ => { } };
        module.OpenGraph();
        module.OpenGraph(); // is open already
        Assert.Equal("f", Assert.Single(module.GraphWindows).Pane.FightName);

        module.OpenGraphs(["a", "f"], GraphPlace.OwnWindows);
        Assert.Equal(2, module.GraphWindows.Count);
        module.OpenGraphs(["a", "b", "c", "d", "e"], GraphPlace.OneWindow); // two in each
        Assert.Equal([1, 1, 2, 2, 1], module.GraphWindows.Select(w => w.Panes.Count));
        module.OpenGraphs(["b"], GraphPlace.OpenWindow);
        Assert.Equal([1, 1, 2, 2, 2], module.GraphWindows.Select(w => w.Panes.Count));

        // All of them share the options.
        Click(Box(module.GraphWindows[0].Pane, "Row Lines"));
        Assert.All(module.GraphWindows.SelectMany(w => w.Panes), p => Assert.Equal(true, Box(p, "Row Lines").IsChecked));
        module.GraphWindows.ToList().ForEach(w => w.Close());
        Assert.Empty(module.GraphWindows);
    });

    /// <summary>What the stats of a fight show as its graph opens them.</summary>
    internal static StatsPage StatsOf(SavedFight fight, GraphOptions options, ISkillLooks looks)
    {
        var window = Open(new Store { ["a"] = fight }, options, _ => { }, looks);
        window.Pane.ShowStats(true);
        var page = window.Pane.StatsShown!.Page!;
        window.Close();
        return page;
    }

    /// <summary>"Show and Colours" over the graph, and in its own window.</summary>
    internal static void DrawPanel(SavedFight fight, GraphOptions options, ISkillLooks looks, string name)
    {
        var window = Open(new Store { ["a"] = fight }, options, _ => { }, looks, character: fight.Character);
        options.OpenLists.Add("Skills");
        window.Pane.ShowOptions(true);
        Render(window, name);
        All<Button>(All<ShowPanel>(window).Single()).Single(b => Name(b) == "Open in a window of its own").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var own = window.Pane.PanelWindow!;
        own.Resources.MergedDictionaries.Add(window.Resources.MergedDictionaries[0]);
        own.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        ArrangeIn(own, new Size(344, 590));
        Save((Visual)own.Content, new Size(344, 590), name + "-window");
        window.Close();
        options.ShowInWindow = false;
    }

    internal static void Draw(SavedFight fight, GraphOptions options, ISkillLooks looks, string name)
    {
        var window = Open(new Store { ["a"] = fight }, options, _ => { }, looks, character: fight.Character);
        Render(window, name);
        window.Close();
    }

    [Fact]
    public void Stats_stand_beside_the_graph_and_follow_the_fight() => StaThread.Run(() =>
    {
        var store = new Store { ["2"] = InventedFights.ThreePhases(), ["1"] = InventedFights.BusyBurst() };
        var window = Open(store, new(), _ => { });
        Arrange(window);
        var pane = window.Pane;
        var alone = pane.View.ActualWidth;
        var button = All<Button>(window).Single(b => b.Content as string == "Stats");
        Assert.Null(pane.StatsShown);

        Press(button);
        Arrange(window);
        var stats = pane.StatsShown!;
        Assert.Null(pane.StatsWindow);
        Assert.Equal(StatsPanel.Widest, stats.ActualWidth);
        Assert.Equal(alone - StatsPanel.Widest, pane.View.ActualWidth, 3);
        Assert.Contains(stats.Page!.SkillIds, id => id == "skill-notifier-1");
        Assert.NotNull(stats.Page!.Stats.Dps);

        // A burst picked in the list is highlighted on the graph.
        var burst = stats.Page!.Whole.Bursts[0].Time;
        void PressLine() => Press(All<Button>(stats).First(b => Name(b).StartsWith("Burst 1,", StringComparison.Ordinal))); // drawn anew each time
        PressLine();
        Assert.Equal([burst], pane.Sections);
        Assert.Equal([burst], pane.View.Sections);
        Assert.Null(pane.Recording.Shown); // it doesn't open a recording
        Render(window, "76-stats-beside-the-graph");
        PressLine();
        Assert.Empty(pane.View.Sections);

        PressLine();
        Press(All<Button>(window).Single(b => Name(b) == "Older fight"));
        Assert.Same(store["1"], stats.Page!.Fight);
        Assert.Empty(pane.Sections);
        Assert.Empty(pane.View.Sections);

        Press(button);
        Arrange(window);
        Assert.Null(pane.StatsShown);
        Assert.Equal(alone, pane.View.ActualWidth, 3);
        window.Close();
    });

    [Fact]
    public void A_burst_clicked_on_the_graph_is_picked_in_the_open_stats() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        var (pane, view) = (window.Pane, window.Pane.View);
        void ClickAt(double seconds)
        {
            var x = Enumerable.Range((int)view.ChartArea.Left, (int)view.ChartArea.Width).First(x => view.Find(new Point(x, view.ChartArea.Top + 40)).Seconds >= seconds);
            view.Press(new Point(x, view.ChartArea.Top + 40));
            view.Release();
        }

        pane.ShowStats(true);
        Arrange(window);
        var parts = pane.StatsShown!.Page!.Whole.Parts;
        var burst = parts.First(p => p.Kind == BurstKind.Burst).Time;
        ClickAt((burst.From + burst.To) / 2);
        Assert.Equal((burst, burst), (pane.Section!.Value, pane.StatsShown.Page!.Stats.Section!.Value));
        var normal = parts.First(p => p.Kind is null && p.Time.Seconds > 4).Time;
        ClickAt((normal.From + normal.To) / 2); // no burst: nothing changes
        Assert.Equal(burst, pane.Section);
        Assert.True(pane.Escape());
        Assert.Null(pane.Section);

        pane.ShowStats(false);
        Arrange(window);
        ClickAt((burst.From + burst.To) / 2);
        Assert.Null(pane.Section);
        window.Close();
    });

    [Fact]
    public void Leaving_out_time_without_damage_is_remembered_and_counts_in_sections_and_kinds() => StaThread.Run(() =>
    {
        // Nothing is done from 40 to 60, and the burst is from 30 to 60.
        var fight = InventedFights.ThreePhases() with
        {
            Seconds = 100, BossHp = [], Damage = [.. Enumerable.Range(0, 101).Select(s => new DamageReading(s, 1000L * (Math.Min(s, 40) + Math.Max(0, s - 60))))],
            Marks = [new(30, FightMarkTypes.SkillUsed, BurstCooldowns.BurstId)],
        };
        var (options, saved) = (new GraphOptions(), 0);
        var window = Open(new Store { ["1"] = fight }, options, _ => saved++);
        window.Pane.ShowStats(true);
        var stats = window.Pane.StatsShown!;
        var box = All<CheckBox>(stats).Single(b => Name(b) == "Leave out time without damage");
        Assert.Equal((80, 10), (stats.Page!.Stats.Length, stats.Page.Stats.Bursts[0].Seconds));
        var before = saved;

        box.IsChecked = false;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal((false, before + 1), (options.StatsLeaveOut, saved));
        Assert.Equal((100, 30), (stats.Page.Stats.Length, stats.Page.Stats.Bursts[0].Seconds));
        var first = All<CheckBox>(stats).Single(b => Name(b) == "Only the first seconds of each burst");
        first.IsChecked = true;
        first.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        All<NumberBox>(stats).Single(b => Name(b) == "First seconds of bursts").Value = 8;
        Assert.Equal((true, 24, 8, before + 3), (options.StatsFirst, options.StatsOriginSeconds, options.StatsSeconds, saved));
        Assert.Equal((true, 8, 8), (stats.Page.First, stats.Page.Stats.Bursts[0].Start.Seconds, stats.Page.Stats.AllBursts!.Start.Seconds));
        All<ComboBox>(stats).Single(b => Name(b) == "How to show the skills").SelectedIndex = (int)SkillsView.Timeline;
        Assert.Equal(SkillsView.Timeline, options.StatsSkills);
        window.Pane.PickSection(new Span(30, 60));
        Assert.Equal(SkillsView.Timeline, stats.Page.Skills);
        Assert.Equal(30, stats.Page.Stats.Length);
        options.StatsLeaveOut = true;
        window.Pane.PickSection(null);
        Press(All<Button>(stats).Single(b => Name(b) == "Normal")); // without the time outside of bursts
        Assert.Equal((10, 20), (stats.Page.Stats.Length, stats.Page.Scope.WithoutDamage));
        window.Close();
    });

    [Fact]
    public void A_ring_under_another_id_than_the_chosen_one_is_counted_and_the_choice_stays() => StaThread.Run(() =>
    {
        const string Video = "damage-graph-buff-video-ring";
        var fight = InventedFights.ThreePhases();
        fight = fight with
        {
            Marks = [.. fight.Marks.Append(new(20, FightMarkTypes.BuffAppeared, Video)).Append(new(34, FightMarkTypes.BuffDisappeared, Video)).OrderBy(m => m.Seconds)],
            Names = new Dictionary<string, string>(fight.Names) { [Video] = "Ring of Restraint" },
        };
        var options = new GraphOptions { Stats = { [""] = new StatChoices { Origin = "origin-in-play", Ror = "ring-in-play" } } };
        var window = Open(new Store { ["1"] = fight }, options, _ => { });
        Arrange(window);
        window.Pane.ShowStats(true);
        Arrange(window);
        Press(All<Button>(window.Pane.StatsShown!).Single(b => Name(b) == "Stats Settings"));
        var ring = All<ComboBox>(window).Single(b => Name(b) == "Ring of Restraint");
        var origin = All<ComboBox>(window).Single(b => Name(b) == "Origin Skill");
        Assert.Equal(Video, ((StatsPick)ring.SelectedItem).Id);

        origin.SelectedIndex = origin.Items.Count - 1; // another choice leaves the ring of play as it is

        Assert.Equal((((StatsPick)origin.SelectedItem).Id, "ring-in-play"), (options.Stats[""].Origin, options.Stats[""].Ror));
        Assert.Equal(Video, ((StatsPick)ring.SelectedItem).Id);
        window.Close();
    });

    [Fact]
    public void The_buff_picked_in_the_stats_is_remembered() => StaThread.Run(() =>
    {
        var store = new Store { ["1"] = InventedFights.ThreePhases() };
        var (options, saved) = (new GraphOptions(), 0);
        var window = Open(store, options, _ => saved++);
        window.Pane.ShowStats(true);
        var box = All<ComboBox>(window.Pane.StatsShown!).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Buff to show");
        var before = saved;

        box.SelectedIndex = box.Items.Count - 1;

        var picked = ((StatsPick)box.SelectedItem).Id;
        Assert.NotNull(picked);
        Assert.Equal((picked, before + 1), (Assert.Single(options.StatsBuffs).Value, saved));
        Assert.Empty(options.Stats); // which skill is the ring is still guessed
        window.Close();

        var again = Open(store, options, _ => { });
        again.Pane.ShowStats(true);
        box = All<ComboBox>(again.Pane.StatsShown!).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Buff to show");
        Assert.Equal(picked, ((StatsPick)box.SelectedItem).Id);
        again.Close();
    });

    [Fact]
    public void Stats_can_have_their_own_window_and_go_back() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var saved = 0;
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, options, _ => saved++);
        Arrange(window);
        var pane = window.Pane;
        pane.ShowStats(true);
        var panel = pane.StatsShown!;
        var part = panel.Page!.Whole.Parts[1].Time;
        pane.PickSection(part);
        Press(All<Button>(panel).Single(b => Name(b) == "Normal"));
        var kinds = panel.Page!.Kinds;

        Press(All<Button>(All<StatsPanel>(window).Single()).Single(b => Name(b) == "Open in a window of its own"));
        Assert.True(options.StatsInWindow && saved > 0);
        Assert.Same(panel, pane.StatsWindow!.Content);
        Assert.StartsWith("Stats: Boss Fight, ", pane.StatsWindow.Title);
        Assert.Equal((part, kinds), (pane.Section!.Value, panel.Page!.Kinds)); // as it was beside the graph
        Assert.NotEqual(PartKinds.All, kinds);

        pane.StatsWindow.Close();
        Assert.Equal((null, null, null), (pane.StatsShown, pane.StatsWindow, pane.Section));
        pane.ShowStats(true); // remembered
        Assert.NotNull(pane.StatsWindow);
        Press(All<Button>(pane.StatsWindow!).Single(b => Name(b) == "Put back beside the graph"));
        Assert.False(options.StatsInWindow);
        Assert.Null(pane.StatsWindow);
        Assert.Same(panel, All<StatsPanel>(window).Single());
        Assert.Equal(Visibility.Visible, panel.Visibility);
        window.Close();
        pane.Leave();
        Assert.Null(pane.StatsShown);
    });

    [Fact]
    public void Kinds_of_parts_are_counted_together_in_the_stats_window_also_in_a_section() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, new GraphOptions { StatsInWindow = true }, _ => { });
        Arrange(window);
        var pane = window.Pane;
        pane.ShowStats(true);
        var own = pane.StatsWindow!;
        StatsPage Page() => pane.StatsShown!.Page!;
        void PressIt(string name) => Press(All<Button>(own).Single(b => Name(b) == name));
        var whole = Page().Whole;
        Assert.Null(pane.View.Counted);

        PressIt("Overall"); // everything was on
        Assert.True(Page().IsNothing);
        Assert.Empty(pane.View.Counted!);
        PressIt("Bursts");
        PressIt("Minis");
        var bursts = whole.Bursts.Where(b => b.Kind != BurstKind.Unknown).ToList();
        Assert.Equal(bursts.Select(b => b.Time), pane.View.Counted!);
        Assert.Equal(bursts.Sum(b => b.Damage!.Value.Value), Page().Stats.Damage!.Value.Value, 0);
        Assert.Equal(bursts[0].Share, Page().Stats.Bursts[0].Share); // still of the whole fight
        Arrange(window);
        Render(window, "81-two-kinds-on");

        // A section on the graph: the same kinds, only in it.
        var burst = bursts[0].Time;
        pane.PickSection(new Span(0, burst.To - 5));
        Assert.Equal([burst with { To = burst.To - 5 }], pane.View.Counted!);
        Assert.True(Page().IsSection);
        Arrange(window);
        Render(window, "83-two-kinds-of-a-section");
        PressIt("Whole Section");
        Assert.Null(pane.View.Counted);
        Assert.Equal(burst.To - 5, Page().Stats.Length, 6);

        // A burst's row highlights it, and lets it go again.
        var row = $"Burst 1, {StatsText.Between(burst)}";
        PressIt(row);
        Assert.Equal((burst, burst), (pane.Section!.Value, pane.View.Sections[0]));
        PressIt(row);
        Assert.Empty(pane.Sections);

        PressIt("Overall");
        own.Close(); // nothing would say what is left out
        Assert.Null(pane.View.Counted);
        window.Close();
        pane.Leave();
    });

    [Fact]
    public void The_graph_names_the_bursts_with_origin_once_it_is_chosen() => StaThread.Run(() =>
    {
        var fight = InventedFights.ThreePhases();
        fight = fight with { Marks = [.. fight.Marks, new(10, FightMarkTypes.SkillUsed, "big-one")] };
        var options = new GraphOptions();
        var window = Open(new Store { ["1"] = fight }, options, _ => { });
        Arrange(window);
        var pane = window.Pane;
        List<string> Labels() => [.. Enumerable.Range(0, (int)pane.View.ActualWidth).Select(x => pane.View.FullLabelAt(new Point(x, pane.View.ChartArea.Top - 12))).OfType<string>().Distinct()];
        pane.ShowStats(true);
        Arrange(window);
        Assert.DoesNotContain(Labels(), l => l.Contains("(O)", StringComparison.Ordinal));
        Press(All<Button>(pane.StatsShown!).Single(b => Name(b) == "Stats Settings"));
        var origin = All<ComboBox>(window).Single(b => Name(b) == "Origin Skill");

        origin.SelectedItem = origin.Items.Cast<StatsPick>().Single(p => p.Id == "big-one");
        Arrange(window);

        Assert.Matches(@"^B\d+ \(O\) ", Assert.Single(Labels(), l => l.Contains("(O)", StringComparison.Ordinal)));
        // Its bursts and its marks have one colour, and one box among the shaded times; it isn't with the skills.
        var skill = GraphKeys.Skill("big-one");
        var colors = new GraphColors(options, dark: true, "", "big-one");
        Assert.Equal(("#F08C3A", "#F08C3A"), (colors.Hex(GraphKeys.Origin), colors.Hex(skill)));
        pane.ShowOptions(true);
        Arrange(window);
        var panel = All<ShowPanel>(window).Single();
        Assert.DoesNotContain(All<Button>(panel), b => Name(b) == "Don't use Big one");
        Render(window, "82-origin-in-the-graph");
        Click(Box(window, "Origin"));
        Arrange(window);
        Assert.False(options.IsShown(GraphKeys.Origin) || pane.View.LaidRows.Any(r => r.Items.Contains(skill)));
        Assert.DoesNotContain(Labels(), l => l.Contains("(O)", StringComparison.Ordinal));
        Click(Box(window, "Origin"));
        Arrange(window);
        Assert.True(options.IsShown(GraphKeys.Origin) && pane.View.LaidRows.Any(r => r.Items.Contains(skill)) && options.IsShown(GraphKeys.Burst));
        options.Colors[GraphKeys.Origin] = "#112233";
        Assert.Equal("#112233", colors.Hex(skill));
        options.Colors[skill] = "#445566"; // picked at a mark
        Assert.Equal(("#112233", "#445566"), (colors.Hex(GraphKeys.Origin), colors.Hex(skill)));
        window.Close();
        pane.Leave();
    });

    [Fact]
    public void A_burst_is_ignored_in_the_stats_and_counted_again() => StaThread.Run(() =>
    {
        var store = new Store { ["1"] = InventedFights.ThreePhases() };
        var window = Open(store, new() { StatsFolded = ["Summary", "Mini Bursts", "Normal"] }, _ => { });
        var pane = window.Pane;
        pane.ShowStats(true);
        Arrange(window);
        var stats = pane.StatsShown!;
        var (bursts, damage) = (stats.Page!.Whole.Bursts, stats.Page.Whole.Damage);
        var first = bursts.First(b => b.Kind == BurstKind.Burst);
        List<string> Labels() => [.. Enumerable.Range(0, (int)pane.View.ActualWidth).Select(x => pane.View.FullLabelAt(new Point(x, pane.View.ChartArea.Top - 12))).OfType<string>().Distinct()];
        pane.PickSection(first.Time);
        Arrange(window);

        Press(All<Button>(stats).Single(b => Name(b) == "Ignore Burst 1"));
        Arrange(window);

        Assert.Equal([first.Time.From], store["1"]!.IgnoredBursts!);
        Assert.Equal((bursts.Count - 1, 1, damage), (stats.Page!.Whole.Bursts.Count, stats.Page.Whole.Ignored.Count, stats.Page.Whole.Damage));
        Assert.Null(pane.Section); // it is no part of its own any more
        Assert.Contains("B1 ignored in Stats", Labels());
        Render(window, "86-ignored-burst");

        Press(All<Button>(stats).Single(b => Name(b) == "Count Burst 1 Again"));
        Arrange(window);
        Assert.Equal((bursts.Count, 0), (stats.Page!.Whole.Bursts.Count, stats.Page.Whole.Ignored.Count));
        Assert.DoesNotContain("B1 ignored in Stats", Labels());

        var at = Enumerable.Range((int)pane.View.ChartArea.Left + 1, (int)pane.View.ChartArea.Width - 2).Select(x => new Point(x, pane.View.ChartArea.Top + 10))
            .First(p => pane.MenuAt(p).Any(i => Text(i) == "Ignore This Burst in Stats"));
        Choose(pane.MenuAt(at), "Ignore This Burst in Stats");
        Assert.Single(stats.Page!.Whole.Ignored);
        Choose(pane.MenuAt(at), "Count This Burst in Stats Again");
        Assert.Empty(stats.Page!.Whole.Ignored);
        window.Close();
        pane.Leave();
    });

    [Fact]
    public void The_burst_that_is_looked_at_keeps_being_it_when_bursts_are_defined_anew() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        var pane = window.Pane;
        pane.ShowStats(true);
        var graph = new FightGraph(InventedFights.ThreePhases());
        var burst = graph.Bursts.First(b => b.Kind == BurstKind.Burst).Time;
        pane.PickSection(burst);
        pane.PickBursts(null);
        Arrange(window);
        var seconds = All<NumberBox>(window).First(b => Name(b) == "Burst Lasts");

        seconds.Value = 12;

        var shorter = burst with { To = burst.From + 12 };
        Assert.Equal(shorter, pane.Section);
        Assert.Equal([shorter], pane.View.Sections);

        var dragged = new Span(3, 50); // no burst: it stays where it is
        pane.PickSection(dragged);
        seconds.Value = 20;
        Assert.Equal(dragged, pane.Section);
        window.Close();
        pane.Leave();
    });

    [Fact]
    public void A_bursts_own_icon_can_end_it() => StaThread.Run(() =>
    {
        var fight = InventedFights.ThreePhases();
        const string Icon = "skill-notifier-burst-character-1";
        var options = new GraphOptions();
        var window = Open(new Store { ["1"] = fight with { Marks = [.. fight.Marks, new(6, FightMarkTypes.BuffAppeared, Icon), new(33, FightMarkTypes.BuffDisappeared, Icon)] } }, options, _ => { });
        Arrange(window);
        window.Pane.ShowStats(true);
        var panel = window.Pane.StatsShown!;
        Press(All<Button>(panel).Single(b => Name(b) == "Stats Settings"));
        var ends = All<ComboBox>(window).Single(b => Name(b) == "Burst Ends");

        ends.SelectedItem = ends.Items.Cast<StatsPick>().Single(p => p.Name == "Burst Buff disappears");

        Assert.Equal(33, panel.Page!.Whole.Bursts[0].Time.To);
        Assert.Contains(All<ComboBox>(panel).Single(b => Name(b) == "Buff to show").Items.Cast<StatsPick>(), p => p.Name == "Burst Buff");
        window.Close();
        window.Pane.Leave();
    });

    [Fact]
    public void Without_room_beside_the_graph_stats_open_in_their_own_window() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, options, _ => { });
        ArrangeIn(window, new Size(740, 600));
        window.Pane.ShowStats(true);
        Assert.NotNull(window.Pane.StatsWindow);
        Assert.False(options.StatsInWindow); // only here
        window.Pane.ShowStats(false);

        ArrangeIn(window, new Size(1100, 600));
        window.Pane.ShowStats(true);
        Assert.Null(window.Pane.StatsWindow);
        ArrangeIn(window, new Size(770, 600)); // made smaller since: the panel gives way
        Assert.Equal(290, window.Pane.StatsShown!.Width);

        var part = window.Pane.StatsShown.Page!.Whole.Parts[1].Time;
        window.Pane.PickSection(part);
        // Smaller than it can give way: it moves out and the graph has all of the window.
        Arrange(window, new Size(700, 600));
        var own = window.Pane.StatsWindow!;
        Arrange(window, new Size(700, 600));
        Assert.True(window.Pane.View.ActualWidth > 600);
        Assert.Equal(part, window.Pane.Section!.Value);
        Assert.False(options.StatsInWindow);
        var back = All<Button>(own).Single(b => Name(b) == "Put back beside the graph");
        Assert.False(back.IsEnabled);
        Assert.StartsWith("Make the graph's window wider", (string)back.ToolTip);
        Arrange(window, new Size(760, 600));
        Assert.True(back.IsEnabled);
        Press(back);
        Arrange(window, new Size(760, 600));
        Assert.Null(window.Pane.StatsWindow);
        Assert.Equal(StatsPanel.Narrowest, window.Pane.StatsShown!.Width);
        window.Close();
        window.Pane.Leave();
    });

    [Fact]
    public void What_a_burst_is_can_also_be_chosen_in_the_stats_settings() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, options, _ => { });
        Arrange(window);
        window.Pane.ShowStats(true);
        Arrange(window);
        var panel = window.Pane.StatsShown!;
        Assert.DoesNotContain(All<ComboBox>(window), b => Name(b) == "Burst Starts With");
        Press(All<Button>(panel).Single(b => Name(b) == "Stats Settings"));
        Assert.Equal("stats settings", panel.Card.About); // over the graph, as its other cards
        Assert.DoesNotContain(All<FloatingCard>(panel), c => c.About is not null);
        var lasts = All<MapleOverlay.Features.Common.NumberBox>(window).Single(b => Name(b) == "Burst Lasts");

        lasts.Value = 45;

        Assert.Equal(45, Assert.Single(options.Bursts).Value.Burst.Seconds);
        Assert.Equal(45, panel.Page!.Whole.Bursts.First(b => b.Kind == BurstKind.Burst).Time.Seconds);
        Render(window, "78-stats-settings");
        var button = All<Button>(panel).Single(b => Name(b) == "Stats Settings");
        var under = button.TranslatePoint(new Point(0, button.ActualHeight), panel.Card);
        Assert.InRange(under.X, 0, panel.Card.ActualWidth); // the card is under its button
        Assert.InRange(under.Y, -10, 0);
        // "(end not seen)" is in full in the line under a name.
        var unseen = All<TextBlock>(panel).Where(t => t.Text == "(end not seen)").ToList();
        Assert.NotEmpty(unseen);
        Assert.All(unseen, t => Assert.False(Theme.TrimmedText.IsCut(t)));
        Assert.All(unseen, t => Assert.InRange(t.TranslatePoint(new Point(t.ActualWidth, 0), panel).X, 0, panel.ActualWidth - 14));
        Press(All<Button>(window).Single(b => Equals(b.Content, "Back to the Usual")));
        Assert.Equal(30, lasts.Value);
        Assert.Empty(options.Bursts);
        Assert.True(window.Pane.Escape()); // only the settings
        Assert.Null(panel.Card.About);
        Assert.NotNull(window.Pane.StatsShown);

        Press(All<Button>(panel).Single(b => Name(b) == "Stats Settings"));
        Press(All<Button>(panel).Single(b => Name(b) == "Open in a window of its own"));
        Assert.Null(panel.Card.About);
        Press(All<Button>(panel).Single(b => Name(b) == "Stats Settings"));
        Assert.Contains(lasts, All<MapleOverlay.Features.Common.NumberBox>(window.Pane.StatsWindow!)); // over that window now
        window.Close();
        window.Pane.Leave();
    });

    [Fact]
    public void A_shortened_label_over_a_burst_is_told_in_full_when_pointed_at() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        var view = window.Pane.View;
        var labels = Enumerable.Range(0, (int)view.ActualWidth).Select(x => view.FullLabelAt(new Point(x, view.ChartArea.Top - 12))).OfType<string>().Distinct().ToList();

        Assert.Equal(5, labels.Count);
        Assert.Contains(labels, l => l.StartsWith("M1 at least ", StringComparison.Ordinal));
        Assert.Null(view.FullLabelAt(new Point(view.ChartArea.Left + 100, view.ChartArea.Top + 50)));
        window.Close();
    });

    [Fact]
    public void A_recording_is_linked_watched_from_the_chart_and_unlinked() => StaThread.Run(() =>
    {
        var store = new Store { ["1"] = InventedFights.ThreePhases() };
        var window = Open(store, new(), _ => { });
        Arrange(window);
        var pane = window.Pane;
        var on = new Point(pane.View.ChartArea.Left + 200, pane.View.ChartArea.Top + 100);
        Assert.DoesNotContain(pane.MenuAt(on), i => Text(i).StartsWith("Watch from", StringComparison.Ordinal));
        pane.Recording.PickVideo = () => null;
        Press(All<Button>(window).Single(b => b.Content as string == "Recording"));
        Assert.Null(store["1"]!.Recording);

        pane.Recording.PickVideo = () => @"C:\nowhere\fight.mp4";
        Press(All<Button>(window).Single(b => b.Content as string == "Recording"));
        Assert.Equal(@"C:\nowhere\fight.mp4", store["1"]!.Recording);
        Assert.Equal(@"C:\nowhere\fight.mp4", pane.Recording.Shown!.Player.Path);
        Assert.Contains(pane.MenuAt(on), i => Text(i).StartsWith("Watch from", StringComparison.Ordinal));

        Choose(pane.Recording.Menu("1", store["1"]!), "Remove the Recording's Link");
        Assert.Equal((null, null), (store["1"]!.Recording, pane.Recording.Shown));
    });

    [Fact]
    public void A_part_in_stats_is_gone_to_in_the_open_recording() => StaThread.Run(() =>
    {
        var video = Path.GetTempFileName(); // empty: the test says when it is open
        try
        {
            var store = new Store { ["1"] = InventedFights.ThreePhases() with { Recording = video, RecordingStart = 100 } };
            var window = Open(store, new(), _ => { });
            Arrange(window);
            var pane = window.Pane;
            pane.Recording.Watch("1", store["1"]!, 0);
            var player = pane.Recording.Player;
            player.Opened(6000);
            pane.ShowStats(true);
            var burst = pane.StatsShown!.Page!.Whole.Bursts[0].Time;
            void PressBurst() => Press(All<Button>(pane.StatsShown!).First(b => Name(b).StartsWith("Burst 1,", StringComparison.Ordinal)));

            PressBurst();
            Assert.Equal(100 + burst.From, player.VideoSeconds, 6);
            Assert.Equal(burst.From, pane.View.Playing!.Value, 6);

            player.GoTo(burst.To);
            PressBurst(); // let go: the recording stays where it is
            Assert.Empty(pane.View.Sections);
            Assert.Equal(100 + burst.To, player.VideoSeconds, 6);
            pane.Leave();
            window.Close();
        }
        finally
        {
            File.Delete(video);
        }
    });

    // Whether it shows, by itself and by what it is in.
    private static bool Shows(FrameworkElement element, FrameworkElement upTo)
    {
        for (DependencyObject? at = element; at is not null && at != upTo; at = LogicalTreeHelper.GetParent(at))
        {
            if (at is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }
        return true;
    }

    private static string? Says(FightGraphPane pane) =>
        All<TextBlock>(pane.Strip).Where(t => Shows(t, pane) && t.Text.Contains(' ', StringComparison.Ordinal) && t.Text != "Graph transparency").Select(t => t.Text).SingleOrDefault();

    [Fact]
    public void The_video_shows_in_the_chart_or_above_the_graph_and_moves_to_its_own_window_and_back() => StaThread.Run(() =>
    {
        var video = Path.GetTempFileName(); // empty: the test says when it is open
        try
        {
            var store = new Store { ["1"] = InventedFights.ThreePhases() with { Recording = video, RecordingStart = 100 } };
            var (options, saved) = (new GraphOptions(), 0);
            var window = Open(store, options, _ => saved++);
            Arrange(window);
            var pane = window.Pane;
            var player = pane.Recording.Player;
            player.HasPicture = false;
            Assert.Equal((null, Visibility.Collapsed), (player.Path, pane.Strip.Visibility)); // off at first
            Assert.Null(pane.View.OverVideo);

            Tick(Box(window, "Video"), true);
            Arrange(window);
            player.Opened(6000);
            Assert.True(options.ShowVideo && saved > 0);
            Assert.Null(pane.Recording.Shown); // no window for it
            var chart = (Grid)pane.View.Parent;
            var behind = Assert.IsType<Grid>(player.Screen.Parent);
            Assert.Same(chart, behind.Parent);
            Assert.True(chart.Children.IndexOf(behind) < chart.Children.IndexOf(pane.View));
            var area = pane.View.ChartArea;
            Assert.Equal((area.X, area.Y, area.Width, area.Height), (behind.Margin.Left, behind.Margin.Top, behind.Width, behind.Height));
            Assert.Equal(0.5, pane.View.OverVideo);

            // A double click, here "Watch from", goes there without a window.
            pane.Recording.Watch("1", store["1"]!, 42);
            Assert.Equal((142, 42, null), (player.VideoSeconds, pane.View.Playing, pane.Recording.Shown));

            All<MapleOverlay.Features.Common.NumberBox>(pane.Strip).Single().Value = 80;
            Assert.Equal(0.8, options.VideoTransparency);
            Assert.Equal(0.2, pane.View.OverVideo!.Value, 6);

            RadioButton Place(string name) => All<RadioButton>(pane.Strip).Single(b => Equals(b.Content, name));
            Place("Above the graph").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Arrange(window);
            Assert.Equal(VideoPlace.Above, options.VideoPlace);
            Assert.Null(pane.View.OverVideo); // as solid as without a video
            var above = Assert.IsType<Grid>(player.Screen.Parent);
            Assert.NotSame(behind, above);
            Assert.True(above.TransformToAncestor(pane).Transform(new Point(0, above.ActualHeight)).Y <= pane.View.TransformToAncestor(pane).Transform(new Point()).Y);
            Assert.Equal(142, player.VideoSeconds);

            Press(All<Button>(pane.Strip).Single(b => Equals(b.Content, "Video in own window")));
            Assert.Same(player, pane.Recording.Shown!.Player);
            Assert.Equal((142, 42), (player.VideoSeconds, pane.View.Playing));
            Assert.Equal("The recording is in its own window.", Says(pane));
            Assert.NotSame(above, player.Screen.Parent);
            Press(All<Button>(pane.Strip).Single(b => Equals(b.Content, "Show it here")));
            Assert.Null(pane.Recording.Shown);
            Assert.Same(above, player.Screen.Parent);
            Assert.Equal((142, 42), (player.VideoSeconds, pane.View.Playing));

            // Off: the recording has a window again.
            Tick(Box(window, "Video"), false);
            Assert.Equal((null, Visibility.Collapsed), (player.Path, pane.Strip.Visibility));
            pane.Recording.Watch("1", store["1"]!, 0);
            Assert.NotNull(pane.Recording.Shown);
            Tick(Box(window, "Video"), true); // asked for here: the window goes
            Assert.Null(pane.Recording.Shown);
            Assert.Same(above, player.Screen.Parent);

            pane.Leave();
            Assert.Null(player.Path);
            window.Close();
        }
        finally
        {
            File.Delete(video);
        }

        static void Tick(CheckBox box, bool on)
        {
            box.IsChecked = on;
            box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
    });

    [Fact]
    public void Where_there_is_no_video_to_show_the_bar_says_why() => StaThread.Run(() =>
    {
        var video = Path.GetTempFileName();
        try
        {
            var store = new Store
            {
                ["4"] = InventedFights.ThreePhases(),
                ["3"] = InventedFights.ThreePhases() with { Recording = @"C:\nowhere\fight.mp4", RecordingStart = 10 },
                ["2"] = InventedFights.ThreePhases() with { Recording = video, RecordingStart = 10 },
                ["1"] = InventedFights.ThreePhases() with { Recording = video },
            };
            var window = Open(store, new GraphOptions { ShowVideo = true }, _ => { });
            Arrange(window);
            var pane = window.Pane;
            pane.Recording.Player.HasPicture = false;
            void Older() => Press(All<Button>(window).Single(b => Name(b) == "Older fight"));
            Assert.Equal("No recording is linked to this fight.", Says(pane));
            Render(window, "76-video-none");

            Older();
            Assert.StartsWith("The video file wasn't found", Says(pane), StringComparison.Ordinal);
            Assert.Null(pane.View.OverVideo); // the graph is as ever

            Older();
            pane.Recording.Player.Opened(600);
            Assert.Equal("0:00 of the fight", Says(pane));
            pane.Recording.Player.Failed();
            Assert.StartsWith("Windows can't play", Says(pane), StringComparison.Ordinal);

            Older();
            pane.Recording.Player.Opened(600);
            Assert.Contains(All<TextBlock>(pane.Strip), t => t.Text.StartsWith("Where the fight starts in this video isn't known", StringComparison.Ordinal));

            window.Close();
        }
        finally
        {
            File.Delete(video);
        }
    });

    [Fact]
    public void The_chart_fades_with_the_transparency_and_the_numbers_beside_it_do_not() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, new(), _ => { });
        var size = Arrange(window);
        var view = window.Pane.View;
        var (at, area) = (view.TransformToAncestor((Visual)window.Content).Transform(new Point()), view.ChartArea);
        var (inside, beside) = (new Rect(at.X + area.X + 2, at.Y + area.Y + 4, area.Width - 4, area.Height - 8), new Rect(at.X, at.Y + area.Y, view.Left - 4, area.Height));

        var solid = Colours(inside);
        var numbers = Colours(beside);
        view.OverVideo = 0.3;
        var faded = Colours(inside);
        Assert.Equal(numbers, Colours(beside));
        view.OverVideo = 0;
        Assert.InRange(faded, 1, solid * 0.6);
        Assert.Equal(0, Colours(inside));
        window.Close();

        // How far the pixels are from the background, all together.
        double Colours(Rect part)
        {
            Arrange(window);
            var pixels = Render(window, null);
            var wide = (int)size.Width * 2;
            var back = ((SolidColorBrush)window.FindResource("Theme.Bg")).Color;
            var sum = 0.0;
            for (var y = (int)(part.Top * 2); y < (int)(part.Bottom * 2); y++)
            {
                for (var x = (int)(part.Left * 2); x < (int)(part.Right * 2); x++)
                {
                    var p = pixels[(y * wide) + x];
                    sum += Math.Abs(((p >> 16) & 255) - back.R) + Math.Abs(((p >> 8) & 255) - back.G) + Math.Abs((p & 255) - back.B);
                }
            }
            return sum;
        }
    });

    [Fact]
    public void Video_settings_written_by_hand_are_kept_in_range()
    {
        Assert.Equal((1, 0.9), (new GraphOptions { VideoTransparency = 7 }.Transparency, new GraphOptions { VideoShare = 5 }.ShareOfVideo));
        Assert.Equal((0.5, 0.55), (new GraphOptions { VideoTransparency = double.NaN }.Transparency, new GraphOptions { VideoShare = double.NaN }.ShareOfVideo));
        Assert.Equal((0, 0.1), (new GraphOptions { VideoTransparency = -1 }.Transparency, new GraphOptions { VideoShare = -1 }.ShareOfVideo));
    }

    [Fact]
    public void A_section_dragged_over_the_chart_has_stats_of_its_own() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["2"] = InventedFights.ThreePhases(), ["1"] = InventedFights.OnePhase() }, new(), _ => { });
        Arrange(window);
        var (pane, view) = (window.Pane, window.Pane.View);
        var (from, to) = (new Point(view.ChartArea.Left + 100, view.ChartArea.Top + 50), new Point(view.ChartArea.Left + 300, view.ChartArea.Top + 80));

        Assert.True(view.PressRight(to)); // also from right to left
        view.PointerMoved(from, pressed: true);
        Assert.Null(pane.Section);
        view.Release();

        Assert.Equal((view.Find(from).Seconds!.Value, view.Find(to).Seconds!.Value), (pane.Section!.Value.From, pane.Section.Value.To));
        Assert.Equal(pane.Sections, view.Sections);
        Assert.Equal(pane.Section, pane.StatsShown!.Page!.Stats.Section);
        Assert.Equal(0, view.From); // it didn't move along

        view.PressRight(from);
        view.PointerMoved(from + new Vector(2, 0), pressed: true);
        view.Release(); // a click: the menu's, the section stays
        Assert.NotNull(pane.Section);
        view.PressRight(from);
        view.PointerMoved(to, pressed: true);
        Assert.True(pane.Escape()); // only the drag
        Assert.NotNull(pane.Section);
        Assert.True(pane.Escape());
        Assert.Null(pane.Section);
        Assert.Null(pane.StatsShown.Page.Stats.Section);

        var chip = All<CheckBox>(window).Single(b => Name(b) == "Select Section");
        Click(chip);
        Drag(view, from, to);
        Assert.NotNull(pane.Section);
        Assert.False(chip.IsChecked == true || view.Selecting);
        Choose(pane.MenuAt(from), "Stats of the Whole Fight");
        Assert.Null(pane.Section);
        Choose(pane.MenuAt(from), pane.MenuAt(from).Select(Text).Single(t => t.StartsWith("Stats of This", StringComparison.Ordinal)));
        Assert.Contains(pane.Section!.Value, pane.StatsShown.Page.Whole.Parts.Select(p => p.Time));
        Press(All<Button>(window).Single(b => Name(b) == "Older fight"));
        Assert.Null(pane.Section);
        window.Close();
        pane.Leave();
    });

    [Fact]
    public void The_title_names_the_character_the_fight_was_recorded_on() => StaThread.Run(() =>
    {
        var store = new Store { ["1"] = InventedFights.ThreePhases() with { Character = "id-1" } };
        var window = Open(store, new(), _ => { }, characterName: id => id == "id-1" ? "Hero" : null);
        Arrange(window);
        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains(", on Hero", StringComparison.Ordinal));
    });

    private static FightGraphWindow Open(IFightStore store, GraphOptions options, Action<GraphOptions> save, ISkillLooks? looks = null,
        Action<MapleOverlay.Core.Alerts.IGlowColorChoice>? colorChoice = null, Func<string, string?>? characterName = null, string? character = null)
    {
        var images = new FakeTemplateImages();
        foreach (var (id, picture) in InventedFights.Pictures)
        {
            images.Set(id, picture);
        }
        var browser = new FightBrowser(store);
        Assert.True(browser.Newest());
        var window = new FightGraphWindow(browser, options, save, looks ?? new SkillLooks(images), character, colorChoice: (choice, recent) =>
        {
            colorChoice?.Invoke(choice);
            return new MapleOverlay.App.Alerts.ColorOptionsView(choice, recent);
        }, characterName: characterName);
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        return window;
    }

    private static Size Arrange(FightGraphWindow window, Size? to = null)
    {
        var root = (FrameworkElement)window.Content;
        var size = to ?? new Size(Width, Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        return size;
    }

    private static int[] Render(FightGraphWindow window, string? name)
    {
        var size = Arrange(window, name switch { "24-small-window" => new Size(520, 420), "50-two-graphs" or "52-pointing-at-both" or "53-out-of-sync" => new Size(Width, 860), "51-side-by-side" => new Size(1400, 700), _ => null });
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("Theme.Bg"), null, new Rect(size));
        }
        picture.Render(back);
        picture.Render((Visual)window.Content);
        if (name is not null && Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(folder, $"{name}.png"));
            png.Save(file);
        }
        var pixels = new int[picture.PixelWidth * picture.PixelHeight];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return pixels;
    }

    [Fact]
    public void Every_button_that_opens_something_closes_it_with_the_next_click() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() with { Recording = "C:\\fight.mp4" } }, new GraphOptions(), _ => { });
        (window.Width, window.Height) = (1200, 760);
        var pane = window.Pane;
        FloatingCard Card() => All<FloatingCard>(window).Single(c => c.Parent is Grid g && g.Children.Contains(c) && !All<StatsPanel>(window).Any(p => All<FloatingCard>(p).Contains(c)));
        foreach (var name in new[] { "How DPS Is Counted", "Phases", "Bursts", "Flip", "Grid Lines" })
        {
            Clicks.Toggle(window, () => All<Button>(window).First(b => Name(b) == name), () => Card().About is not null);
        }
        foreach (var tip in new[] { "Setups", "Recording" })
        {
            Clicks.Toggle(window, () => All<Button>(window).First(b => (b.Content as string)?.StartsWith(tip, StringComparison.Ordinal) == true));
        }
        Clicks.Toggle(window, () => All<Button>(window).First(b => (b.Content as string)?.StartsWith("Show and Colours", StringComparison.Ordinal) == true), () => All<ShowPanel>(window).Single().Visibility == Visibility.Visible);
        pane.ShowOptions(true);
        Clicks.Toggle(window, () => All<Button>(window).First(b => Name(b) == "Colour of Total Damage"), () => Card().About is not null);
        pane.ShowOptions(false);
        Clicks.Toggle(window, () => All<Button>(window).First(b => (b.Content as string)?.StartsWith("Stats", StringComparison.Ordinal) == true), () => pane.StatsShown is not null);
        pane.ShowStats(true);
        Clicks.Toggle(window, () => All<Button>(window).First(b => Name(b) == "Stats Settings"), () => pane.StatsShown!.Card.About is not null);
        window.Close();
        pane.Leave();
    });

    [Fact]
    public void A_card_closed_by_a_press_elsewhere_opens_with_the_next_click_or_from_a_menu() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.ThreePhases() }, new GraphOptions(), _ => { });
        (window.WindowStartupLocation, window.Left, window.Top, window.ShowInTaskbar, window.ShowActivated) = (WindowStartupLocation.Manual, -4000, 0, false, false);
        window.Show(); // else a press is nowhere
        Clicks.Wait();
        var card = All<FloatingCard>(window).First(c => !All<StatsPanel>(window).Any(p => All<FloatingCard>(p).Contains(c)));
        Button Grid() => All<Button>(window).First(b => Name(b) == "Grid Lines");
        void PressOn(UIElement on) => on.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent });

        Press(Grid());
        PressOn(window.Pane.View);
        Assert.Null(card.About);
        Press(Grid()); // with Enter: no press of its own
        Assert.Equal("grid", card.About);

        PressOn(Grid()); // let go elsewhere
        Assert.Null(card.About);
        Clicks.Key(Grid());
        Assert.Equal("grid", card.About);
        Clicks.Key(Grid());
        Assert.Null(card.About);

        PressOn(Grid());
        window.Pane.PickGrid(null); // a menu's item
        Assert.Equal("grid", card.About);
        window.Close();
        window.Pane.Leave();
    });

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Click(ToggleButton box)
    {
        box.IsChecked = box is RadioButton || box.IsChecked != true;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static string Name(DependencyObject element) => System.Windows.Automation.AutomationProperties.GetName(element);

    private static CheckBox Box(DependencyObject from, string name) => All<CheckBox>(from).Single(c => Name(c) == name);

    private static Button Button(DependencyObject from, string content) => All<Button>(from).Single(b => Equals(b.Content, content));

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    /// <summary>Fights by name; null is a file that can't be read.</summary>
    private sealed class Store : Dictionary<string, SavedFight?>, IFightStore
    {
        public string Folder => "";

        public IReadOnlyList<string> List() => [.. Keys.OrderDescending(StringComparer.Ordinal)];

        public SavedFight? Load(string name) => this[name];

        public SavedFight? LoadLast() => List().Select(Load).FirstOrDefault(f => f is not null);

        public void Save(SavedFight fight) => throw new NotSupportedException();

        public void Keep(string name) => this[name] = this[name]! with { Temporary = false };

        public void SetIgnoredBursts(string name, IReadOnlyList<double>? starts) => this[name] = this[name]! with { IgnoredBursts = starts };

        public void SetBoss(string name, string? boss) => this[name] = this[name]! with { Boss = boss };

        public void SetRecording(string name, string? path, double? start) => this[name] = this[name]! with { Recording = path, RecordingStart = start };
    }
}
