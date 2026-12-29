using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What the statistics window shows.</summary>
/// <param name="CharacterName">Who the fight was recorded on; null if it isn't known any more.</param>
/// <param name="SkillIds">The skills used in the fight.</param>
/// <param name="BuffIds">The buffs seen in it.</param>
/// <param name="BossNames">The names given to bosses before.</param>
internal sealed record StatsPage(SavedFight Fight, string? CharacterName, FightStats Stats, StatChoices Choices,
    IReadOnlyList<string> SkillIds, IReadOnlyList<string> BuffIds, GraphColors Colors, IReadOnlyList<string> BossNames)
{
    public bool IsSection => Stats.Section is not null;
}

/// <summary>The numbers of the fight a graph shows, in a window of their own beside it.</summary>
internal sealed class StatsWindow : Window
{
    private const double Widest = 980;

    private readonly StatsView _view;
    private readonly Grid _root = new() { Focusable = true, FocusVisualStyle = null };
    private readonly TextBlock _name = StatsParts.Strong("", 18), _about = StatsParts.Text("", "Theme.Muted"), _read = StatsParts.Note("");
    private readonly TextBox _boss = new() { MaxLength = 40, Width = 200, ToolTip = "Which boss this was; Saved fights shows it too. Enter saves it, Esc puts the old name back." };
    private readonly Button _bosses = new() { Content = "▾", ToolTip = "Names used before", Margin = new Thickness(4, 0, 0, 0) };
    private readonly StackPanel _bossLine;
    private readonly TextBlock _section = StatsParts.Text("");
    private readonly Button _wholeFight = new() { Content = "Whole fight", ToolTip = "Show the stats of the whole fight again", Margin = new Thickness(10, 0, 0, 0) };
    private StatsPage? _page;
    private string? _bossNow;

    public StatsWindow(ISkillLooks looks)
    {
        Title = "Stats";
        (Width, Height, MinWidth, MinHeight) = (800, 820, 520, 320);
        ShowInTaskbar = false;
        _view = new StatsView(looks) { Margin = new Thickness(0, 8, 0, 0) };
        _view.Pointed += time => Pointed?.Invoke(time);
        _view.ChoicesChanged += choices => ChoicesChanged?.Invoke(choices);

        _view.SectionWanted += part => SectionChosen?.Invoke(part);
        _wholeFight.Click += (_, _) => SectionChosen?.Invoke(null);
        var sectionLine = new WrapPanel { Margin = new Thickness(0, 8, 0, 0), Children = { _section, _wholeFight } };

        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetName(_boss, "Boss");
        AutomationProperties.SetName(_bosses, "Boss names used before");
        _boss.PreviewKeyDown += BossKey;
        _boss.LostKeyboardFocus += (_, _) => KeepBoss();
        _bosses.Click += (_, _) => Menus.Open(_bosses, BossMenu());
        var boss = StatsParts.Text("Boss");
        boss.Margin = new Thickness(0, 0, 8, 0);
        _bossLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Children = { boss, _boss, _bosses } };

        var page = new StackPanel { Margin = new Thickness(16, 12, 16, 12), MaxWidth = Widest, Children = { _name, _about, _bossLine, sectionLine, _read, _view } };
        var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = page };
        GentleScroll.Attach(scroller);
        _root.Children.Add(scroller);
        Content = _root;
        PreviewMouseDown += (_, _) =>
        {
            if (_boss is { IsKeyboardFocused: true, IsMouseOver: false })
            {
                _root.Focus(); // a click on nothing in particular leaves the focus where it was
            }
        };
        Closing += (_, _) =>
        {
            KeepBoss();
            _view.LetGo();
        };
    }

    /// <summary>A stat with a time was clicked: that stretch is shown on the graph and gone to in the recording; null when it is let go.</summary>
    public event Action<Span?>? Pointed;

    /// <summary>The stats of a section alone are asked for, or of the whole fight again (null).</summary>
    public event Action<Span?>? SectionChosen;

    /// <summary>The player chose which skill is what; with all choices.</summary>
    public event Action<StatChoices>? ChoicesChanged;

    /// <summary>The player named the boss, or took its name away (null).</summary>
    public event Action<string?>? BossNamed;

    /// <summary>Shows a fight, also in place of another one or with other choices. It doesn't open the window.</summary>
    public void Show(StatsPage page)
    {
        var another = _page is null || _page.Fight.StartedUtc != page.Fight.StartedUtc;
        _page = page;
        var (kind, date) = (StatsText.Kind(page.Fight), StatsText.Date(page.Fight));
        Title = $"Stats: {kind}, {date}";
        (_name.Text, _name.ToolTip) = (kind, page.Fight.Title);
        _about.Text = page.CharacterName is { Length: > 0 } character ? $"{date}  •  Recorded on {character}" : date;
        _read.Text = StatsText.Read(page.Stats.ReadShare, page.IsSection);
        _section.Text = page.Stats.Section is { } section ? $"Only {StatsText.Between(section)} of the fight" : "For one section alone, drag over the chart with the right mouse button.";
        _section.FontWeight = page.IsSection ? FontWeights.SemiBold : FontWeights.Normal;
        _section.SetResourceReference(TextBlock.ForegroundProperty, page.IsSection ? "Theme.Accent" : "Theme.Muted");
        _wholeFight.Visibility = page.IsSection ? Visibility.Visible : Visibility.Collapsed;
        _bossLine.Visibility = page.Fight.Kind == FightKind.Boss ? Visibility.Visible : Visibility.Collapsed;
        _bosses.Visibility = page.BossNames.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // What is being typed for this fight stays.
        if (another || _bossNow != page.Fight.Boss)
        {
            _bossNow = page.Fight.Boss;
            _boss.Text = _bossNow ?? "";
        }
        _view.Show(page, another);
    }

    /// <summary>What is shown now.</summary>
    internal StatsPage? Page => _page;

    /// <summary>The names used before, to pick one from.</summary>
    internal IReadOnlyList<Control> BossMenu() =>
        [.. _page!.BossNames.Select(name => Menus.Item(name, () =>
        {
            _boss.Text = name;
            KeepBoss();
        }))];

    private void BossKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _boss.Text = _bossNow ?? "";
        }
        else if (e.Key != Key.Enter)
        {
            return;
        }
        KeepBoss();
        _root.Focus();
        e.Handled = true;
    }

    private void KeepBoss()
    {
        var wanted = string.IsNullOrWhiteSpace(_boss.Text) ? null : _boss.Text.Trim();
        if (_page?.Fight.Kind == FightKind.Boss && wanted != _bossNow)
        {
            _bossNow = wanted;
            BossNamed?.Invoke(wanted);
        }
    }
}
