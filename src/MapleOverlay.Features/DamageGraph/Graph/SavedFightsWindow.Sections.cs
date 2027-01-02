using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MapleOverlay.Features.DamageGraph.Graph;

// What the listed fights are under: days, characters or bosses. The latter two are in the left column too.
internal sealed partial class SavedFightsWindow
{
    private readonly List<Section> _open = []; // the characters in the left column whose bosses show
    private FightsBy _by;
    private (Section? Character, Section? Boss) _within; // whose fights alone are listed; none of both for all

    // Names come in the order of their newest fights, those without a name after them.
    private readonly record struct Section(int Rank, string Key);

    // The outer one first.
    private Section[] SectionsOf(FightLine line) => _by switch
    {
        FightsBy.Character => [CharacterOf(line)],
        FightsBy.Boss => [BossOf(line)],
        FightsBy.CharacterAndBoss => [CharacterOf(line), BossOf(line)],
        _ => [new(0, FightList.Day(line.Made.Date, DateTime.Today))],
    };

    private static Section CharacterOf(FightLine line) => string.IsNullOrEmpty(line.Character) ? new(1, "Character Not Known") : new(0, line.Character);

    private static Section BossOf(FightLine line) =>
        line.IsRun ? new(2, "No Boss") : string.IsNullOrEmpty(line.Boss) ? new(1, "Boss Not Named") : new(0, line.Boss);

    // "big slime" and "Big Slime" are one.
    private static bool Same(Section a, Section b) => a.Rank == b.Rank && string.Equals(a.Key, b.Key, StringComparison.CurrentCultureIgnoreCase);

    private StackPanel SectionFor(FightLine line)
    {
        var panel = _rows;
        var sections = SectionsOf(line);
        for (var i = 0; i < sections.Length; i++)
        {
            panel = SectionIn(panel, sections[i], outer: i < sections.Length - 1);
        }
        return panel;
    }

    private static StackPanel SectionIn(StackPanel parent, Section section, bool outer)
    {
        var siblings = parent.Children.OfType<StackPanel>().ToList();
        if (siblings.Find(p => Same((Section)p.Tag, section)) is { } there)
        {
            return there;
        }
        var heading = Muted(section.Key);
        heading.Margin = new Thickness(6, 0, 0, 4);
        if (outer)
        {
            (heading.FontSize, heading.FontWeight) = (14, FontWeights.SemiBold);
            heading.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text");
        }
        var panel = new StackPanel { Tag = section, Margin = new Thickness(0, 0, 0, 10), Children = { heading } };
        var before = siblings.Find(p => ((Section)p.Tag).Rank > section.Rank);
        parent.Children.Insert(before is null ? parent.Children.Count : parent.Children.IndexOf(before), panel);
        return panel;
    }

    private static bool IsWithin(FightLine? line, (Section? Character, Section? Boss) within) => line is not null
        && (within.Character is not { } character || Same(character, CharacterOf(line))) && (within.Boss is not { } boss || Same(boss, BossOf(line)));

    private void GoWithin(Section? character, Section? boss)
    {
        (_place, _within) = (null, (character, boss));
        OpenChosen();
        _picked.Clear();
        Refresh();
    }

    // The bosses of the character whose fights are listed show at once.
    private void OpenChosen()
    {
        if (_by == FightsBy.CharacterAndBoss && _within is { Character: { } character, Boss: null } && !_open.Exists(o => Same(o, character)))
        {
            _open.Add(character);
        }
    }

