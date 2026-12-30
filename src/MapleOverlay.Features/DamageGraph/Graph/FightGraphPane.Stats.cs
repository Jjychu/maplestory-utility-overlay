using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The panel with the fight's statistics, which follows the fight that is shown.</summary>
internal sealed partial class FightGraphPane
{
    /// <summary>With less than this left for the graph, the panel opens in a window of its own, or moves to one.</summary>
    private const double LeastGraph = 480;

    private readonly StatsPanel _statsPanel;
    private readonly DockPanel _under = new();
    private StatsWindow? _statsWindow;
    private Rect? _statsAt;
    private (FightGraph Of, StatChoices Choices, FightStats Whole, FightStats Stats)? _stats;
    private IReadOnlyList<Span> _sections = [];
    private Span? _part;

    /// <summary>The panel while it is open, wherever it is.</summary>
    internal StatsPanel? StatsShown => IsStatsOpen ? _statsPanel : null;

    /// <summary>The window the panel is in, if it has one of its own now.</summary>
    internal StatsWindow? StatsWindow => _statsWindow;

    /// <summary>The sections of the fight the stats are of, in the order of time; none for all of it.</summary>
    internal IReadOnlyList<Span> Sections => _sections;

    /// <summary>The section, if it is just one.</summary>
    internal Span? Section => _sections is [var only] ? only : null;

    /// <summary>The part of the fight that is marked on the graph and in the panel.</summary>
    internal Span? Part => _part;

    private bool IsStatsOpen => _statsWindow is not null || _statsPanel.Visibility == Visibility.Visible;

    private StatsPanel MakeStats()
    {
        var panel = new StatsPanel(_looks) { Width = StatsPanel.Widest, Visibility = Visibility.Collapsed, BurstChoice = () => MakeBurstChoice() };
        panel.PartWanted += PickPart;
        panel.SectionsWanted += sections =>
        {
            var added = sections.Except(_sections).ToList();
            PickSections(sections);
            if (added is [var one])
            {
                Recording.GoTo(one.From);
            }
        };
        panel.WatchWanted += Watch;
        panel.CloseWanted += () => ShowStats(false);
        panel.MoveWanted += () =>
        {
            var apart = _statsWindow is null;
            _options.StatsInWindow = apart;
            _save(_options);
            MoveStats(apart);
        };
        panel.ChoicesChanged += choices =>
        {
            _options.Stats[RowsOf] = choices;
            _save(_options);
            Redraw(); // the graph names the bursts with Origin
        };
        panel.BuffPicked += buff =>
        {
            _options.StatsBuffs[RowsOf] = buff;
            _save(_options);
        };
        View.Clicked += at =>
        {
            if (IsStatsOpen && _graph!.Bursts.Where(b => b.Time.Contains(at)).Select(b => (Span?)b.Time).LastOrDefault() is { } burst)
            {
                if (_statsWindow is not null)
                {
                    _statsPanel.Toggle(burst); // as a click on it there
                }
                else
                {
                    PickPart(burst == _part ? null : burst);
                }
            }
        };
        SizeChanged += (_, _) =>
        {
            FitStats();
            if (IsSqueezed)
            {
                // Not while the window is being laid out.
                Dispatcher.BeginInvoke(() =>
                {
                    if (IsSqueezed)
                    {
                        MoveStats(apart: true, byItself: true);
                    }
                });
            }
        };
        return panel;
    }

    /// <summary>Shows the stats of a section of the fight alone, opening the panel if need be; null for the whole fight.</summary>
    internal void PickSection(Span? section) => PickSections(section is { } one ? [one] : []);

    /// <summary>The same for several sections taken together, in the order of time; none for the whole fight.</summary>
    internal void PickSections(IReadOnlyList<Span> sections)
    {
        _selectButton.IsChecked = View.Selecting = false;
        View.Sections = _sections = sections;
        if (sections.Count > 0 || _statsWindow is not null)
        {
            _part = Section is { } section ? FightStats.PartsOf(_graph!).Where(p => p.Time == section).Select(p => (Span?)p.Time).FirstOrDefault() : null;
        }
        if (sections.Count > 0 && !IsStatsOpen)
        {
            ShowStats(true);
        }
        else
        {
            FillStats();
        }
    }

    /// <summary>Marks a part of the fight on the graph and in the panel and goes to it in an open recording; null for none.</summary>
    internal void PickPart(Span? part)
    {
        _part = part;
        if (part is not null && _sections.Count > 0 && Section != part)
        {
            View.Sections = _sections = []; // another part than the one that was looked at alone
            FillStats();
        }
        else
        {
            _statsPanel.Pick(part);
            View.Marked = part;
        }
        if (part is { } stretch)
        {
            Recording.GoTo(stretch.From);
        }
    }

    /// <summary>Opens the panel beside the graph, or in its own window as the player chose or if there isn't room; or closes it.</summary>
    internal void ShowStats(bool open)
    {
        if (!open)
        {
            _statsPanel.Visibility = Visibility.Collapsed;
            _statsWindow?.Close();
            StatsClosed();
        }
        else if (IsStatsOpen)
        {
            _statsWindow?.Activate();
        }
        else
        {
            OpenStats(_options.StatsInWindow || (ActualWidth > 0 && ActualWidth < StatsPanel.Widest + LeastGraph));
        }
    }

    // Also when its window was closed.
    private void StatsClosed()
    {
        StatsParts.Press(_statsButton, false);
        (_part, View.Marked) = (null, null);
        if (_sections.Count > 0)
        {
            View.Sections = _sections = []; // nothing would say why the rest is dimmed
        }
    }

