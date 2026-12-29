using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

// Picking one or several fights, what can be done with them, and the groups.
internal sealed partial class SavedFightsWindow
{
    private const string Dragged = "MapleOverlay.SavedFights";

    private readonly List<string> _picked = [];
    private readonly SortedDictionary<string, Section> _sections = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly HashSet<string> _open = new(StringComparer.CurrentCultureIgnoreCase); // the groups that are unfolded
    private string? _from; // where a range picked with Shift begins

    /// <summary>A group in the list: its heading and its fights.</summary>
    private sealed record Section(Button Head, StackPanel Rows);

    internal IReadOnlyList<string> AllPicked => _picked;

    internal void Pick(string name) => Pick([name]);

    private void Pick(IReadOnlyList<string> names)
    {
        foreach (var before in _picked)
        {
            if (_shown.TryGetValue(before, out var row))
            {
                Mark(row, false);
            }
        }
        _picked.Clear();
        _picked.AddRange(names);
        foreach (var name in names)
        {
            if (_shown.TryGetValue(name, out var row))
            {
                Mark(row, true);
            }
            if (_read.TryGetValue(name, out var read) && read.Line?.Group is { } group)
            {
                Unfold(group, true);
            }
        }
        if (names.Count == 1)
        {
            _from = names[0];
        }
        ShowPicked();
    }

    /// <summary>A click on a fight: alone, or with Ctrl or Shift to pick several.</summary>
    internal void Clicked(string name, ModifierKeys keys)
    {
        if (keys.HasFlag(ModifierKeys.Control))
        {
            var others = _picked.Where(p => p != name).ToList();
            Pick(others.Count < _picked.Count && others.Count > 0 ? others : [.. others, name]);
            _from = name;
        }
        else if (keys.HasFlag(ModifierKeys.Shift) && _from is not null)
        {
            var order = InOrder();
            var (a, b) = (order.IndexOf(_from), order.IndexOf(name));
            var from = _from;
            Pick(a < 0 || b < 0 ? [name] : order[Math.Min(a, b)..(Math.Max(a, b) + 1)]);
            _from = a < 0 || b < 0 ? name : from;
        }
        else
        {
            Pick(name);
        }
    }

    // The fights as they are listed, without those in folded groups.
    private List<string> InOrder()
    {
        var names = _shown.ToDictionary(s => s.Value, s => s.Key);
        return [.. _sections.Values.Where(s => s.Rows.Visibility == Visibility.Visible).SelectMany(s => s.Rows.Children.OfType<Button>())
            .Concat(_rows.Children.OfType<Button>()).Select(b => names[b])];
    }

    private void ShowSeveral()
    {
        var names = _picked.ToList();
        var pictures = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var name in names.Take(12))
        {
            var small = Frame(_read[name].Small, SmallWidth, SmallHeight, "No picture");
            small.Margin = new Thickness(0, 0, 8, 8);
            pictures.Children.Add(small);
        }
        var title = new TextBlock { Text = $"{names.Count} fights picked", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
        var together = Primary("Open in one window", () => _openGraphs(names, GraphPlace.OneWindow));
        together.ToolTip = $"Up to {FightGraphWindow.Most} in a window; more go to another one";
        _side.Content = new StackPanel
        {
            Margin = new Thickness(12, 0, 0, 0),
            Children =
            {
                title, pictures,
                new WrapPanel
                {
                    Children =
                    {
                        together, Plain("Open in own windows", () => _openGraphs(names, GraphPlace.OwnWindows)), AddToOpen(names),
                        GroupButton(names), Danger("Delete fights", () => DeleteFights(names)),
                    },
                },
            },
        };
    }

    private Button AddToOpen(IReadOnlyList<string> names)
    {
        var button = Plain("Add to open graph", () => _openGraphs(names, GraphPlace.OpenWindow));
        button.ToolTip = "In the graph window you used last; a new one if none is open";
        return button;
    }

    private Button GroupButton(IReadOnlyList<string> names)
    {
        var button = Plain((GroupOf(names) is { Length: > 0 } group ? "Group: " + group : "Group") + "  ▾", () => { });
        button.ToolTip = "Put it in a group of yours. You can also drag it onto one";
        AutomationProperties.SetName(button, "Group");
        button.Click += (_, _) => Menus.Open(button, GroupMenu(names));
        return button;
    }

    // The group they are all in; empty for none, null when they are in different ones.
    private string? GroupOf(IReadOnlyList<string> names)
    {
        var groups = names.Select(n => _read.GetValueOrDefault(n).Line?.Group ?? "").Distinct().ToList();
        return groups.Count == 1 ? groups[0] : null;
    }

