using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Shows a saved fight: options, the graph and the table, with buttons to the fight before and after it.</summary>
internal sealed class FightGraphWindow : Window
{
    private readonly FightBrowser _browser;
    private readonly GraphOptions _options;
    private readonly Action<GraphOptions> _save;
    private readonly ISkillLooks _looks;
    private readonly FightTableView _table = new();
    private readonly TextBlock _title = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _older = new() { Content = "‹ Older fight" };
    private readonly Button _newer = new() { Content = "Newer fight ›", Margin = new Thickness(6, 0, 12, 0) };
    private readonly ScrollBar _scroll = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(122, 2, 52, 0) };
    private readonly WrapPanel _skills = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly StackPanel _hpOptions = new() { Orientation = Orientation.Horizontal };
    private readonly CheckBox _join;
    private FightGraph? _graph;

    /// <param name="save">Called with the options after each change.</param>
    public FightGraphWindow(FightBrowser browser, GraphOptions options, Action<GraphOptions> save, ISkillLooks looks)
    {
        (_browser, _options, _save, _looks) = (browser, options, save, looks);
        Title = "Damage Graph";
        Width = 1180;
        Height = 820;
        MinWidth = 760;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;

        View = new FightGraphView(looks);
        View.Moved += () => _scroll.Value = View.From;
        _scroll.ValueChanged += (_, _) => View.From = _scroll.Value;
        _older.Click += (_, _) => Step(_browser.Older);
        _newer.Click += (_, _) => Step(_browser.Newer);
        _join = Check("Join phases", "The boss's HP counts down over all phases", () => _options.JoinPhases, v => _options.JoinPhases = v);

        Content = Build();
        Refresh();
    }

    public FightGraphView View { get; }

    /// <summary>Shows the fight the browser is at.</summary>
    public void Refresh()
    {
        (_older.IsEnabled, _newer.IsEnabled) = (_browser.HasOlder, _browser.HasNewer);
        if (_browser.Current is not { } fight || ReferenceEquals(fight, _graph?.Fight))
        {
            return;
        }
        _graph = new FightGraph(fight);
        _title.Text = fight.Describe();
        _hpOptions.Visibility = _graph.Hp.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        _join.Visibility = _graph.Hp.Phases.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowSkills(_graph);
        View.Show(_graph, _options);
        _scroll.Value = 0;
        _scroll.Maximum = View.MaxFrom;
        _scroll.ViewportSize = _scroll.LargeChange = View.Shown;
        _scroll.SmallChange = 5;
        _scroll.Visibility = View.MaxFrom > 0 ? Visibility.Visible : Visibility.Collapsed;
        _table.Show(_graph, TryFindResource("Theme.Text") as Brush ?? Brushes.White);
    }

    private void Step(Func<bool> step)
    {
        step();
        Refresh();
    }

    private void Changed()
    {
        _save(_options);
        if (_graph is not null)
        {
            View.Show(_graph, _options);
        }
    }

    private UIElement Build()
    {
        var colors = GraphColors.For(TryFindResource("Theme.Text") as Brush ?? Brushes.White);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        head.Children.Add(_older);
        head.Children.Add(_newer);
        head.Children.Add(_title);

        // The names of the two lines are also the graph's key.
        var damage = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 28, 4) };
        damage.Children.Add(Key("Damage", colors.Damage, dashed: false));
        AddChoice(damage, "per second", "total", () => _options.TotalDamage, v => _options.TotalDamage = v);
        damage.Children.Add(Check("Flip", "Turn the damage scale upside down", () => _options.FlipDamage, v => _options.FlipDamage = v));

        _hpOptions.Margin = new Thickness(0, 0, 0, 4);
        _hpOptions.Children.Add(Key("Boss HP", colors.Hp, dashed: true));
        AddChoice(_hpOptions, "over the damage", "own graph", () => _options.SeparateBossHp, v => _options.SeparateBossHp = v);
        _hpOptions.Children.Add(Check("Flip", "Turn the HP scale upside down", () => _options.FlipBossHp, v => _options.FlipBossHp = v));
        _hpOptions.Children.Add(_join);

        var page = new StackPanel
        {
            Margin = new Thickness(14),
            Children =
            {
                head,
                Card(new WrapPanel { Children = { damage, _hpOptions } }, _skills),
                Card(View, _scroll),
                Card(_table),
            },
        };
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page };
    }

    // One button for each skill used in this fight; what is hidden stays hidden in the next.
    private void ShowSkills(FightGraph graph)
    {
        _skills.Children.Clear();
        _skills.Visibility = graph.SkillIds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var id in graph.SkillIds)
        {
            var name = _looks.Name(id, graph.Fight);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new SkillBadgeElement(_looks.Picture(id), FightGraphView.NumberOf(graph, id), 18));
            row.Children.Add(new TextBlock { Text = $"{name}  ×{graph.Uses.Count(u => u.Id == id)}", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var chip = new CheckBox { Content = row, IsChecked = !_options.HiddenSkills.Contains(id), Margin = new Thickness(0, 0, 6, 4), ToolTip = "Show or hide its uses on the graph" };
            chip.SetResourceReference(StyleProperty, "Chip");
            AutomationProperties.SetName(chip, name);
            chip.Click += (_, _) =>
            {
                _options.HiddenSkills.RemoveAll(h => h == id);
                if (chip.IsChecked != true)
                {
                    _options.HiddenSkills.Add(id);
                }
                Changed();
            };
            _skills.Children.Add(chip);
        }
    }

    private void AddChoice(Panel to, string off, string on, Func<bool> get, Action<bool> set)
    {
        var group = Guid.NewGuid().ToString("N");
        foreach (var value in new[] { false, true })
        {
            var button = new RadioButton { Content = value ? on : off, GroupName = group, IsChecked = get() == value };
            button.SetResourceReference(StyleProperty, "Segment");
            button.Checked += (_, _) =>
            {
                set(value);
                Changed();
            };
            to.Children.Add(button);
        }
    }

    private CheckBox Check(string text, string tip, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox { Content = text, ToolTip = tip, IsChecked = get(), Margin = new Thickness(8, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        box.Click += (_, _) =>
        {
            set(box.IsChecked == true);
            Changed();
        };
        return box;
    }

    private static StackPanel Key(string name, Brush color, bool dashed)
    {
        var line = new Line { X2 = 22, Y1 = 1, Y2 = 1, StrokeThickness = 2.5, Stroke = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        if (dashed)
        {
            line.StrokeDashArray = [3, 1.6];
        }
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0),
            Children = { line, new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } },
        };
    }

    private static Border Card(params UIElement[] rows)
    {
        var body = new StackPanel();
        foreach (var row in rows)
        {
            body.Children.Add(row);
        }
        var card = new Border { Child = body };
        card.SetResourceReference(StyleProperty, "Card");
        return card;
    }
}
