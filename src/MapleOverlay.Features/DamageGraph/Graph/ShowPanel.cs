using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// "Show and colours": everything the graph can show, each with a box and its colour, and the graph's other options. A click
/// on a colour opens its card (<see cref="ColorCard"/>).
/// </summary>
internal sealed class ShowPanel : Border
{
    private readonly GraphOptions _options;
    private readonly ISkillLooks _looks;
    private readonly Action<string, FrameworkElement> _pickColor;
    private readonly Action _changed, _resetRows;
    private readonly StackPanel _rows = new();
    private FightGraph? _graph;
    private readonly Func<GraphColors> _colors;
    private readonly Dictionary<string, Button> _swatches = [];

    /// <param name="pickColor">Opens the colour choice of a key beside what was clicked.</param>
    /// <param name="colors">The colours as they are now.</param>
    /// <param name="changed">Called after each change of the options.</param>
    /// <param name="resetRows">Puts this character's rows back as they were at first.</param>
    public ShowPanel(GraphOptions options, ISkillLooks looks, Action<string, FrameworkElement> pickColor, Func<GraphColors> colors, Action changed, Action resetRows)
    {
        (_options, _looks, _pickColor, _colors, _changed, _resetRows) = (options, looks, pickColor, colors, changed, resetRows);
        Width = 300;
        Padding = new Thickness(14, 10, 6, 10);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "Theme.Panel");
        SetResourceReference(BorderBrushProperty, "Theme.Control");
        Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows, Focusable = false };
    }

    /// <summary>Shows a colour that was just picked.</summary>
    public void Recolor(string key)
    {
        if (_swatches.TryGetValue(key, out var swatch))
        {
            swatch.Background = _colors().Brush(key);
        }
    }

    public void Show(FightGraph graph)
    {
        _graph = graph;
        _swatches.Clear();
        _rows.Children.Clear();
        Section("Lines");
        Item(GraphKeys.Damage, "Damage per second");
        Item(GraphKeys.Total, "Total damage");
        if (!graph.Hp.IsEmpty)
        {
            Item(GraphKeys.BossHp, "Boss HP");
        }
        Section("Shaded times");
        Pairs([.. graph.Bursts.Select(b => b.Kind).Distinct().Order().Select(k => (GraphKeys.Of(k), GraphText.Name(k))), (GraphKeys.NoDamage, "No damage")]);
        if (graph.Bars.Count > 0)
        {
            Section("Bind, buffs and summons");
            foreach (var bar in graph.Bars)
            {
                Item(GraphKeys.Buff(bar.Id), NameOf(bar.Id));
            }
        }
        if (graph.SkillIds.Count > 0)
        {
            Section("Skills");
            Pairs([.. graph.SkillIds.Select(id => (GraphKeys.Skill(id), NameOf(id)))]);
        }
        Section("Options");
        if (!graph.Hp.IsEmpty)
        {
            Option("Boss HP in its own graph", () => _options.SeparateBossHp, v => _options.SeparateBossHp = v);
        }
        if (graph.Hp.Phases.Count > 1)
        {
            Option("Join phases", () => _options.JoinPhases, v => _options.JoinPhases = v, "The boss's HP counts down over all phases");
        }
        Option("Flip damage per second", () => _options.FlipDamage, v => _options.FlipDamage = v);
        Option("Flip total damage", () => _options.FlipTotal, v => _options.FlipTotal = v);
        if (!graph.Hp.IsEmpty)
        {
            Option("Flip boss HP", () => _options.FlipBossHp, v => _options.FlipBossHp = v);
        }
        _rows.Children.Add(GridChoice());
        var veil = new StackPanel { Margin = new Thickness(0, 8, 12, 0), Children = { new TextBlock { Text = "Background of rows on the chart" } } };
        veil.Children.Add(ColorCard.OpacityBox(_options, GraphKeys.RowVeil, "Background of rows on the chart", _changed));
        _rows.Children.Add(veil);
        var reset = new Button { Content = "Reset colours", ToolTip = "Puts all colours and opacities back as they were at first", Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        reset.Click += (_, _) =>
        {
            _options.Colors.Clear();
            _options.Opacities.Clear();
            _changed();
            Show(graph);
        };
        var rows = new Button { Content = "Reset rows", ToolTip = "Puts this character's rows back as they were at first", Margin = new Thickness(8, 12, 0, 0) };
        rows.Click += (_, _) => _resetRows();
        _rows.Children.Add(new WrapPanel { Children = { reset, rows } });

        string NameOf(string? id) => _looks.Name(id, graph.Fight);
    }

    private void Section(string name)
    {
        var text = new TextBlock { Text = name, FontSize = 12, Margin = new Thickness(0, _rows.Children.Count == 0 ? 0 : 12, 0, 2) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _rows.Children.Add(text);
    }

    private void Item(string key, string name) => _rows.Children.Add(Line(key, name));

    // Two to a line.
    private void Pairs(IReadOnlyList<(string Key, string Name)> items)
    {
        foreach (var pair in items.Chunk(2))
        {
            var both = new UniformGrid { Columns = 2 };
            foreach (var (key, name) in pair)
            {
                both.Children.Add(Line(key, name));
            }
            _rows.Children.Add(both);
        }
    }

    /// <summary>The name of the bind or a buff with its two switches beside it: its bar in a row, and its times shaded in the chart.</summary>
    public static DockPanel RowAndShade(GraphOptions options, string key, string name, UIElement label, Action changed)
    {
        var line = new DockPanel();
        foreach (var (text, switched, tip) in new[] { ("Shade", key, "Shade its times in the chart"), ("Row", GraphKeys.Bar(key), "Show its bar in a row") })
        {
            var toggle = new ToggleButton { Content = text, ToolTip = tip, IsChecked = options.IsShown(switched), VerticalAlignment = VerticalAlignment.Center };
            toggle.SetResourceReference(StyleProperty, "SmallToggle");
            AutomationProperties.SetName(toggle, $"{text} {name}");
            toggle.Click += (_, _) =>
            {
                options.Shown[switched] = toggle.IsChecked == true;
                changed();
            };
            DockPanel.SetDock(toggle, Dock.Right);
            line.Children.Add(toggle);
        }
        line.Children.Add(label);
        return line;
    }

    private DockPanel GridChoice()
    {
        var line = new DockPanel { Margin = new Thickness(0, 6, 12, 0) };
        var toggles = new List<ToggleButton>();
        foreach (var grid in Enum.GetValues<GridLines>().Reverse())
        {
            var toggle = new ToggleButton { Content = grid.ToString(), IsChecked = _options.Grid == grid, VerticalAlignment = VerticalAlignment.Center };
            toggle.SetResourceReference(StyleProperty, "SmallToggle");
            AutomationProperties.SetName(toggle, $"{grid} grid lines");
            toggle.Click += (_, _) =>
            {
                _options.Grid = grid;
                toggles.ForEach(t => t.IsChecked = t == toggle);
                _changed();
            };
            DockPanel.SetDock(toggle, Dock.Right);
            toggles.Add(toggle);
            line.Children.Add(toggle);
        }
        line.Children.Add(new TextBlock { Text = "Grid lines", VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    private DockPanel Line(string key, string name)
    {
        var chip = new FrameworkElementFactory(typeof(Border));
        chip.SetValue(CornerRadiusProperty, new CornerRadius(4));
        chip.SetValue(BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        var color = new Button
        {
            Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Change the colour and opacity", Background = _colors().Brush(key),
            Template = new ControlTemplate(typeof(Button)) { VisualTree = chip },
        };
        _swatches[key] = color;
        AutomationProperties.SetName(color, $"Colour of {name}");
        color.Click += (_, _) => _pickColor(key, color);
        var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { color } };
        DockPanel.SetDock(color, Dock.Left);
        if (IsBar(key))
        {
            var label = new TextBlock { Text = name, ToolTip = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var switches = RowAndShade(_options, key, name, label, _changed);
            switches.Margin = new Thickness(0, 0, 12, 0);
            line.Children.Add(switches);
        }
        else
        {
            var box = Box(name, () => _options.IsShown(key), v => _options.Shown[key] = v);
            box.ToolTip = name;
            line.Children.Add(box);
        }
        return line;
    }

    private static bool IsBar(string key) => key == GraphKeys.Bind || GraphKeys.IsBuff(key);

    private void Option(string text, Func<bool> get, Action<bool> set, string? tip = null)
    {
        var box = Box(text, get, set);
        box.ToolTip = tip;
        box.Margin = new Thickness(0, 3, 0, 3);
        _rows.Children.Add(box);
    }

    private CheckBox Box(string text, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox
        {
            Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis }, IsChecked = get(), VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, text);
        box.Click += (_, _) =>
        {
            set(box.IsChecked == true);
            _changed();
        };
        return box;
    }

}
