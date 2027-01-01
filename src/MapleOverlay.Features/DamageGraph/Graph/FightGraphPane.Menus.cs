using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The right-click menus: on a line's button, on a row and what is in it, and on the chart.</summary>
internal sealed partial class FightGraphPane
{
    /// <summary>Where a row goes that is put on the chart from the menu: low, where it covers the least.</summary>
    private const double OnChartAt = 0.85;

    /// <summary>The menu for a point of the graph.</summary>
    internal IReadOnlyList<Control> MenuAt(Point at)
    {
        var (row, key, seconds) = View.Find(at);
        if (row is not null)
        {
            return [.. key is null ? [] : ItemMenu(key), .. _options.Locked ? [] : RowMenu(row.Row), new Separator(), .. LockAndReset()];
        }
        var menu = new List<Control>();
        if (seconds is { } moment && _graph!.Bursts.Where(b => b.Time.Contains(moment)).Select(b => (BurstWindow?)b).FirstOrDefault() is { } burst)
        {
            var shade = _graph.KeyOf(burst.Kind, burst.Time);
            var name = GraphText.Name(burst.Kind);
            menu.Add(Item($"Zoom to This {name}", () => Look(View.Packed(burst.Time.From) - 2, View.Packed(burst.Time.To) - View.Packed(burst.Time.From) + 4)));
            var ignored = _graph.IsIgnored(burst);
            menu.Add(Item(ignored ? $"Count This {name} in Stats Again" : $"Ignore This {name} in Stats", () => IgnoreBurst(burst.Time.From, !ignored)));
            menu.Add(Item($"Colour and Opacity of \"{(shade == GraphKeys.Origin ? GraphText.Origin : name)}\"", () => PickColor(shade)));
        }
        if (menu.Count > 0)
        {
            menu.Add(Item("What Counts as a Burst", () => PickBursts(null)));
        }
        if (seconds is { } quiet && _graph!.NoDamage.Where(s => s.Contains(quiet)).Select(s => (Span?)s).FirstOrDefault() is { } still)
        {
            menu.Add(Item("Mark as a Transition", () => ChangeTransitions(_graph.Marking(still))));
        }
        if (seconds is { } marked && _graph!.Fight.MarkedTransitions?.Any(m => marked >= m.From && marked <= m.To) == true)
        {
            menu.Add(Item("Not a Transition", () => ChangeTransitions(_graph.Unmarking(marked))));
        }
        if (seconds is { } inside && FightStats.PartsOf(_graph!).Where(p => p.Time.Contains(inside)).Select(p => ((BurstKind? Kind, int Number, Span Time)?)p).LastOrDefault() is { } part)
        {
            menu.Add(Item(part.Kind is { } kind ? $"Stats of This {GraphText.Name(kind)} Only" : "Stats of This Part Outside Bursts Only", () => PickSection(part.Time)));
        }
        if (_sections.Count > 0)
        {
            menu.Add(Item("Stats of the Whole Fight", () => PickSection(null)));
        }
        if (seconds is { } watched && _browser.Current?.Recording is not null)
        {
            menu.Add(Item($"Watch from {GraphText.Time(_graph!.Clock(watched))}", () => Watch(watched)));
        }
        if (View.MaxFrom > 0)
        {
            menu.Add(Item("Show the Whole Fight", () => Look(0, double.MaxValue)));
        }
        if (menu.Count > 0)
        {
            menu.Add(new Separator());
        }
        menu.Add(Shown(GraphKeys.Damage, "Damage per Second"));
        menu.Add(Item("How DPS Is Counted", () => PickDps(null)));
        menu.Add(Shown(GraphKeys.Total, "Total Damage"));
        if (!_graph!.Hp.IsEmpty)
        {
            menu.Add(Shown(GraphKeys.BossHp, "Boss HP"));
            menu.Add(Checked("Boss HP in Its Own Graph", _options.SeparateBossHp, v => _options.SeparateBossHp = v));
            if (_graph.Phases.Count > 1 || _graph.Fight.JoinedPhases is not null || _graph.Fight.DeletedPhases is not null)
            {
                menu.Add(Item("Phases", () => PickPhases(null)));
                if (_graph.Hp.Transitions.Count > 0)
                {
                    menu.Add(Checked("Fold Transitions", _options.FoldTransitions, v => _options.FoldTransitions = v));
                }
            }
        }
        var hidden = _graph.SkillIds.Select(GraphKeys.Skill).Concat(_graph.Bars.Select(b => GraphKeys.Buff(b.Id))).Where(k => !_options.IsUnused(k) && !_graph.Shows(_options, GraphKeys.InRow(k))).ToList();
        if (hidden.Count > 0)
        {
            var again = new MenuItem { Header = "Show Again" };
            foreach (var gone in hidden)
            {
                again.Items.Add(Item(_looks.Name(GraphKeys.IdOf(gone), _graph.Fight), () =>
                {
                    _graph.Switch(_options, GraphKeys.InRow(gone), true);
                    Changed();
                }));
            }
            menu.Add(again);
        }
        menu.AddRange([new Separator(), GridMenu(), Checked("Row Lines", _options.RowLines, v => _options.RowLines = v), Item("Show and Colours", () => ShowOptions(true)), .. LockAndReset()]);
        return menu;
    }