    /// <summary>The menu of a fight; on one of several picked, for all of them.</summary>
    internal IReadOnlyList<Control> MenuOf(string name)
    {
        if (!_picked.Contains(name))
        {
            Pick(name);
        }
        var names = _picked.ToList();
        var group = new MenuItem { Header = "Move to group" };
        foreach (var item in GroupMenu(names))
        {
            group.Items.Add(item);
        }
        return
        [
            .. names.Count == 1
                ? [Menus.Item("Open graph", () => _openGraphs(names, GraphPlace.OwnWindows))]
                : new Control[] { Menus.Item("Open in one window", () => _openGraphs(names, GraphPlace.OneWindow)), Menus.Item("Open in own windows", () => _openGraphs(names, GraphPlace.OwnWindows)) },
            Menus.Item("Add to open graph", () => _openGraphs(names, GraphPlace.OpenWindow)),
            new Separator(), group, new Separator(),
            Menus.Item(names.Count == 1 ? "Delete picture" : "Delete pictures", () => DeletePictures(names)),
            Menus.Item(names.Count == 1 ? "Delete fight" : "Delete fights", () => DeleteFights(names)),
        ];
    }

    internal IReadOnlyList<Control> GroupMenu(IReadOnlyList<string> names)
    {
        var now = GroupOf(names);
        var none = Menus.Item("No group", () => MoveTo(names, null));
        none.IsChecked = now == "";
        var items = new List<Control> { none };
        foreach (var group in Groups())
        {
            var item = Menus.Item(group, () => MoveTo(names, group));
            item.IsChecked = now == group;
            items.Add(item);
        }
        items.Add(new Separator());
        items.Add(Menus.Item("New group", () => AskName("New group", "", "Create", name => MoveTo(names, name))));
        return items;
    }

