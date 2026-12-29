using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The right-click menus: on a skill's or a line's button, on a row and what is in it, and on the chart.</summary>
internal sealed partial class FightGraphWindow
{
    /// <summary>Where a row goes that is put on the chart from the menu: low, where it covers the least.</summary>
    private const double OnChartAt = 0.85;

    /// <summary>The menu for a point of the graph.</summary>
    internal IReadOnlyList<Control> MenuAt(Point at)
    {
        var (row, key, seconds) = View.Find(at);
        if (row is not null)
        {
            return [.. key is null ? [] : ItemMenu(key), .. RowMenu(row.Row), new Separator(), Item("Reset all rows", ResetRows)];
        }
        var menu = new List<Control>();
        if (seconds is { } moment && _graph!.Bursts.Where(b => b.Time.Contains(moment)).Select(b => (BurstWindow?)b).FirstOrDefault() is { } burst)
        {
            var name = GraphText.Name(burst.Kind);
            menu.Add(Item($"Zoom to this {name.ToLowerInvariant()}", () => Look(burst.Time.From - 2, burst.Time.Seconds + 4)));
            menu.Add(Item($"Colour and opacity of \"{name}\"", () => PickColor(GraphKeys.Of(burst.Kind))));
        }
        if (View.MaxFrom > 0)
        {
            menu.Add(Item("Show the whole fight", () => Look(0, double.MaxValue)));
        }
        if (menu.Count > 0)
        {
            menu.Add(new Separator());
        }
        menu.Add(Shown(GraphKeys.Damage, "Damage per second"));
        menu.Add(Shown(GraphKeys.Total, "Total damage"));
        if (!_graph!.Hp.IsEmpty)
        {
            menu.Add(Shown(GraphKeys.BossHp, "Boss HP"));
            menu.Add(Checked("Boss HP in its own graph", _options.SeparateBossHp, v => _options.SeparateBossHp = v));
        }
        var hidden = _graph.SkillIds.Select(GraphKeys.Skill).Concat(_graph.Bars.Select(b => GraphKeys.Buff(b.Id))).Where(k => !_options.IsShown(GraphKeys.InRow(k))).ToList();
        if (hidden.Count > 0)
        {
            var again = new MenuItem { Header = "Show again" };
            foreach (var gone in hidden)
            {
                again.Items.Add(Item(_looks.Name(GraphKeys.IdOf(gone), _graph.Fight), () =>
                {
                    _options.Shown[GraphKeys.InRow(gone)] = true;
                    Changed();
                }));
            }
            menu.Add(again);
        }
        menu.AddRange([new Separator(), Item("Show and colours", () => ShowOptions(true)), Item("Reset all rows", ResetRows)]);
        return menu;
    }

    /// <summary>The menu for a button over the chart.</summary>
    internal IReadOnlyList<Control> MenuFor(string key)
    {
        if (GraphKeys.IsSkill(key))
        {
            return [.. ItemMenu(key)];
        }
        var flip = key switch
        {
            GraphKeys.Damage => Checked("Flip", _options.FlipDamage, v => _options.FlipDamage = v),
            GraphKeys.Total => Checked("Flip", _options.FlipTotal, v => _options.FlipTotal = v),
            _ => Checked("Flip", _options.FlipBossHp, v => _options.FlipBossHp = v),
        };
        return [ShowOrHide(key), flip, Item("Colour and opacity", () => PickColor(key))];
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
        yield return Item($"Colour and opacity of \"{name}\"", () => PickColor(key));
        if (View.Rows.All.FirstOrDefault(r => r.Items.Contains(key)) is { Items.Count: > 1 } shared)
        {
            yield return Item($"Take \"{name}\" out of this row", () => View.Change(rows =>
                rows.Move(shared, key, new RowDrop(shared.Place, Before: shared, At: shared.At - 0.05))));
        }
    }

    private IEnumerable<Control> RowMenu(GraphRow row)
    {
        yield return new Separator();
        if (row.Items.Count > 1)
        {
            yield return Item("Split into separate rows", () => View.Change(rows => rows.Split(row)));
        }
        var others = View.Rows.All.Where(r => r != row && r.IsSkills == row.IsSkills).Select(r => (Row: r, Name: View.NameOf(r))).Where(r => r.Name is not null).ToList();
        if (others.Count > 0)
        {
            var combine = new MenuItem { Header = "Combine with" };
            foreach (var (other, name) in others)
            {
                combine.Items.Add(Item(name!, () => View.Change(rows => rows.Move(row, null, new RowDrop(other.Place, Into: other)))));
            }
            yield return combine;
        }
        if (row.IsSkills)
        {
            yield return Item(row.Dots ? "Show as lines" : "Show as dots", () => View.Change(_ => row.Dots = !row.Dots));
        }
        foreach (var (place, text) in new[] { (RowPlace.Above, "Move above the chart"), (RowPlace.Over, "Move onto the chart"), (RowPlace.Below, "Move below the chart") })
        {
            if (row.Place != place)
            {
                yield return Item(text, () => View.Change(rows => rows.Move(row, null, new RowDrop(place, At: OnChartAt))));
            }
        }
    }

    // Filled when it opens, as what it offers follows the graph.
    private void AddMenu(FrameworkElement on, Func<IReadOnlyList<Control>> items)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(StyleProperty, "ThemedMenu");
        on.ContextMenu = menu;
        on.ContextMenuOpening += (_, _) =>
        {
            menu.Items.Clear();
            foreach (var item in items().SkipWhile(i => i is Separator))
            {
                menu.Items.Add(item);
            }
        };
    }

    private MenuItem ShowOrHide(string key, string? name = null)
    {
        var shown = _options.IsShown(key);
        return Item((shown ? "Hide" : "Show") + (name is null ? "" : $" \"{name}\""), () =>
        {
            _options.Shown[key] = !shown;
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

    // As a text block: a menu takes an underscore in a skill's name for a shortcut key.
    private static MenuItem Item(string text, Action does)
    {
        var item = new MenuItem { Header = new TextBlock { Text = text } };
        item.Click += (_, _) => does();
        return item;
    }

    private void PickColor(string key)
    {
        ShowOptions(true);
        _show.Color(key);
    }

    private void Look(double from, double seconds)
    {
        View.Look(from, seconds);
        ShowPart();
    }
}