    // The characters, each with a drop-down of its bosses if the fights are grouped by both, or the bosses alone.
    private void ShowNames()
    {
        if (_by == FightsBy.Day)
        {
            return;
        }
        List<FightLine> lines = [.. _read.Values.Select(r => r.Line).OfType<FightLine>().OrderByDescending(l => l.Made)];
        if (!_by.HasFlag(FightsBy.Character))
        {
            _places.Children.Add(PlacesHeading("Bosses"));
            ShowBosses(lines, null);
            return;
        }
        _places.Children.Add(PlacesHeading("Characters"));
        foreach (var (character, own) in InSections(lines, CharacterOf))
        {
            var place = NamePlace("Character", character, own.Count, (character, null));
            if (!_by.HasFlag(FightsBy.Boss))
            {
                _places.Children.Add(place);
                continue;
            }
            var open = _open.Exists(o => Same(o, character));
            var arrow = new Button { Content = open ? "▾" : "▸", Width = 20, Padding = default, Margin = new Thickness(0, 0, 0, 2), ToolTip = open ? "Hide the bosses" : "Show the bosses" };
            arrow.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(arrow, $"{arrow.ToolTip} of {character.Key}");
            arrow.Click += (_, _) =>
            {
                if (_open.RemoveAll(o => Same(o, character)) == 0)
                {
                    _open.Add(character);
                }
                ShowPlaces();
            };
            DockPanel.SetDock(arrow, Dock.Left);
            _places.Children.Add(new DockPanel { Children = { arrow, place } });
            if (open)
            {
                ShowBosses(own, character);
            }
        }
    }

    private void ShowBosses(IEnumerable<FightLine> lines, Section? character)
    {
        foreach (var (boss, own) in InSections(lines, BossOf))
        {
            var place = NamePlace("Boss", boss, own.Count, (character, boss));
            if (character is not null)
            {
                place.Margin = new Thickness(24, 0, 8, 2);
            }
            _places.Children.Add(place);
        }
    }

    private Button NamePlace(string kind, Section section, int count, (Section? Character, Section? Boss) within)
    {
        var place = PlaceButton(section.Key, $"{kind} {section.Key}", count, () => GoWithin(within.Character, within.Boss));
        place.ToolTip = section.Key;
        Mark(place, SameOrNone(within.Character, _within.Character) && SameOrNone(within.Boss, _within.Boss));
        return place;

        static bool SameOrNone(Section? a, Section? b) => a is { } one && b is { } other ? Same(one, other) : a is null && b is null;
    }

    // In the same order as in the list.
    private static List<(Section Section, List<FightLine> Lines)> InSections(IEnumerable<FightLine> lines, Func<FightLine, Section> of)
    {
        List<(Section Section, List<FightLine> Lines)> found = [];
        foreach (var line in lines)
        {
            var section = of(line);
            var at = found.FindIndex(f => Same(f.Section, section));
            if (at < 0)
            {
                at = found.Count;
                found.Add((section, []));
            }
            found[at].Lines.Add(line);
        }
        return [.. found.OrderBy(f => f.Section.Rank)];
    }

    // Character and Boss are on or off each, and can both be on; Day is for neither.
    private FrameworkElement ByChoice(Action<FightsBy>? chosen)
    {
        var label = Muted("Group by");
        (label.VerticalAlignment, label.Margin) = (VerticalAlignment.Center, new Thickness(6, 0, 8, 4));
        var line = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), Children = { label } };
        var choices = new Dictionary<FightsBy, ToggleButton>();
        foreach (var by in new[] { FightsBy.Day, FightsBy.Character, FightsBy.Boss })
        {
            var choice = new ToggleButton { Content = by.ToString(), Height = 24, Margin = new Thickness(0, 0, 0, 4) };
            choice.SetResourceReference(StyleProperty, "SmallToggle");
            AutomationProperties.SetName(choice, $"Group by {by}");
            choice.Click += (_, _) => Choose(by == FightsBy.Day ? by : _by ^ by);
            line.Children.Add(choice);
            choices[by] = choice;
        }
        ShowChosen();
        DockPanel.SetDock(line, Dock.Top);
        return line;

        void Choose(FightsBy by)
        {
            var changed = by != _by;
            _by = by;
            ShowChosen(); // also after a click on Day while it is on, which would turn it off
            if (changed)
            {
                chosen?.Invoke(by);
                // What was chosen in the left column stays as far as it is still there.
                var character = by.HasFlag(FightsBy.Character) ? _within.Character : null;
                _within = (character, by.HasFlag(FightsBy.Boss) && (character is not null || !by.HasFlag(FightsBy.Character)) ? _within.Boss : null);
                OpenChosen();
                Refresh();
            }
        }

        void ShowChosen()
        {
            foreach (var (by, choice) in choices)
            {
                choice.IsChecked = by == FightsBy.Day ? _by == by : _by.HasFlag(by);
            }
        }
    }
}