    /// <param name="byItself">For want of room, not because the player asked: what they do goes on in the graph's window.</param>
    private void MoveStats(bool apart, bool byItself = false)
    {
        var (part, sections) = (_part, _sections);
        if (apart && sections.Count == 0 && part is { } marked)
        {
            sections = [marked]; // what is picked in the window is what its numbers are of
        }
        ShowStats(false);
        (_part, _sections, View.Sections) = (part, sections, sections);
        OpenStats(apart, activate: !byItself);
    }

    private void OpenStats(bool apart, bool activate = true)
    {
        StatsParts.Press(_statsButton, true);
        if (apart)
        {
            OpenStatsWindow(activate);
        }
        _statsPanel.Visibility = Visibility.Visible;
        FitStats();
        FillStats();
    }

    private void OpenStatsWindow(bool activate)
    {
        _under.Children.Remove(_statsPanel);
        _statsPanel.Alone = true;
        var window = _statsWindow = new StatsWindow(_statsPanel) { ShowActivated = activate };
        window.Closing += (_, _) => _statsAt = window.IsLoaded ? window.RestoreBounds : _statsAt;
        window.Closed += (_, _) =>
        {
            window.Content = null;
            _statsWindow = null;
            _statsPanel.Alone = false;
            _statsPanel.Visibility = Visibility.Collapsed;
            _under.Children.Insert(0, _statsPanel); // before the graph, which has what is left
            StatsClosed();
        };
        if (!IsVisible || Window.GetWindow(this) is not { } own)
        {
            return;
        }
        window.Owner = own; // stays over the graph and closes with it
        window.PlaceBeside(own);
        if (_statsAt is { IsEmpty: false } at)
        {
            (window.Left, window.Top, window.Width, window.Height) = (at.Left, at.Top, at.Width, at.Height);
        }
        window.Show();
    }

    // Beside the graph the panel gives way as far as it can; its own window sets its width.
    private void FitStats()
    {
        _statsPanel.CanPutBack = HasRoomBeside;
        _statsPanel.Width = _statsWindow is not null ? double.NaN : ActualWidth > 0 ? Math.Clamp(ActualWidth - LeastGraph, StatsPanel.Narrowest, StatsPanel.Widest) : StatsPanel.Widest;
    }

    // At its narrowest it leaves the graph enough. Not laid out yet: nothing says it doesn't.
    private bool HasRoomBeside => ActualWidth <= 0 || ActualWidth >= StatsPanel.Narrowest + LeastGraph;

    private bool IsSqueezed => IsStatsOpen && _statsWindow is null && !HasRoomBeside;

    // Changes a saved fight; the graphs and lists that show it read it again.
    private bool Keep(string name, string what, Action change)
    {
        try
        {
            change();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't {what}: {ex.Message}");
            return false;
        }
        _edited(name);
        return true;
    }

    private void FillStats()
    {
        if (!IsStatsOpen || _graph is null || _browser.Current is not { } fight)
        {
            return;
        }
        var choices = ChoicesOf(fight);
        if (_stats is not { } known || known.Of != _graph || known.Choices != choices)
        {
            var whole = FightStats.Of(_graph, choices);
            known = (_graph, choices, whole, whole);
        }
        if (!known.Stats.Sections.SequenceEqual(_sections))
        {
            known.Stats = _sections.Count == 0 ? known.Whole : FightStats.Of(_graph, choices, _sections);
        }
        _stats = known;
        _statsPanel.Show(new StatsPage(fight, known.Whole, known.Stats, choices, _graph.SkillIds, [.. _graph.Icons.Select(b => b.Id).OfType<string>()], Colors, _part, _options.StatsBuffs.GetValueOrDefault(RowsOf)));
        if (View.Marked != _part)
        {
            View.Marked = _part;
        }
        if (_statsWindow is { } window)
        {
            window.Title = $"Stats: {StatsText.Kind(fight)}, {StatsText.Date(fight)}";
        }
    }

    // Something else counts as a burst now: what is picked is still the same burst, at its new times, or gone with it. A
    // stretch that was dragged over the chart stays.
    private void FollowParts(IReadOnlyList<(BurstKind? Kind, int Number, Span Time)> before)
    {
        if (before.Count == 0)
        {
            return;
        }
        var now = FightStats.PartsOf(_graph!);
        _part = _part is { } part ? Moved(part) : null;
        View.Sections = _sections = [.. _sections.Select(Moved).OfType<Span>().OrderBy(s => s.From)];

        Span? Moved(Span time)
        {
            var was = before.FirstOrDefault(p => p.Time == time);
            return was.Time != time ? time : now.Where(p => p.Kind == was.Kind && p.Number == was.Number).Select(p => (Span?)p.Time).FirstOrDefault();
        }
    }

    private StatChoices ChoicesOf(SavedFight fight) => _options.Stats.GetValueOrDefault(RowsOf) ?? GuessChoices(fight);

    // Until the player chooses: the ones that are called so. Kept as long as the fight is shown, so that nothing is worked out twice.
    private StatChoices GuessChoices(SavedFight fight)
    {
        if (_stats is { } known && known.Of == _graph && !_options.Stats.ContainsKey(RowsOf) && known.Choices is { } guessed && !_options.Stats.ContainsValue(guessed))
        {
            return guessed;
        }
        var buffs = _graph!.Bars.Select(b => b.Id).OfType<string>();
        return new StatChoices
        {
            Origin = _graph.SkillIds.FirstOrDefault(id => Called(id, "origin")),
            Ror = buffs.Concat(_graph.SkillIds).FirstOrDefault(id => Called(id, "ror") || Called(id, "restraint")),
        };

        bool Called(string id, string word) => _looks.Name(id, fight).Split(' ', '-', '(', ')').Select(w => w.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9')).Contains(word, StringComparer.OrdinalIgnoreCase); // also "RoR4"
    }
}
