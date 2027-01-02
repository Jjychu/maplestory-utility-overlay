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
    private (FightGraph Of, StatChoices Choices, FightStats Whole, FightStats Scope, FightStats Stats, PartKinds Kinds, Counting Counting)? _stats;
    private PartKinds _kinds = PartKinds.All;
    private IReadOnlyList<Span> _sections = [];

    /// <summary>The panel while it is open, wherever it is.</summary>
    internal StatsPanel? StatsShown => IsStatsOpen ? _statsPanel : null;

    /// <summary>The window the panel is in, if it has one of its own now.</summary>
    internal StatsWindow? StatsWindow => _statsWindow;

    /// <summary>The sections of the fight the stats are of, in the order of time; none for all of it.</summary>
    internal IReadOnlyList<Span> Sections => _sections;

    /// <summary>The section, if it is just one.</summary>
    internal Span? Section => _sections is [var only] ? only : null;

    private bool IsStatsOpen => _statsWindow is not null || _statsPanel.Visibility == Visibility.Visible;

    private StatsPanel MakeStats()
    {
        var panel = new StatsPanel(_looks) { Width = StatsPanel.Widest, Visibility = Visibility.Collapsed, BurstChoice = () => MakeBurstChoice(), BesideCard = _card };
        panel.SectionWanted += LookAt;
        panel.KindsWanted += kinds =>
        {
            _kinds = kinds;
            FillStats();
        };
        panel.LeaveOutWanted += leave =>
        {
            _options.StatsLeaveOut = leave;
            _save(_options);
            FillStats();
        };
        panel.FirstWanted += (on, origin, first) =>
        {
            (_options.StatsFirst, _options.StatsOriginSeconds, _options.StatsSeconds) = (on, origin, first);
            _save(_options);
            FillStats();
        };
        panel.WatchWanted += Watch;
        panel.IgnoreWanted += IgnoreBurst;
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
            _options.Stats[RowsOf] = ToKeep(choices);
            _save(_options);
            Redraw(); // the graph names the bursts with Origin
        };
        panel.Folded += (section, folded) =>
        {
            _options.StatsFolded.Remove(section);
            if (folded)
            {
                _options.StatsFolded.Add(section);
            }
            _save(_options);
        };
        panel.BuffPicked += buff =>
        {
            _options.StatsBuffs[RowsOf] = buff;
            _save(_options);
        };
        panel.SkillsPicked += view =>
        {
            _options.StatsSkills = view;
            _save(_options);
        };
        View.Clicked += at =>
        {
            if (IsStatsOpen && _graph!.Bursts.Where(b => b.Time.Contains(at)).Select(b => (Span?)b.Time).LastOrDefault() is { } burst)
            {
                LookAt(burst == Section ? null : burst); // as a click on it in the stats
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
    internal void PickSection(Span? section)
    {
        _selectButton.IsChecked = View.Selecting = false;
        View.Sections = _sections = section is { } one ? [one] : [];
        if (section is not null && !IsStatsOpen)
        {
            ShowStats(true);
        }
        else
        {
            FillStats();
        }
    }

    // Also in an open recording.
    private void LookAt(Span? section)
    {
        PickSection(section);
        if (section is { } stretch)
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
        _statsPanel.CloseSettings();
        (View.Counted, _kinds) = (null, PartKinds.All);
        if (_sections.Count > 0)
        {
            View.Sections = _sections = []; // nothing would say why the rest is dimmed
        }
    }

    /// <param name="byItself">For want of room, not because the player asked: what they do goes on in the graph's window.</param>
    private void MoveStats(bool apart, bool byItself = false)
    {
        var (sections, kinds) = (_sections, _kinds);
        ShowStats(false);
        (_sections, View.Sections, _kinds) = (sections, sections, kinds);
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
        var (choices, counting) = (ChoicesOf(fight), _options.Counting);
        if (_stats is not { } known || known.Of != _graph || known.Choices != choices || known.Counting != counting)
        {
            var whole = FightStats.Of(_graph, choices, counting: counting);
            known = (_graph, choices, whole, whole, whole, PartKinds.All, counting);
        }
        var isNew = !known.Scope.Sections.SequenceEqual(_sections);
        if (isNew)
        {
            known.Scope = _sections.Count == 0 ? known.Whole : FightStats.Of(_graph, choices, _sections, counting: counting);
        }
        if (isNew || known.Kinds != _kinds)
        {
            known.Kinds = _kinds;
            var there = PartKind.In(known.Scope);
            known.Stats = (there & ~_kinds) == 0 ? known.Scope
                : (there & _kinds) == 0 ? FightStats.Nothing
                : FightStats.Of(_graph, choices, PartKind.Times(known.Scope, _kinds), known.Scope.Damage, counting);
        }
        _stats = known;
        View.Counted = ReferenceEquals(known.Stats, known.Scope) ? null : known.Stats.Sections;
        _statsPanel.Show(new StatsPage(fight, known.Whole, known.Stats, choices, _graph.SkillIds, [.. _graph.Icons.Select(b => b.Id).OfType<string>()], Colors, _options.StatsBuffs.GetValueOrDefault(RowsOf)) { Within = known.Scope, Kinds = _kinds, Counting = counting, First = _options.StatsFirst, Skills = _options.StatsSkills, Folded = _options.StatsFolded });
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
        View.Sections = _sections = [.. _sections.Select(Moved).OfType<Span>().OrderBy(s => s.From)];

        Span? Moved(Span time)
        {
            var was = before.FirstOrDefault(p => p.Time == time);
            return was.Time != time ? time : now.Where(p => p.Kind == was.Kind && p.Number == was.Number).Select(p => (Span?)p.Time).FirstOrDefault();
        }
    }

    private StatChoices ChoicesOf(SavedFight fight) => _options.Stats.GetValueOrDefault(RowsOf) is { } chosen ? InFight(chosen, fight) : GuessChoices(fight);

    private (StatChoices Chosen, FightGraph Of, StatChoices Used)? _used;

    // A fight read from a video can have the same skills under other ids than those chosen for play: then the ones called so.
    private StatChoices InFight(StatChoices chosen, SavedFight fight)
    {
        if (_used is { } known && known.Chosen == chosen && known.Of == _graph)
        {
            return known.Used; // the same one each time, so that nothing is worked out twice
        }
        var guess = Guess(fight);
        var there = _graph!.Bars.Select(b => b.Id).Concat(_graph.SkillIds).OfType<string>().ToHashSet(StringComparer.Ordinal);
        string? Or(string? id, string? called) => id is null || called is null || there.Contains(id) ? id : called;
        var (origin, ror) = (Or(chosen.Origin, guess.Origin), Or(chosen.Ror, guess.Ror));
        var used = (origin, ror) == (chosen.Origin, chosen.Ror) ? chosen
            : new StatChoices { Origin = origin, OriginBefore = chosen.OriginBefore, Ror = ror, RorSeconds = chosen.RorSeconds };
        _used = (chosen, _graph, used);
        return used;
    }

    // What only stands in for the chosen one in this fight is not chosen by changing something else.
    private StatChoices ToKeep(StatChoices changed)
    {
        if (_options.Stats.GetValueOrDefault(RowsOf) is { } chosen && _used is { } known && known.Chosen == chosen && known.Of == _graph)
        {
            changed.Origin = changed.Origin == known.Used.Origin ? chosen.Origin : changed.Origin;
            changed.Ror = changed.Ror == known.Used.Ror ? chosen.Ror : changed.Ror;
        }
        return changed;
    }

    // Until the player chooses: the ones that are called so. Kept as long as the fight is shown, so that nothing is worked out twice.
    private StatChoices GuessChoices(SavedFight fight)
    {
        if (_stats is { } known && known.Of == _graph && !_options.Stats.ContainsKey(RowsOf) && known.Choices is { } guessed && !_options.Stats.ContainsValue(guessed))
        {
            return guessed;
        }
        return Guess(fight);
    }

    private StatChoices Guess(SavedFight fight)
    {
        var buffs = _graph!.Bars.Select(b => b.Id).OfType<string>();
        return new StatChoices
        {
            Origin = _graph.SkillIds.FirstOrDefault(id => Called(id, "origin")),
            Ror = buffs.Concat(_graph.SkillIds).FirstOrDefault(id => OzRing.Restraint.Says(_looks.Name(id, fight))),
        };

        bool Called(string id, string word) => RecordedBuff.HasWord(_looks.Name(id, fight), word);
    }
}
