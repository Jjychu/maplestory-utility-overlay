using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The window with the fight's statistics, which follows the fight that is shown.</summary>
internal sealed partial class FightGraphPane
{
    private StatsWindow? _statsWindow;
    private (FightGraph Of, StatChoices Choices, Span? Section, FightStats Stats)? _stats;
    private Span? _section;

    internal StatsWindow? StatsShown => _statsWindow;

    /// <summary>The part of the fight the stats are of; null for all of it.</summary>
    internal Span? Section => _section;

    /// <summary>Shows the stats of a section of the fight alone, opening their window if need be; null for the whole fight.</summary>
    internal void PickSection(Span? section)
    {
        _selectButton.IsChecked = View.Selecting = false;
        View.Section = _section = section;
        FillStats();
        if (section is not null && _statsWindow is null)
        {
            ShowStats(true);
        }
    }

    internal void ShowStats(bool open)
    {
        if (!open)
        {
            _statsWindow?.Close();
            return;
        }
        if (_statsWindow is not null)
        {
            _statsWindow.Activate();
            return;
        }
        var window = _statsWindow = new StatsWindow(_looks);
        window.Pointed += time =>
        {
            View.Marked = time;
            if (time is { } stretch)
            {
                Recording.GoTo(stretch.From);
            }
        };
        window.ChoicesChanged += choices =>
        {
            _options.Stats[RowsOf] = choices;
            _save(_options);
            FillStats();
        };
        window.SectionChosen += PickSection;
        window.BossNamed += boss => Keep(_browser.Name!, "name the boss", () => _browser.Store.SetBoss(_browser.Name!, boss));
        window.Closed += (_, _) =>
        {
            _statsWindow = null;
            View.Marked = null;
        };
        FillStats();
        if (IsVisible && System.Windows.Window.GetWindow(this) is { } own)
        {
            window.Owner = own; // closes with the graph
            window.Show();
        }
    }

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
        if (_statsWindow is not { } window || _graph is null || _browser.Current is not { } fight)
        {
            return;
        }
        var choices = _options.Stats.GetValueOrDefault(RowsOf) ?? GuessChoices(fight);
        if (_stats is not { } known || known.Of != _graph || known.Choices != choices || known.Section != _section)
        {
            _stats = known = (_graph, choices, _section, FightStats.Of(_graph, choices, _section));
        }
        window.Show(new StatsPage(fight, CharacterOf(fight), known.Stats, choices, _graph.SkillIds, [.. _graph.Bars.Select(b => b.Id).OfType<string>()], Colors, _options.BossNames));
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