    private List<string> Groups() =>
        [.. _read.Values.Select(r => r.Line?.Group).OfType<string>().Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Puts fights in a group, which is there from then on; null takes them out of theirs.</summary>
    internal void MoveTo(IReadOnlyList<string> names, string? group)
    {
        // Written as the group already is, so that "bosses" and "Bosses" don't become two.
        group = Groups().Find(g => string.Equals(g, group, StringComparison.CurrentCultureIgnoreCase)) ?? group;
        Regroup(names, group);
    }

    private void Regroup(IReadOnlyList<string> names, string? group)
    {
        var failed = !Try("move the fight", () =>
        {
            foreach (var name in names)
            {
                _store.SetGroup(name, group);
                Read(name);
            }
        });
        if (group is not null)
        {
            _open.Add(group);
        }
        var said = _count.Text;
        Refresh();
        if (failed)
        {
            _count.Text = said;
        }
        if (Picked is not null)
        {
            ShowPicked();
        }
    }

    private void AskName(string title, string now, string button, Action<string> named)
    {
        var box = new TextBox { Text = now, MaxLength = 40 };
        AutomationProperties.SetName(box, "Name of the group");
        var go = Primary(button, Go);
        go.Margin = new Thickness(0, 10, 0, 0);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Go();
                e.Handled = true;
            }
        };
        var at = new Point(ActualWidth / 2, ActualHeight / 3);
        _card.Open(title, title, 300, new StackPanel { Margin = new Thickness(0, 0, 4, 0), Children = { box, go } }, at);
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.SelectAll();
        });

        void Go()
        {
            if (box.Text.Trim() is { Length: > 0 } name)
            {
                _card.Close();
                named(name);
            }
        }
    }

    private void AddTo(string group, Button row)
    {
        if (!_sections.TryGetValue(group, out var section))
        {
            var head = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 7, 6, 7), Margin = new Thickness(0, 0, 8, 2) };
            head.SetResourceReference(StyleProperty, "Plain");
            head.Click += (_, _) => Unfold(group, !_open.Contains(group));
            Menus.Add(head, () => MenuOfGroup(group));
            section = new Section(head, new StackPanel { Margin = new Thickness(14, 0, 0, 6) });
            var whole = new StackPanel { Background = Brushes.Transparent, Children = { head, section.Rows } };
            TakeDrops(whole, group);
            _sections[group] = section;
            _groups.Children.Insert(_sections.Keys.ToList().IndexOf(group), whole);
        }
        section.Rows.Children.Add(row);
        Unfold(group, _open.Contains(group));
    }

    private void Unfold(string group, bool open)
    {
        if (open)
        {
            _open.Add(group);
        }
        else
        {
            _open.Remove(group);
        }
        if (!_sections.TryGetValue(group, out var section))
        {
            return;
        }
        section.Rows.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        var count = section.Rows.Children.Count;
        var number = Muted(count.ToString(System.Globalization.CultureInfo.CurrentCulture));
        number.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(number, Dock.Right);
        section.Head.Content = new Grid
        {
            Children =
            {
                new TextBlock { Text = (open ? "▾  " : "▸  ") + group, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 40, 0) },
                new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal, Children = { number } },
            },
        };
        AutomationProperties.SetName(section.Head, $"Group {group}, {(count == 1 ? "1 fight" : $"{count} fights")}");
    }

    internal IReadOnlyList<Control> MenuOfGroup(string group) =>
    [
        Menus.Item("Pick all fights in it", () => Pick(In(group))),
        Menus.Item("Rename group", () => AskName("Rename group", group, "Rename", name => Regroup(In(group), name))),
        Menus.Item("Remove group, keep its fights", () => Regroup(In(group), null)),
    ];

    // Also those that weren't read yet.
    private List<string> In(string group)
    {
        var names = _store.List();
        foreach (var name in names.Where(n => !_read.ContainsKey(n)))
        {
            Read(name);
        }
        return [.. names.Where(n => string.Equals(_read[n].Line?.Group, group, StringComparison.CurrentCultureIgnoreCase))];
    }

    private void LetDrag(Button row, string name)
    {
        Point? pressed = null;
        row.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(this);
        row.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || pressed is not { } from)
            {
                pressed = null;
                return;
            }
            var moved = e.GetPosition(this) - from;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }
            pressed = null;
            row.ReleaseMouseCapture(); // no click at the end
            DragDrop.DoDragDrop(row, new DataObject(Dragged, _picked.Contains(name) ? _picked.ToArray() : [name]), DragDropEffects.Move);
        };
    }

    private void TakeDrops(Panel on, string? group)
    {
        on.AllowDrop = true;
        on.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(Dragged) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        on.Drop += (_, e) =>
        {
            if (e.Data.GetData(Dragged) is string[] names)
            {
                e.Handled = true;
                Dispatcher.BeginInvoke(() => MoveTo(names, group)); // the list is made anew: not while it is dropped on
            }
        };
    }

    private void DeleteFights(IReadOnlyList<string> names)
    {
        var (title, question) = names.Count == 1
            ? ("Delete fight", "Delete this fight and its picture? They go to the Recycle Bin.")
            : ("Delete fights", $"Delete these {names.Count} fights and their pictures? They go to the Recycle Bin.");
        if (!_confirm(title, question, title))
        {
            return;
        }
        var order = InOrder();
        var at = order.FindIndex(names.Contains);
        var all = Try(title.ToLowerInvariant(), () =>
        {
            foreach (var name in names)
            {
                _store.Delete(name);
            }
        });
        var said = _count.Text;
        var left = _store.List();
        var gone = names.Where(n => !left.Contains(n)).ToList();
        if (gone.Count > 0)
        {
            // On to the next one in the list, or the last.
            var next = order.Skip(Math.Max(at, 0)).FirstOrDefault(n => !names.Contains(n)) ?? order.LastOrDefault(n => !names.Contains(n));
            _picked.Clear();
            _picked.AddRange(all ? next is null ? [] : [next] : names.Except(gone));
            gone.ForEach(n => _read.Remove(n));
            Refresh();
            if (Picked is not null)
            {
                ShowPicked();
            }
        }
        if (!all)
        {
            _count.Text = said;
        }
        gone.ForEach(_edited);
    }

    private void DeletePictures(IReadOnlyList<string> names)
    {
        var (title, question) = names.Count == 1
            ? ("Delete picture", "Delete the picture of this fight? The fight stays. The picture goes to the Recycle Bin.")
            : ("Delete pictures", $"Delete the pictures of these {names.Count} fights? The fights stay. The pictures go to the Recycle Bin.");
        if (!_confirm(title, question, title))
        {
            return;
        }
        Try(title.ToLowerInvariant(), () =>
        {
            foreach (var name in names)
            {
                _store.DeletePicture(name);
            }
        });
        foreach (var name in names)
        {
            Reread(name);
        }
        ShowPicked();
    }

    private static Button Primary(string text, Action click)
    {
        var button = Plain(text, click);
        button.SetResourceReference(StyleProperty, "Primary");
        return button;
    }

    private static Button Danger(string text, Action click)
    {
        var button = Plain(text, click);
        button.SetResourceReference(StyleProperty, "DangerButton");
        return button;
    }
}
