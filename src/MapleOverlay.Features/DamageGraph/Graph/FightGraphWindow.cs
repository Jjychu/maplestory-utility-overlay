using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// Shows a saved fight. The chart takes nearly all of the window; the quick buttons over it hide and show the lines and the
/// skills, "Show and colours" has everything else, and the table under it opens on request.
/// </summary>
internal sealed partial class FightGraphWindow : Window
{
    private readonly FightBrowser _browser;
    private readonly GraphOptions _options;
    private readonly Action<GraphOptions> _save;
    private readonly ISkillLooks _looks;
    private readonly string _character;
    private readonly FightTableView _table = new();
    private readonly TextBlock _lost = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 0, 0) };
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _older = new() { Content = "‹", ToolTip = "Older fight", MinWidth = 28 };
    private readonly Button _newer = new() { Content = "›", ToolTip = "Newer fight", MinWidth = 28, Margin = new Thickness(4, 0, 10, 0) };
    private readonly Button _whole = new() { Content = "Whole fight", ToolTip = "Zoom out all the way", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button _showButton = new() { Content = "Show and colours", Margin = new Thickness(6, 0, 0, 0) };
    private readonly WrapPanel _quick = new() { Margin = new Thickness(0, 8, 0, 4) };
    private readonly ScrollBar _scroll = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(FightGraphView.Left, 2, FightGraphView.Right, 0) };
    private readonly ShowPanel _show;
    private FightGraph? _graph;
    private GraphRows? _rows;

    /// <param name="save">Called with the options after each change.</param>
    /// <param name="character">The active character's id: a fight that doesn't say whose it is opens with its rows.</param>
    /// <param name="colorChoice">Makes the app's colour controls for one colour; null gives none.</param>
    public FightGraphWindow(
        FightBrowser browser, GraphOptions options, Action<GraphOptions> save, ISkillLooks looks, string? character = null, Func<IGlowColorChoice, IRecentColors, object?>? colorChoice = null)
    {
        (_browser, _options, _save, _looks) = (browser, options, save, looks);
        _character = character ?? "";
        Title = "Damage Graph";
        Width = 1180;
        Height = 760;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        AutomationProperties.SetName(_older, "Older fight");
        AutomationProperties.SetName(_newer, "Newer fight");

        View = new FightGraphView(looks);
        View.Moved += ShowPart;
        View.RowsChanged += KeepRows;
        _scroll.ValueChanged += (_, _) => View.From = _scroll.Value;
        _older.Click += (_, _) => Step(_browser.Older);
        _newer.Click += (_, _) => Step(_browser.Newer);
        _whole.Click += (_, _) =>
        {
            View.Look(0, double.MaxValue);
            ShowPart();
        };
        _show = new ShowPanel(options, looks, colorChoice ?? ((_, _) => null), () => Colors, () => Changed(fromPanel: true), ResetRows)
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
        };
        _showButton.Click += (_, _) => ShowOptions(_show!.Visibility != Visibility.Visible);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && View.CancelDrag())
            {
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _show.Visibility == Visibility.Visible)
            {
                ShowOptions(false);
                e.Handled = true;
            }
        };

        AddMenu(View, () => MenuAt(Mouse.GetPosition(View)));
        Content = Build();
        Refresh();
    }

    public FightGraphView View { get; }

    private GraphColors Colors => GraphColors.For(_options, TryFindResource("Theme.Text") as Brush ?? Brushes.White);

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
        if (_options.GiveColors(_graph.SkillIds))
        {
            _save(_options);
        }
        ArrangeRows();
        var still = _graph.NoDamage;
        _lost.Text = still.Count == 0
            ? "No stretch of 3 seconds or more without damage."
            : $"No damage for {GraphText.Time(still.Sum(s => s.Seconds))} in {still.Count} {(still.Count == 1 ? "stretch" : "stretches")} of 3 seconds or more.";
        _lost.Visibility = _graph.Total.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        Redraw();
        _show.Show(_graph);
        ShowPart();
    }

    /// <summary>Opens or closes "Show and colours".</summary>
    internal void ShowOptions(bool open)
    {
        _show.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open && _graph is not null)
        {
            _show.Show(_graph);
        }
    }

    private string RowsOf => _graph!.Fight.Character ?? _character;

    // What has no place yet gets one for this fight only, until the player changes a row.
    private void ArrangeRows() => _rows = new GraphRows(
        _options.Rows.GetValueOrDefault(RowsOf), _graph!.SkillIds.Select(GraphKeys.Skill), _graph.Bars.Select(b => GraphKeys.Buff(b.Id)));

    private void KeepRows()
    {
        _options.Rows[RowsOf] = [.. _rows!.All];
        _save(_options);
    }

    private void ResetRows()
    {
        _options.Rows.Remove(RowsOf);
        _save(_options);
        ArrangeRows();
        Redraw();
    }

    private void Step(Func<bool> step)
    {
        step();
        Refresh();
    }

    private void Changed(bool fromPanel = false)
    {
        _save(_options);
        if (_graph is null)
        {
            return;
        }
        Redraw();
        if (!fromPanel && _show.Visibility == Visibility.Visible)
        {
            _show.Show(_graph);
        }
    }

    private void Redraw()
    {
        View.Show(_graph!, _options, _rows!);
        ShowQuick(_graph!);
        _table.Show(_graph!, Colors);
    }

    /// <summary>Sets the scroll bar to the part of the fight that is shown; it is there only while zoomed in.</summary>
    private void ShowPart()
    {
        var from = View.From; // the bar moves the view while its limits change
        _scroll.Maximum = View.MaxFrom;
        _scroll.ViewportSize = _scroll.LargeChange = View.Shown;
        _scroll.SmallChange = View.Shown / 20;
        _scroll.Value = from;
        var zoomed = View.MaxFrom > 0;
        _scroll.Visibility = _whole.Visibility = zoomed ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement Build()
    {
        var head = new DockPanel();
        DockPanel.SetDock(_showButton, Dock.Right);
        DockPanel.SetDock(_whole, Dock.Right);
        foreach (var part in new UIElement[] { _older, _newer, _showButton, _whole, _title })
        {
            head.Children.Add(part);
        }
        _lost.SetResourceReference(StyleProperty, "Muted");
        var table = new Expander
        {
            Header = "Damage by burst", IsExpanded = _options.TableOpen, Margin = new Thickness(0, 6, 0, 0),
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 260, Content = new StackPanel { Children = { _table, _lost } } },
        };
        table.SetResourceReference(StyleProperty, "SubExpander");
        table.Expanded += (_, _) => KeepTable(true);
        table.Collapsed += (_, _) => KeepTable(false);

        var page = new DockPanel { Margin = new Thickness(12, 10, 12, 10) };
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(_quick, Dock.Top);
        DockPanel.SetDock(table, Dock.Bottom);
        DockPanel.SetDock(_scroll, Dock.Bottom);
        page.Children.Add(head);
        page.Children.Add(_quick);
        page.Children.Add(table);
        page.Children.Add(_scroll);
        page.Children.Add(new Grid { Children = { View, _show } });
        return page;
    }

    private void KeepTable(bool open)
    {
        _options.TableOpen = open;
        _save(_options);
    }

    // A button for each line and each skill used in this fight; what is hidden stays hidden in the next.
    private void ShowQuick(FightGraph graph)
    {
        var colors = Colors;
        _quick.Children.Clear();
        Chip(GraphKeys.Damage, "Damage", null, null);
        if (_options.IsShown(GraphKeys.Total))
        {
            Chip(GraphKeys.Total, "Total", null, null);
        }
        if (!graph.Hp.IsEmpty)
        {
            Chip(GraphKeys.BossHp, "Boss HP", null, null);
        }
        foreach (var id in graph.SkillIds)
        {
            Chip(GraphKeys.Skill(id), $"{_looks.Name(id, graph.Fight)}  ×{graph.Uses.Count(u => u.Id == id)}", _looks.Picture(id), id);
        }

        void Chip(string key, string text, ImageSource? picture, string? skill)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 4, Height = 14, CornerRadius = new CornerRadius(2), Background = colors.Brush(key), Margin = new Thickness(0, 0, 6, 0) });
            if (picture is not null)
            {
                row.Children.Add(new Image { Source = picture, Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) });
            }
            row.Children.Add(new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            var chip = new CheckBox { Content = row, IsChecked = _options.IsShown(key), Margin = new Thickness(0, 0, 6, 4), ToolTip = skill is null ? "Show or hide" : "Click: show or hide. Drag onto a row or the chart: move its uses there" };
            chip.SetResourceReference(StyleProperty, "Chip");
            AutomationProperties.SetName(chip, skill is null ? text : _looks.Name(skill, graph.Fight));
            chip.Click += (_, _) =>
            {
                _options.Shown[key] = chip.IsChecked == true;
                Changed();
            };
            AddMenu(chip, () => MenuFor(key));
            if (skill is not null)
            {
                chip.MouseEnter += (_, _) => View.Highlighted = skill;
                chip.MouseLeave += (_, _) => View.Highlighted = null;
                Point? pressed = null;
                chip.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(chip);
                chip.PreviewMouseMove += (_, e) =>
                {
                    if (e.LeftButton == MouseButtonState.Pressed && pressed is { } from && (e.GetPosition(chip) - from).Length > 6 && chip.IsChecked == true)
                    {
                        pressed = null;
                        View.Take(key); // takes the mouse from the button, so it isn't clicked
                        e.Handled = true;
                    }
                };
            }
            _quick.Children.Add(chip);
        }
    }
}
