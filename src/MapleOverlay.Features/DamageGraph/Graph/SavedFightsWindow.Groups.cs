using System.Globalization;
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
    private string? _place; // the group whose fights are listed; null for all of them, "Recent"
    private string? _from; // where a range picked with Shift begins

    internal IReadOnlyList<string> AllPicked => _picked;

    internal void Pick(string name) => Pick([name]);

    // Also one that wasn't read yet.
    private bool IsHere(string name) => !_read.TryGetValue(name, out var read) || ((_place is null || IsIn(read.Line, _place)) && IsWithin(read.Line, _within));

    private static bool IsIn(FightLine? line, string group) => string.Equals(line?.Group, group, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Lists the fights of a group, or all for null.</summary>
    internal void Go(string? place)
    {
        (_place, _within) = (place, default);
        _picked.Clear();
        Refresh();
    }

    private void ShowPlaces()
    {
        _places.Children.Clear();
        _places.Children.Add(Place("Recent", null, _read.Values.Count(r => r.Line is not null)));
        ShowNames();
        _places.Children.Add(PlacesHeading("Groups"));
        var groups = Groups();
        foreach (var group in groups)
        {
            _places.Children.Add(Place(group, group, _read.Values.Count(r => IsIn(r.Line, group))));
        }
        if (groups.Count == 0)
        {
            var hint = Muted("Right-click a fight to put it in a group.");
            (hint.TextWrapping, hint.Margin) = (TextWrapping.Wrap, new Thickness(8, 0, 8, 0));
            _places.Children.Add(hint);
        }
    }

    private static TextBlock PlacesHeading(string text)
    {
        var heading = Muted(text);
        heading.Margin = new Thickness(8, 12, 0, 4);
        return heading;
    }

    private Button Place(string text, string? group, int count)
    {
        var place = PlaceButton(text, group is null ? text : "Group " + group, count, () => Go(group));
        place.ToolTip = group is null ? "All fights, newest first. Drop a fight here to take it out of its group" : $"{group}. Drop fights here to put them in this group";
        Mark(place, _within == default && string.Equals(group, _place, StringComparison.CurrentCultureIgnoreCase));
        TakeDrops(place, group);
        if (group is not null)
        {
            Menus.Add(place, () => MenuOfGroup(group));
        }
        return place;
    }

    private static Button PlaceButton(string text, string name, int count, Action click)
    {
        var number = Muted(count.ToString(System.Globalization.CultureInfo.CurrentCulture));
        (number.HorizontalAlignment, number.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Center);
        var place = new Button
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 2),
            Content = new Grid
            {
                Children =
                {
                    new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 32, 0) },
                    number,
                },
            },
        };
        place.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(place, $"{name}, {(count == 1 ? "1 fight" : $"{count} fights")}");
        place.Click += (_, _) => click();
        return place;
    }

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

    // The fights as they are listed.
    private List<string> InOrder()
    {
        var names = _shown.ToDictionary(s => s.Value, s => s.Key);
        return [.. RowsIn(_rows).Select(b => names[b])];

        static IEnumerable<Button> RowsIn(Panel panel) =>
            panel.Children.OfType<FrameworkElement>().SelectMany(c => c is Button row ? [row] : c is Panel section ? RowsIn(section) : []);
    }

    private void ShowSeveral()
    {
        var names = _picked.ToList();
        var pictures = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var name in names.Take(6))
        {
            var small = Frame(_read[name].Small, SmallWidth, SmallHeight, "No picture");
            small.Margin = new Thickness(0, 0, 8, 8);
            pictures.Children.Add(small);
        }
        var title = new TextBlock { Text = $"{names.Count} Fights Picked", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
        var together = Primary("Open in One Window", () => _openGraphs(names, GraphPlace.OneWindow));
        together.ToolTip = $"Up to {FightGraphWindow.Most} in a window; more go to another one";
        var combine = Plain("Combine…", () => ShowCombineOrder([.. names.Order(StringComparer.Ordinal)]));
        combine.ToolTip = "One new log of these, for a fight that ended early and was logged again. They stay as they are";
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
                        together, Plain("Open in Own Windows", () => _openGraphs(names, GraphPlace.OwnWindows)), AddToOpen(names),
                        combine, GroupButton(names), Danger("Delete Fights", () => DeleteFights(names)),
                    },
                },
            },
        };
    }

    // The order is the player's to say; it starts as the fights' own.
    private void ShowCombineOrder(List<string> order)
    {
        var rows = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
        for (var i = 0; i < order.Count; i++)
        {
            var (at, line) = (i, _read[order[i]].Line!);
            var up = Move("▲", "Earlier", at - 1);
            var down = Move("▼", "Later", at + 1);
            var words = new TextBlock
            {
                Text = $"{at + 1}.  {line.Made.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture)}  {line.Kind}, {line.Length}",
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = line.Title,
            };
            DockPanel.SetDock(down, Dock.Right);
            DockPanel.SetDock(up, Dock.Right);
            rows.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 4), Children = { down, up, words } });

            Button Move(string sign, string name, int to)
            {
                var button = new Button { Content = sign, ToolTip = name, FontSize = 10, Margin = new Thickness(4, 0, 0, 0), IsEnabled = to >= 0 && to < order.Count };
                AutomationProperties.SetName(button, $"{name}: fight {at + 1}");
                button.Click += (_, _) =>
                {
                    (order[at], order[to]) = (order[to], order[at]);
                    ShowCombineOrder(order);
                };
                return button;
            }
        }
        _side.Content = new StackPanel
        {
            Margin = new Thickness(12, 0, 0, 0),
            Children =
            {
                new TextBlock { Text = "Combine in This Order", FontWeight = FontWeights.SemiBold }, rows,
                new WrapPanel { Children = { Primary("Combine", () => CombineFights(order)), Plain("Cancel", ShowSeveral) } },
            },
        };
    }

    /// <summary>Saves one fight made of several (<see cref="FightCombiner"/>); those stay.</summary>
    internal void CombineFights(IReadOnlyList<string> names)
    {
        if (Try("combine the fights", () => _store.Save(
            FightCombiner.Combine([.. names.Select(n => _store.Load(n) ?? throw new InvalidOperationException($"{n} can't be read."))]),
            _store.Picture(names[0]))))
        {
            Refresh();
        }
    }

    private Button AddToOpen(IReadOnlyList<string> names)
    {
        var button = Plain("Add to Open Graph", () => _openGraphs(names, GraphPlace.OpenWindow));
        button.ToolTip = "In the graph window you used last; a new one if none is open";
        return button;
    }

    private Button GroupButton(IReadOnlyList<string> names)
    {
        var button = Plain((GroupOf(names) is { Length: > 0 } group ? "Group: " + group : "Group") + "  ▾", () => { });
        button.ToolTip = "Put it in a group of yours. You can also drag it onto one";
        AutomationProperties.SetName(button, "Group");
        button.Click += (_, _) => Menus.Toggle(button, GroupMenu(names));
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
        var group = new MenuItem { Header = "Move to Group" };
        foreach (var item in GroupMenu(names))
        {
            group.Items.Add(item);
        }
        return
        [
            .. names.Count == 1
                ? [Menus.Item("Open Graph", () => _openGraphs(names, GraphPlace.OwnWindows))]
                : new Control[] { Menus.Item("Open in One Window", () => _openGraphs(names, GraphPlace.OneWindow)), Menus.Item("Open in Own Windows", () => _openGraphs(names, GraphPlace.OwnWindows)) },
            Menus.Item("Add to Open Graph", () => _openGraphs(names, GraphPlace.OpenWindow)),
            .. names.Exists(n => _read.GetValueOrDefault(n).Line is { Temporary: true }) ? [Menus.Item(names.Count == 1 ? "Keep Fight" : "Keep Fights", () => KeepFights(names))] : Array.Empty<Control>(),
            .. names.Count == 1 && _store.Load(name) is { } fight ? Recording.Menu(name, fight) : [],
            new Separator(), group, new Separator(),
            Menus.Item(names.Count == 1 ? "Delete Picture" : "Delete Pictures", () => DeletePictures(names)),
            Menus.Item(names.Count == 1 ? "Delete Fight" : "Delete Fights", () => DeleteFights(names)),
        ];
    }

    /// <summary>Keeps temporary fights for good.</summary>
    internal void KeepFights(IReadOnlyList<string> names)
    {
        foreach (var name in names.Where(n => _read.GetValueOrDefault(n).Line is { Temporary: true }).ToList())
        {
            if (!Edit(name, "keep the fight", () => _store.Keep(name)))
            {
                return;
            }
        }
    }

    internal IReadOnlyList<Control> GroupMenu(IReadOnlyList<string> names)
    {
        var now = GroupOf(names);
        var none = Menus.Item("No Group", () => MoveTo(names, null));
        none.IsChecked = now == "";
        var items = new List<Control> { none };
        foreach (var group in Groups())
        {
            var item = Menus.Item(group, () => MoveTo(names, group));
            item.IsChecked = now == group;
            items.Add(item);
        }
        items.Add(new Separator());
        items.Add(Menus.Item("New Group", () => AskName("New Group", "", "Create", name => MoveTo(names, name))));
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
        AutomationProperties.SetName(box, "Name of the Group");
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

    internal IReadOnlyList<Control> MenuOfGroup(string group) =>
    [
        Menus.Item("Pick All Fights in It", () =>
        {
            Go(group);
            Pick(In(group));
        }),
        Menus.Item("Rename Group", () => AskName("Rename Group", group, "Rename", name =>
        {
            if (_place == group)
            {
                _place = name;
            }
            Regroup(In(group), name);
        })),
        Menus.Item("Remove Group, Keep Its Fights", () => Regroup(In(group), null)),
    ];

    // Also those that weren't read yet.
    private List<string> In(string group)
    {
        var names = _store.List();
        foreach (var name in names.Where(n => !_read.ContainsKey(n)))
        {
            Read(name);
        }
        return [.. names.Where(n => IsIn(_read[n].Line, group))];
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

    private void TakeDrops(UIElement on, string? group)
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
            ? ("Delete Fight", "Delete this fight and its picture? They go to the Recycle Bin.")
            : ("Delete Fights", $"Delete these {names.Count} fights and their pictures? They go to the Recycle Bin.");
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
            ? ("Delete Picture", "Delete the picture of this fight? The fight stays. The picture goes to the Recycle Bin.")
            : ("Delete Pictures", $"Delete the pictures of these {names.Count} fights? The fights stay. The pictures go to the Recycle Bin.");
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
