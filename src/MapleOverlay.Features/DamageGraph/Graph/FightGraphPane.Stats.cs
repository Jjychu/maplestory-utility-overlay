using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The window with the fight's statistics, which follows the fight that is shown.</summary>
internal sealed partial class FightGraphPane
{
    private StatsWindow? _statsWindow;
    private (FightGraph Of, StatChoices Choices, FightStats Stats)? _stats;
    private Comparison? _comparison;
    private CancellationTokenSource? _comparing;

    internal StatsWindow? StatsShown => _statsWindow;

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
        window.Pointed += time => View.Marked = time;
        window.ChoicesChanged += choices =>
        {
            _options.Stats[RowsOf] = choices;
            _save(_options);
            FillStats(compare: false);
        };
        window.BossNamed += boss => Keep(_browser.Name!, "name the boss", () => _browser.Store.SetBoss(_browser.Name!, boss));
        window.Closed += (_, _) =>
        {
            _statsWindow = null;
            _comparing?.Cancel();
            View.Marked = null;
        };
        FillStats(compare: true);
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

    /// <param name="compare">Also looks at the other fights anew.</param>
    private void FillStats(bool compare)
    {
        if (_statsWindow is not { } window || _graph is null || _browser.Current is not { } fight)
        {
            return;
        }
        var choices = _options.Stats.GetValueOrDefault(RowsOf) ?? GuessChoices(fight);
        if (_stats is not { } known || known.Of != _graph || known.Choices != choices)
        {
            _stats = known = (_graph, choices, FightStats.Of(_graph, choices));
        }
        window.Show(new StatsPage(fight, CharacterOf(fight), known.Stats, choices, _graph.SkillIds, [.. _graph.Bars.Select(b => b.Id).OfType<string>()], Colors, _options.BossNames));
        if (!compare)
        {
            window.ShowComparison(_comparison);
            return;
        }
        _comparing?.Cancel();
        var stop = _comparing = new CancellationTokenSource();
        _comparison = null;
        window.ShowComparison(null);
        Compare(_browser.Name!, stop);
    }

    // Reads the other fights, which can take a moment, without holding up the window.
    private async void Compare(string name, CancellationTokenSource stop)
    {
        var (store, figures) = (_browser.Store, _browser.Figures);
        var (rules, active) = (new Dictionary<string, BurstRules>(_options.Bursts), _character); // as they are now
        try
        {
            var found = await Task.Run(() => PastFights.Compare(store, name, figures, stop.Token, who => rules.GetValueOrDefault(who ?? active) ?? BurstRules.Usual), stop.Token);
            if (!stop.IsCancellationRequested)
            {
                _comparison = found;
                _statsWindow?.ShowComparison(found);
            }
        }
        catch (OperationCanceledException)
        {
            // Another fight is shown by now, or the window was closed.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.TraceWarning($"Couldn't compare the fights: {ex.Message}");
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