    private IEnumerable<Control> LockAndReset()
    {
        yield return Checked("Lock the Rows", _options.Locked, v => _options.Locked = v);
        if (!_options.Locked)
        {
            yield return Item("Reset All Rows", ResetRows);
            if (_options.ChartHeight > 0 || _options.NamesWidth != FightGraphView.RightAtFirst)
            {
                yield return Item("Reset the Chart's Size", () =>
                {
                    View.ResetSize();
                    Changed();
                });
            }
        }
    }

    private static GridLines[] GridChoices => [GridLines.None, GridLines.Few, GridLines.Some, GridLines.Many];

    private MenuItem GridMenu()
    {
        var menu = new MenuItem { Header = "Grid Lines" };
        foreach (var grid in GridChoices)
        {
            menu.Items.Add(Checked(grid.ToString(), _options.Grid == grid, _ => _options.Grid = grid));
        }
        return menu;
    }

    /// <summary>The menu for a button over the chart.</summary>
    internal IReadOnlyList<Control> MenuFor(string key)
    {
        var flip = key switch
        {
            GraphKeys.Damage => Checked("Flip", _options.FlipDamage, v => _options.FlipDamage = v),
            GraphKeys.Total => Checked("Flip", _options.FlipTotal, v => _options.FlipTotal = v),
            _ => Checked("Flip", _options.FlipBossHp, v => _options.FlipBossHp = v),
        };
        return [ShowOrHide(key), flip, .. key == GraphKeys.Damage ? [Checked("Fill", _options.FillDamage, v => _options.FillDamage = v), Item("How DPS Is Counted", () => PickDps(null))] : Array.Empty<Control>(), Item("Colour and Opacity", () => PickColor(key))];
    }

    // One skill, buff or the bind.
    private IEnumerable<Control> ItemMenu(string key)
    {
        var name = _looks.Name(GraphKeys.IdOf(key), _graph!.Fight);
        yield return GraphKeys.IsSkill(key) ? ShowOrHide(key, name) : new MenuItem
        {
            Header = ShowPanel.RowAndShade(_options, key, name, new TextBlock { Text = name, Margin = new Thickness(0, 0, 16, 0) }, () => Changed()),
            StaysOpenOnClick = true,
        };
        yield return Item($"Colour and Opacity of \"{name}\"", () => PickColor(key));
        yield return Item($"Move \"{name}\" to Unused", () =>
        {
            _options.Unused.Add(key);
            Changed();
        });
        if (!_options.Locked && View.Rows.All.FirstOrDefault(r => r.Items.Contains(key)) is { Items.Count: > 1 } shared)
        {
            yield return Item($"Take \"{name}\" Out of This Row", () => View.Change(rows =>
                rows.Move(shared, key, new RowDrop(shared.Place, Before: shared, At: shared.At - 0.05))));
        }
    }

    private IEnumerable<Control> RowMenu(GraphRow row)
    {
        yield return new Separator();
        if (row.Items.Count > 1)
        {
            yield return Item("Split Into Separate Rows", () => View.Change(rows => rows.Split(row)));
        }
        var others = View.Rows.All.Where(r => r != row && r.IsSkills == row.IsSkills).Select(r => (Row: r, Name: View.NameOf(r))).Where(r => r.Name is not null).ToList();
        if (others.Count > 0)
        {
            var combine = new MenuItem { Header = "Combine With" };
            foreach (var (other, name) in others)
            {
                combine.Items.Add(Item(name!, () => View.Change(rows => rows.Move(row, null, new RowDrop(other.Place, Into: other)))));
            }
            yield return combine;
        }
        if (!row.IsSkills && row.Items.Count > 1)
        {
            yield return Item(row.Stacked ? "Show on One Line" : "Show One Under the Other", () => View.Change(_ => GraphRows.Stack(row, !row.Stacked)));
        }
        if (row.IsSkills)
        {
            yield return Item(row.Dots ? "Show as Lines" : "Show as Dots", () => View.Change(_ => row.Dots = !row.Dots));
        }
        if (View.LaidRows.FirstOrDefault(r => r.Row.Place == RowPlace.Below)?.Row is { } first && first != row)
        {
            yield return Item("Move Right Under the Chart", () => View.Change(rows => rows.Move(row, null, new RowDrop(RowPlace.Below, first))));
        }
        foreach (var (place, text) in new[] { (RowPlace.Above, "Move Above the Chart"), (RowPlace.Over, "Move Onto the Chart"), (RowPlace.Below, "Move Below the Chart") })
        {
            if (row.Place != place)
            {
                yield return Item(text, () => View.Change(rows => rows.Move(row, null, new RowDrop(place, At: OnChartAt))));
            }
        }
    }

    private MenuItem ShowOrHide(string key, string? name = null)
    {
        var shown = _graph!.Shows(_options, key);
        return Item((shown ? "Hide" : "Show") + (name is null ? "" : $" \"{name}\""), () =>
        {
            _graph.Switch(_options, key, !shown);
            Changed();
        });
    }

    private MenuItem Shown(string key, string text) => Checked(text, _options.IsShown(key), v => _options.Shown[key] = v);

    private MenuItem Checked(string text, bool now, Action<bool> set)
    {
        var item = Item(text, () =>
        {
            set(!now);
            Changed();
        });
        item.IsChecked = now;
        return item;
    }

    private static MenuItem Item(string text, Action does) => Menus.Item(text, does);
}
