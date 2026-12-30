using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The panel with the fight's statistics, which follows the fight that is shown.</summary>
internal sealed partial class FightGraphPane
{
    /// <summary>With less than this left for the graph, the panel opens in a window of its own.</summary>
    private const double LeastGraph = 480;

    private readonly StatsPanel _statsPanel;
    private readonly DockPanel _under = new();
    private StatsWindow? _statsWindow;
    private Rect? _statsAt;
    private (FightGraph Of, StatChoices Choices, FightStats Whole, FightStats Stats)? _stats;
    private Span? _section, _part;

    /// <summary>The panel while it is open, wherever it is.</summary>
    internal StatsPanel? StatsShown => IsStatsOpen ? _statsPanel : null;

    /// <summary>The window the panel is in, if it has one of its own now.</summary>
    internal StatsWindow? StatsWindow => _statsWindow;

    /// <summary>The section of the fight the stats are of; null for all of it.</summary>
    internal Span? Section => _section;

    /// <summary>The part of the fight that is marked on the graph and in the panel.</summary>
    internal Span? Part => _part;

    private bool IsStatsOpen => _statsWindow is not null || _statsPanel.Visibility == Visibility.Visible;

    private StatsPanel MakeStats()
    {
        var panel = new StatsPanel(_looks) { Width = StatsPanel.Widest, Visibility = Visibility.Collapsed };
        panel.PartWanted += PickPart;
        panel.SectionWanted += PickSection;
        panel.WatchWanted += Watch;
        panel.CloseWanted += () => ShowStats(false);
        panel.MoveWanted += MoveStats;
        panel.ChoicesChanged += choices =>
        {
            _options.Stats[RowsOf] = choices;
            _save(_options);
            FillStats();
        };
        View.Clicked += at =>
        {
            if (IsStatsOpen && _graph!.Bursts.Where(b => b.Time.Contains(at)).Select(b => (Span?)b.Time).LastOrDefault() is { } burst)
            {
                PickPart(burst == _part ? null : burst);
            }
        };
        SizeChanged += (_, _) => FitStats();
        return panel;
    }

    /// <summary>Shows the stats of a section of the fight alone, opening the panel if need be; null for the whole fight.</summary>
    internal void PickSection(Span? section)
    {
        _selectButton.IsChecked = View.Selecting = false;
        View.Section = _section = section;
        if (section is not null)
        {
            _part = FightStats.PartsOf(_graph!).Where(p => p.Time == section).Select(p => (Span?)p.Time).FirstOrDefault();
        }
        if (section is not null && !IsStatsOpen)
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
        if (part is not null && _section is not null && _section != part)
        {
            View.Section = _section = null; // another part than the one that was looked at alone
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
        if (_section is not null)
        {
            View.Section = _section = null; // nothing would say why the rest is dimmed
        }
    }

    private void MoveStats()
    {
        var apart = _statsWindow is null;
        _options.StatsInWindow = apart;
        _save(_options);
        var (part, section) = (_part, _section);
        ShowStats(false);
        (_part, _section, View.Section) = (part, section, section);
        OpenStats(apart);
    }

    private void OpenStats(bool apart)
    {
        StatsParts.Press(_statsButton, true);
        if (apart)
        {
            OpenStatsWindow();
        }
        _statsPanel.Visibility = Visibility.Visible;
        FitStats();
        FillStats();
    }

    private void OpenStatsWindow()
    {
        _under.Children.Remove(_statsPanel);
        _statsPanel.Alone = true;
        var window = _statsWindow = new StatsWindow(_statsPanel);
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
    private void FitStats() =>
        _statsPanel.Width = _statsWindow is not null ? double.NaN : ActualWidth > 0 ? Math.Clamp(ActualWidth - LeastGraph, StatsPanel.Narrowest, StatsPanel.Widest) : StatsPanel.Widest;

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
        var choices = _options.Stats.GetValueOrDefault(RowsOf) ?? GuessChoices(fight);
        if (_stats is not { } known || known.Of != _graph || known.Choices != choices)
        {
            var whole = FightStats.Of(_graph, choices);
            known = (_graph, choices, whole, whole);
        }
        if (known.Stats.Section != _section)
        {
            known.Stats = _section is null ? known.Whole : FightStats.Of(_graph, choices, _section);
        }
        _stats = known;
        if (_part is { } part && !known.Whole.Parts.Any(p => p.Time == part))
        {
            _part = null; // something else counts as a burst now
        }
        _statsPanel.Show(new StatsPage(fight, known.Whole, known.Stats, choices, _graph.SkillIds, [.. _graph.Bars.Select(b => b.Id).OfType<string>()], Colors, _part));
        if (View.Marked != _part)
        {
            View.Marked = _part;
        }
        if (_statsWindow is { } window)
        {
            window.Title = $"Stats: {StatsText.Kind(fight)}, {StatsText.Date(fight)}";
        }
    }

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

        bool Called(string id, string word) => _looks.Name(id, fight).Split(' ', '-', '(', ')').Contains(word, StringComparer.OrdinalIgnoreCase);
    }
}
