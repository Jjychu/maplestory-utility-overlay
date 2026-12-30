using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Stats;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// "Show and Colours": everything the graph can show, each with a box and its colour. Skills, buffs and what the player
/// doesn't use are in drop-downs. In a wide window the options of each part lie side by side. A click on a colour opens its card (<see cref="ColorCard"/>).
/// </summary>
internal sealed class ShowPanel : Border
{
    /// <summary>The space between sections.</summary>
    private const double Apart = 12;

    private readonly GraphOptions _options;
    private readonly ISkillLooks _looks;
    private readonly Action<string, FrameworkElement> _pickColor;
    private readonly Action _changed, _resetRows;
    private readonly Sections _rows = new();
    private readonly Button _move = IconButton(PopOut, "", null), _close = IconButton(Cross, "Close Show and Colours", null);
    private Panel _into;
    private bool _alone;
    private FightGraph? _graph;
    private readonly Func<GraphColors> _colors;
    private readonly Dictionary<string, Button> _swatches = [];

    /// <param name="pickColor">Opens the colour choice of a key beside what was clicked.</param>
    /// <param name="colors">The colours as they are now.</param>
    /// <param name="changed">Called after each change of the options.</param>
    /// <param name="resetRows">Puts this character's rows back as they were at first.</param>
    /// <param name="move">Moves the panel from over the chart to a window of its own, or back.</param>
    /// <param name="close">Closes the panel over the chart.</param>
    public ShowPanel(GraphOptions options, ISkillLooks looks, Action<string, FrameworkElement> pickColor, Func<GraphColors> colors, Action changed, Action resetRows, Action move, Action close)
    {
        (_options, _looks, _pickColor, _colors, _changed, _resetRows) = (options, looks, pickColor, colors, changed, resetRows);
        _into = _rows;
        Padding = new Thickness(14, 10, 6, 10);
        SetResourceReference(BackgroundProperty, "Theme.Panel");
        SetResourceReference(BorderBrushProperty, "Theme.Control");
        _move.Click += (_, _) => move();
        _close.Click += (_, _) => close();
        var title = Strong("Show and Colours", 16);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _move, _close } };
        DockPanel.SetDock(buttons, Dock.Right);
        var head = new DockPanel { Margin = new Thickness(0, 0, 8, 8), Children = { buttons, title } };
        DockPanel.SetDock(head, Dock.Top);
        Child = new DockPanel { Children = { head, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows, Focusable = false } } };
        Alone = false;
    }

    /// <summary>It fills a window of its own instead of lying over the chart.</summary>
    public bool Alone
    {
        get => _alone;
        set
        {
            _alone = value;
            Width = value ? double.NaN : 320;
            BorderThickness = new Thickness(value ? 0 : 1);
            CornerRadius = new CornerRadius(value ? 0 : 8);
            var what = value ? "Put back over the graph" : "Open in a window of its own";
            SetIcon(_move, value ? PutBack : PopOut);
            AutomationProperties.SetName(_move, what);
            _move.ToolTip = what;
            _close.Visibility = value ? Visibility.Collapsed : Visibility.Visible; // the window has its own
        }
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
        Item(GraphKeys.Damage, "Damage per Second");
        Item(GraphKeys.Total, "Total Damage");
        if (!graph.Hp.IsEmpty)
        {
            Item(GraphKeys.BossHp, "Boss HP");
        }
        Section("Shaded Times", atLeast: 2);
        // Origin is its bursts and its marks in one: here, or all of it under "Unused".
        var origin = graph.OriginSkill is { } id && graph.SkillIds.Contains(id) ? GraphKeys.Skill(id) : null;
        var kinds = graph.Bursts.Select(b => (b.Kind, Key: graph.KeyOf(b.Kind, b.Time))).Distinct().ToList();
        if (origin is not null ? !_options.IsUnused(origin) : kinds.Exists(k => k.Key == GraphKeys.Origin))
        {
            Item(GraphKeys.Origin, GraphText.Origin);
        }
        List<(string Key, string Name)> shades = [.. kinds.Where(k => k.Key != GraphKeys.Origin).OrderBy(k => k.Kind).Select(k => (k.Key, GraphText.Name(k.Kind))), (GraphKeys.NoDamage, "No Damage")];
        shades.ForEach(s => Item(s.Key, s.Name));
        var skills = graph.SkillIds.Select(id => (Key: GraphKeys.Skill(id), Name: NameOf(id))).ToList();
        var bars = graph.Bars.Select(b => (Key: GraphKeys.Buff(b.Id), Name: NameOf(b.Id))).ToList();
        DropDown("Skills", [.. skills.Where(s => s.Key != origin && !_options.IsUnused(s.Key))]);
        DropDown("Buffs and Summons", [.. bars.Where(b => !_options.IsUnused(b.Key))]);
        DropDown("Unused", [.. skills.Concat(bars).Where(t => _options.IsUnused(t.Key))]);
        var veil = new StackPanel { Margin = new Thickness(0, Apart, 12, 0), MaxWidth = 300, HorizontalAlignment = HorizontalAlignment.Left, Children = { new TextBlock { Text = "Background of Rows on the Chart" } } };
        veil.Children.Add(ColorCard.OpacityBox(_options, GraphKeys.RowVeil, "Background of Rows on the Chart", _changed));
        var reset = new Button { Content = "Reset Colours", ToolTip = "Puts all colours and opacities back as they were at first", Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        reset.Click += (_, _) =>
        {
            _options.Colors.Clear();
            _options.Opacities.Clear();
            _changed();
            Show(graph);
        };
        var rows = new Button { Content = "Reset Rows", ToolTip = "Puts this character's rows back as they were at first", Margin = new Thickness(8, 12, 0, 0) };
        rows.Click += (_, _) => _resetRows();
        veil.Children.Add(new WrapPanel { Children = { reset, rows } });
        _rows.Children.Add(veil);

        string NameOf(string? id) => _looks.Name(id, graph.Fight);
    }

    private void Section(string name, int atLeast = 1)
    {
        var text = new TextBlock { Text = name, FontSize = 12, Margin = new Thickness(0, _rows.Children.Count == 0 ? 0 : Apart, 0, 2) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _into = new Columns(atLeast) { Margin = new Thickness(0, 0, 12, 0) };
        _rows.Children.Add(text);
        _rows.Children.Add(_into);
    }

    private void Item(string key, string name) => _into.Children.Add(Line(key, name));

    /// <summary>A list that opens and closes, with how many are in it; it stays as the player left it. An empty one isn't there.</summary>
    /// <param name="name">Saved in the settings as open or not: never change it.</param>
    /// <param name="label">What it says, if not the name.</param>
    private void DropDown(string name, IReadOnlyList<(string Key, string Name)> items, string? label = null)
    {
        if (items.Count == 0)
        {
            return;
        }
        var list = new Columns { Margin = new Thickness(0, 0, 12, 0) };
        var drop = new Expander { Header = $"{label ?? name} ({items.Count})", Content = list, IsExpanded = _options.OpenLists.Contains(name), Margin = new Thickness(0, Apart, 0, 0) };
        drop.SetResourceReference(StyleProperty, "SubExpander");
        AutomationProperties.SetName(drop, label ?? name);
        drop.Expanded += (_, _) => Keep(true);
        drop.Collapsed += (_, _) => Keep(false);
        drop.Expanded += (_, _) => _rows.InvalidateMeasure(); // the columns follow what is open
        drop.Collapsed += (_, _) => _rows.InvalidateMeasure();
        foreach (var (key, called) in items)
        {
            var unused = _options.IsUnused(key);
            var use = new Button { Content = unused ? "Use" : "✕", FontSize = 12, ToolTip = unused ? "Show it in the graph again" : "Move to Unused: it is left out of the graph", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            use.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(use, $"{(unused ? "Use" : "Don't use")} {called}");
            use.Click += (_, _) =>
            {
                if (unused)
                {
                    _graph!.TakeUp(_options, key);
                }
                else
                {
                    _options.Unused.Add(key);
                }
                _changed();
                Show(_graph!);
            };
            DockPanel.SetDock(use, Dock.Right);
            var line = new DockPanel { Children = { use } };
            line.Children.Add(unused ? new TextBlock { Text = called, ToolTip = called, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } : Line(key, called));
            list.Children.Add(line);
        }
        _rows.Children.Add(drop);

        void Keep(bool open)
        {
            _ = open ? _options.OpenLists.Add(name) : _options.OpenLists.Remove(name);
            _changed();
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
            line.Children.Add(switches);
        }
        else
        {
            var graph = _graph!;
            var box = Box(name, () => graph.Shows(_options, key), v => graph.Switch(_options, key, v));
            box.ToolTip = key != GraphKeys.Origin ? name : "The bursts with Origin, and its marks under the graph";
            line.Children.Add(box);
        }
        return line;
    }

    private static bool IsBar(string key) => key == GraphKeys.Bind || GraphKeys.IsBuff(key);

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
