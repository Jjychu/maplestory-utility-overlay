using System.Windows.Threading;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>The skill notifier's settings page. Its DataContext is a <see cref="SkillNotifierSettings"/>.</summary>
public partial class SkillNotifierSettingsView : UserControl, ISectionedSettingsView
{
    // The game's quickslot bar has two rows.
    private const int BarRows = 2;

    private readonly Action<WatchedSkill> _test;
    private readonly Action<WatchedSkill, string, string>? _testPart;

    /// <summary>The part open on each of the tabs that have parts: "Warn", "Tick" or "Ready".</summary>
    private readonly Dictionary<string, string> _parts = new() { ["Sound"] = "Ready", ["Glow"] = "Ready", ["Border"] = "Ready" };
    private readonly IQuickslots _quickslots;
    private readonly IAlertServices? _alerts;
    private readonly ICharacterData? _character;
    private readonly IAppActions _actions;
    private readonly ITemplateImages? _icons;
    private bool _fillingPresets;
    private bool _realigning;
    private bool _showingDefaults;
    private WatchedSkill? _selected;

    // Which alert's settings are open: kept when another skill is picked.
    private string _tab = "Banner";

    // What "Undo changes" goes back to: the settings as they were when this page was made (or the character switched).
    private SkillNotifierSettings _opened = new();
    private string _openedState = "";
    private int _openedLoad;
    private IDefaultsSnapshot? _openedAlerts;

    // The same per skill, by the skill itself: presets copy ids, so an id alone doesn't say which skill.
    private readonly Dictionary<WatchedSkill, WatchedSkill> _openedSkills = [];

    public SkillNotifierSettingsView(SkillNotifierSettings settings, Action<WatchedSkill> test, IQuickslots? quickslots = null,
        ICharacterData? character = null, IAlertServices? alerts = null, IAppActions? actions = null,
        ITemplateImages? icons = null, Action<WatchedSkill, string, string>? testPart = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _testPart = testPart;
        _test = test ?? throw new ArgumentNullException(nameof(test));
        _quickslots = quickslots ?? NoQuickslots.Instance;
        _alerts = alerts;
        _character = character;
        _actions = actions ?? NoAppActions.Instance;
        _icons = icons;
        InitializeComponent();
        DataContext = settings;
        RememberForUndo();

        BarHost.Content = _quickslots.CreateSetupView();
        // Where the "Boss fight rules" chip shows (Better dark's small window) the ticks open from it; elsewhere they always show.
        void UpdateBossRow() => BossFightRow.Visibility =
            BossRulesToggle.IsVisible && BossRulesToggle.IsChecked != true ? Visibility.Collapsed : Visibility.Visible;
        BossRulesToggle.Checked += (_, _) => UpdateBossRow();
        BossRulesToggle.Unchecked += (_, _) => UpdateBossRow();
        BossRulesToggle.IsVisibleChanged += (_, _) => UpdateBossRow();
        ShowDefaultsCards();
        // The App's cards don't say when they change: look again after anything is used in them.
        foreach (var used in new[] { ButtonBase.ClickEvent, RangeBase.ValueChangedEvent, Selector.SelectionChangedEvent })
        {
            SharedSection.AddHandler(used, DefaultsUsed(used), handledEventsToo: true);
        }
        // Side by side when there's room, one under the other when the window is small.
        DefaultsColumns.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged)
            {
                return;
            }
            var narrow = e.NewSize.Width < 700;
            DefaultsGap.Width = new GridLength(narrow ? 0 : 8);
            DefaultsRight.Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(GlowColumn, narrow ? 0 : 2);
            Grid.SetRow(GlowColumn, narrow ? 1 : 0);
        };
        DefaultsButton.Visibility = GlowHost.Content is null ? Visibility.Collapsed : Visibility.Visible;

        // Subscribed only while shown: the module and the App outlive every copy of this page.
        // Each time the page is shown counts as opening it: "undo all" goes back to how things were then.
        Loaded += (_, _) =>
        {
            Subscribe(false);
            Subscribe(true);
            RememberForUndo();
            Refresh();
        };
        Unloaded += (_, _) => Subscribe(false);
        Refresh();
    }

    private SkillNotifierSettings Settings => (SkillNotifierSettings)DataContext;

    /// <summary>The skill whose settings show under the bar; null with none watched.</summary>
    public WatchedSkill? Selected => _selected;

    public void ShowSection(string section)
    {
        if (section == ISectionedSettingsView.QuickslotBarSection)
        {
            (_realigning, _showingDefaults) = (true, false);
            Refresh();
            BarSection.BringIntoView();
        }
    }

    /// <summary>Shows <paramref name="skill"/>'s settings under the bar.</summary>
    public void Select(WatchedSkill? skill)
    {
        _selected = skill;
        if (skill is not null)
        {
            _showAlt = skill.IsAlternative; // the grid shows the set the skill is in
        }
        Refresh();
    }

    // The grid shows the main skills, or, with the "Alt skills" switch on, the second set: their alternative looks.
    private bool _showAlt;

    private void OnAltViewClick(object sender, RoutedEventArgs e)
    {
        _showAlt = AltViewToggle.IsChecked == true;
        // Follow to the other set: an alternative look to its main skill and back, else the first one of that set.
        if (_selected is { IsReadyCheck: false } now && now.IsAlternative != _showAlt)
        {
            _selected = (_showAlt ? Settings.AlternativeLookOf(now) : Settings.MainOf(now))
                ?? Settings.Skills.FirstOrDefault(s => s.IsAlternative == _showAlt) ?? _selected;
        }
        Refresh();
    }

    private void Subscribe(bool on)
    {
        if (on)
        {
            Settings.Skills.CollectionChanged += OnSkillsChanged;
            Settings.PropertyChanged += OnSettingsChanged;
            _quickslots.Changed += OnBarChanged;
            if (_character is not null)
            {
                _character.Changed += OnBarChanged;
            }
        }
        else
        {
            Settings.Skills.CollectionChanged -= OnSkillsChanged;
            Settings.PropertyChanged -= OnSettingsChanged;
            _quickslots.Changed -= OnBarChanged;
            if (_character is not null)
            {
                _character.Changed -= OnBarChanged;
            }
        }
    }

    private void OnSkillsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    // A skill's slot, icon or switch may have changed: the grid shows them.
    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SkillNotifierSettings.Skills) or nameof(SkillNotifierSettings.BurstReady)
            or nameof(SkillNotifierSettings.MiniBurstReady))
        {
            DrawBar();
        }
        ShowUndo();
    }

    private void ShowDefaultsCards()
    {
        GlowHost.Content = _alerts?.CreateGlowSettingsView(Settings, ApplyToAll);
        ScreenGlowHost.Content = new ScreenGlowDefaultsCard(Settings, _alerts, ApplyScreenGlowToAll);
    }

    private Delegate DefaultsUsed(RoutedEvent used)
    {
        void Look() => Dispatcher.BeginInvoke(ShowUndo);
        return used == RangeBase.ValueChangedEvent ? new RoutedPropertyChangedEventHandler<double>((_, _) => Look())
            : used == Selector.SelectionChangedEvent ? new SelectionChangedEventHandler((_, _) => Look())
            : new RoutedEventHandler((_, _) => Look());
    }

    private void RememberForUndo()
    {
        _openedAlerts = _alerts?.SnapshotDefaults();
        _opened = new SkillNotifierSettings();
        _opened.CopyFrom(Settings);
        _openedState = State();
        _openedLoad = Settings.LoadCount;
        _openedSkills.Clear();
        foreach (var skill in Settings.Skills.Concat(Settings.Presets.SelectMany(p => p.Skills)).Concat(Settings.ReadyChecks))
        {
            _openedSkills.TryAdd(skill, skill.Clone());
        }
    }

    // What the player can change; skill numbers and recent colours don't count.
    private string State() => JsonSerializer.Serialize(new
    {
        Settings.Skills,
        Settings.Presets,
        Settings.ActivePreset,
        Settings.GlowUntilUsedLimitSeconds,
        Settings.GlowColor,
        Settings.GlowOnSkipOnly,
        Settings.GlowUntilUsed,
        Settings.ScreenGlowColor,
        Settings.ScreenGlowOnSkipOnly,
        Settings.ScreenGlowIntensity,
        Settings.ScreenGlowMilliseconds,
        Settings.ScreenGlowPattern,
        Settings.ScreenGlowMotion,
        Settings.ScreenGlowMotionSpeed,
        Settings.ScreenGlowRampMilliseconds,
        Settings.ScreenGlowUntilUsed,
        Settings.ScreenGlowInBurst,
        Settings.ScreenGlowInMiniBurst,
        Settings.Burst,
        Settings.MiniBurst,
        Settings.BurstReady,
        Settings.MiniBurstReady,
        Settings.MiniBurstGapSeconds,
    });

    private void ShowUndo()
    {
        if (Settings.IsLoading)
        {
            return;
        }
        // Another character's settings were loaded: undo must never put these into them.
        if (Settings.LoadCount != _openedLoad)
        {
            RememberForUndo();
        }
        UndoButton.IsEnabled = State() != _openedState || _openedAlerts?.Changed == true;
        if (DetailHost.Content is DependencyObject detail
            && LogicalTreeHelper.FindLogicalNode(detail, "UndoSkillButton") is Button one)
        {
            one.IsEnabled = _selected is not null && _openedSkills.TryGetValue(_selected, out var was)
                && JsonSerializer.Serialize(was) != JsonSerializer.Serialize(_selected);
        }
        if (DetailHost.Content is DependencyObject open && LogicalTreeHelper.FindLogicalNode(open, "UndoTabButton") is Button tab)
        {
            tab.IsEnabled = _selected is not null && _tabBaselines.TryGetValue(_tab, out var first)
                && first.TabSignature(_tab) != _selected.TabSignature(_tab);
        }
    }

    /// <summary>
    /// Puts the selected skill back as it was when the page was opened; one added since has nothing to go back to. It
    /// keeps its slot if another skill has taken the old one meanwhile.
    /// </summary>
    public void UndoSelectedSkill()
    {
        ShowUndo(); // forgets another character's skills first
        if (_selected is not { } skill || !_openedSkills.TryGetValue(skill, out var was))
        {
            return;
        }
        var from = was.Clone();
        if (Settings.Skills.Concat(Settings.ReadyChecks).Any(other =>
            other != skill && other.Slot is not null && other.Slot == from.Slot
            && other.Id != from.AlternativeOf && other.AlternativeOf != skill.Id))
        {
            (from.Slot, from.Icon, from.AlternativeOf) = (skill.Slot, skill.Icon, skill.AlternativeOf);
        }
        skill.Restore(from);
        Refresh();
    }

    private void OnUndoSkillClick(object sender, RoutedEventArgs e) => UndoSelectedSkill();

    /// <summary>Puts the skills and presets back as they were when the page was opened.</summary>
    public void UndoChanges()
    {
        if (Settings.LoadCount != _openedLoad)
        {
            ShowUndo();
            return;
        }
        var selected = _selected?.Id;
        var next = Settings.NextSkillNumber; // skill ids are never reused
        _opened.NextSkillNumber = Math.Max(next, _opened.NextSkillNumber);
        Settings.CopyFrom(_opened);
        _openedAlerts?.Restore();
        RememberForUndo(); // the skills are new objects now
        ShowDefaultsCards();
        _selected = selected is null ? null : Settings.Find(selected);
        DetailHost.Content = null;
        Refresh();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Undo all changes",
            "Put every skill, preset and default back as they were when you opened the Skill notifier window?", "Undo all changes"))
        {
            UndoChanges();
        }
    }

    private void OnBarChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        AddButton.IsEnabled = Settings.Skills.Count < SkillNotifierSettings.MaxSkills;
        AddAltButton.IsEnabled = AddButton.IsEnabled && Settings.Skills.Any(s => Settings.AlternativeLookOf(s) is null && !s.IsAlternative);
        AltViewToggle.IsChecked = _showAlt;
        BarSummary.Text = _quickslots.BarSummary ?? (_quickslots.IsSetUp ? $"{_quickslots.Columns} columns" : "Bar not set up");
        BarSummary.SetResourceReference(TextBlock.ForegroundProperty, _quickslots.IsSetUp ? "Theme.Muted" : "Theme.Warn");
        FillPresets();
        if (_character is not null)
        {
            CharacterText.Text = $"Skills of {_character.Name}";
            CharacterText.Visibility = Visibility.Visible;
        }

        var setup = BarHost.Content is not null && (_realigning || !_quickslots.IsSetUp);
        BarSection.Visibility = setup && !_showingDefaults ? Visibility.Visible : Visibility.Collapsed;
        BarDoneButton.Visibility = _quickslots.IsSetUp ? Visibility.Visible : Visibility.Collapsed;
        SkillsSection.Visibility = _showingDefaults ? Visibility.Collapsed : Visibility.Visible;
        SharedSection.Visibility = _showingDefaults ? Visibility.Visible : Visibility.Collapsed;

        if (_selected is null || !(Settings.Skills.Contains(_selected) || Settings.ReadyChecks.Contains(_selected)))
        {
            _selected = Settings.Skills.FirstOrDefault();
        }
        ShowDetail();
        ShowLooks();
        DrawBar();
        ShowUndo();
    }

    /// <summary>
    /// Beside Test: on a skill that has a partner on its slot, a button that opens the other one ("Alt" on the main skill,
    /// "Main" on the alternative look); none otherwise. On Burst and Mini burst, a line saying they take no alternative look.
    /// </summary>
    private void ShowLooks()
    {
        if (_selected is null || DetailHost.Content is not DependencyObject detail)
        {
            return;
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "LookSwitchButton") is Button button)
        {
            var other = _selected.IsReadyCheck ? null : Settings.SiblingOf(_selected);
            button.Visibility = other is null ? Visibility.Collapsed : Visibility.Visible;
            button.Content = _selected.IsAlternative ? "Main" : "Alt";
            button.Tag = other;
            button.ToolTip = other is null ? null : _selected.IsAlternative
                ? $"Open the main skill, \"{other.Name}\""
                : $"Open the alternative look, \"{other.Name}\" (it has its own alerts)";
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "LooksRow") is StackPanel row)
        {
            row.Children.Clear();
            row.Visibility = Visibility.Collapsed;
            if (_selected.IsReadyCheck)
            {
                var note = new TextBlock
                {
                    Text = "Burst and Mini burst are fixed entries and take no alternative look.",
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0),
                };
                note.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
                row.Children.Add(note);
                row.Visibility = Visibility.Visible;
            }
        }
    }

    private void OnLookSwitchClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill other })
        {
            Select(other);
        }
    }

    private int _detailBuilt;

    // Built afresh only when the selection changes, so editing a skill doesn't rebuild the controls being used.
    private void ShowDetail()
    {
        if ((DetailHost.Content as FrameworkElement)?.DataContext == _selected)
        {
            return;
        }
        if (_selected is null)
        {
            DetailHost.Content = null;
            return;
        }
        // "Undo this skill's changes" goes back to the skill as it is now, as of this click on it.
        _openedSkills[_selected] = _selected.Clone();
        _tabBaselines.Clear();
        foreach (var key in _parts.Keys.ToList())
        {
            _parts[key] = "Ready"; // a new detail opens on the ready alert
        }
        var detail = (FrameworkElement)((DataTemplate)Resources["SkillDetail"]).LoadContent();
        RadioGroups.Scope(detail, ++_detailBuilt);
        detail.DataContext = _selected;
        DetailHost.Content = detail;
        if (LogicalTreeHelper.FindLogicalNode(detail, _tab + "Tab") is RadioButton tab)
        {
            tab.IsChecked = true;
        }
        ShowTab(detail);
        if (_selected.IsReadyCheck)
        {
            // Fixed entries: no rename or remove, and nothing to skip or to limit to a burst.
            foreach (var name in new[] { "RenameButton", "GlowWhenRow", "BorderWhenRow", "GlowResetRow", "BorderResetRow", "BorderDuringRow", "BorderBurstHosts" })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name) is UIElement part)
                {
                    part.Visibility = Visibility.Collapsed;
                }
            }
            // Only these have a cooldown to count down: each alert can also come ahead of it.
            foreach (var name in new[] { "BannerLeadRow", "SoundSubTabs", "GlowSubTabs", "BorderSubTabs" })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name) is UIElement part)
                {
                    part.Visibility = Visibility.Visible;
                }
            }
            // They open on the ready alert (the last of the early warning, countdown tick and ready tabs).
            foreach (var (name, shown) in new[] { ("ReadySoundBlock", true), ("SoundLeadRow", false), ("GlowReady", true), ("BorderReady", true), ("GlowLeadRow", false), ("BorderLeadRow", false), ("GlowAtReadyRow", true), ("BorderAtReadyRow", true), ("GlowEarlyLook", false), ("BorderEarlyLook", false) })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name) is UIElement block)
                {
                    block.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            _leadEditing["Banner"] = 0;
            _leadEditing["Sound"] = 0;
            ShowLeads(detail, "Banner");
            ShowLeads(detail, "Sound");
            if (LogicalTreeHelper.FindLogicalNode(detail, "RemoveButton") is Button remove)
            {
                remove.ToolTip = "Lets go of its slot and turns it off. Its other settings stay for when you pick it again.";
            }
            if (LogicalTreeHelper.FindLogicalNode(detail, "EditBannerButton") is Button edit)
            {
                edit.ToolTip = "Move and resize the burst banner (burst and mini burst share it)";
            }
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => KeepAlertBoxHeight(detail));
    }

    /// <summary>
    /// Keeps the whole skill page as tall as it is with the tallest of its tabs and their parts (early warning, countdown
    /// tick, ready), so switching tabs never moves what is below it. The alert box itself fits the open tab; the spare
    /// room is left empty at the bottom of the page. Each part is tried in turn and the largest height is kept.
    /// </summary>
    private void KeepAlertBoxHeight(DependencyObject detail)
    {
        if (DetailHost.Content != detail || detail is not FrameworkElement page)
        {
            return;
        }
        // A layout pass from the window down: measuring the page alone reuses its parts' old sizes after they change.
        double Measured()
        {
            page.MinHeight = 0;
            page.UpdateLayout();
            return page.DesiredSize.Height;
        }
        var tallest = 0.0;
        void Show(string tab)
        {
            foreach (var name in new[] { "Banner", "Sound", "Glow", "Border" })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name + "Panel") is UIElement panel)
                {
                    panel.Visibility = name == tab ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }
        foreach (var tab in new[] { "Banner", "Sound", "Glow", "Border" })
        {
            Show(tab);
            tallest = Math.Max(tallest, Measured());
            if (LogicalTreeHelper.FindLogicalNode(detail, tab + "SubTabs") is not Panel { Visibility: Visibility.Visible } tabs)
            {
                continue;
            }
            var radios = tabs.Children.OfType<RadioButton>().ToList();
            foreach (var radio in radios)
            {
                radio.IsChecked = true;
                tallest = Math.Max(tallest, Measured());
            }
            if (radios.Count > 0)
            {
                (radios.Find(r => r.Tag as string == "Ready") ?? radios[0]).IsChecked = true; // back to the part a detail opens on
            }
        }
        Show(_tab);
        page.MinHeight = tallest;
        page.InvalidateMeasure();
        // The measured tallest can't cover what changes with the settings (an extra row for "Until used", a collapsed
        // burst source), so the page also never gets shorter than it has been: it only grows, and only once per height.
        if (page.Tag is not "grow-only")
        {
            page.Tag = "grow-only";
            page.SizeChanged += (_, e) =>
            {
                if (e.NewSize.Height > page.MinHeight)
                {
                    page.MinHeight = e.NewSize.Height;
                }
            };
        }
    }

    private void ShowTab(DependencyObject detail)
    {
        foreach (var name in new[] { "Banner", "Sound", "Glow", "Border" })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name + "Panel") is UIElement panel)
            {
                // Collapsed: the box fits the open tab; the page keeps its height (KeepAlertBoxHeight), so nothing below moves.
                panel.Visibility = name == _tab ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        // What "Undo <tab>" goes back to: this tab as it was the first time it was opened for this skill.
        if (_selected is { } open && !_tabBaselines.ContainsKey(_tab))
        {
            _tabBaselines[_tab] = open.Clone();
        }
        var tabName = _tab switch { "Banner" => "banner", "Sound" => "sound", "Glow" => "glow", _ => "screen glow" };
        // An ordinary skill's banner has nothing of its own to undo or reset.
        var hasOptions = !(_tab == "Banner" && _selected is { IsReadyCheck: false });
        if (LogicalTreeHelper.FindLogicalNode(detail, "ResetTabButton") is Button reset)
        {
            reset.Content = $"Reset {tabName}";
            reset.ToolTip = _tab switch
            {
                "Banner" => "This skill's early warning times and countdown back to none",
                "Sound" => "This skill's sound settings back to their starting values (the on/off box stays)",
                "Glow" => "This skill's glow settings back to the glow defaults on the defaults page (the on/off box stays)",
                _ => "This skill's screen glow settings back to the screen glow defaults on the defaults page (the on/off box stays)",
            };
            reset.Visibility = hasOptions ? Visibility.Visible : Visibility.Collapsed;
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "UndoTabButton") is Button undo)
        {
            undo.Content = $"Undo {tabName}";
            undo.ToolTip = $"Puts this skill's {tabName} settings back as they were when you first opened the {tabName} tab for it";
            undo.Visibility = hasOptions ? Visibility.Visible : Visibility.Collapsed;
        }
        ShowUndo();
    }

    // One baseline per alert tab of the selected skill, made the first time the tab is shown after the skill is clicked.
    private readonly Dictionary<string, WatchedSkill> _tabBaselines = [];

    private void OnUndoTabClick(object sender, RoutedEventArgs e)
    {
        if (_selected is { } skill && _tabBaselines.TryGetValue(_tab, out var was))
        {
            skill.RestoreTab(_tab, was);
            if (DetailHost.Content is DependencyObject detail)
            {
                ShowLeads(detail, "Banner");
                ShowLeads(detail, "Sound");
            }
            ShowUndo();
        }
    }

    // The number is taken when the box is left or Enter is pressed; one that is not a number goes back to what it was.
    private void OnMiniGapKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return && sender is TextBox box)
        {
            var binding = box.GetBindingExpression(TextBox.TextProperty);
            binding?.UpdateSource();
            binding?.UpdateTarget();
            e.Handled = true;
        }
    }

    private void OnResetTabClick(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } skill)
        {
            return;
        }
        switch (_tab)
        {
            case "Banner":
                Settings.ResetBanner(skill);
                break;
            case "Sound":
                Settings.ResetSound(skill);
                break;
            case "Glow":
                ResetGlow(skill);
                break;
            default:
                Settings.ResetScreenGlow(skill);
                break;
        }
        if (DetailHost.Content is DependencyObject detail)
        {
            ShowLeads(detail, "Banner");
            ShowLeads(detail, "Sound");
        }
        ShowUndo();
    }

    /// <summary>Opens the Banners page under App, where the banner settings for every skill now live.</summary>
    private void OnBannerDefaultsClick(object sender, RoutedEventArgs e) => _actions.OpenSettingsPage(AppPages.Banners);

    private void OnAlertTabChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tab } && DetailHost.Content is DependencyObject detail)
        {
            _tab = tab;
            ShowTab(detail);
        }
    }

    // The column numbers over the grid and the row names beside it (shown by Better dark only); each is one cell wide or high.
    private void DrawBarLabels(int columns)
    {
        const double cell = 37; // a slot is 34 wide with a margin of 1.5 on each side
        ColumnLabels.Children.Clear();
        ColumnLabels.Columns = Math.Max(1, columns);
        for (var column = 0; column < columns; column++)
        {
            ColumnLabels.Children.Add(Label((column + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), cell, 18));
        }
        RowLabels.Children.Clear();
        for (var row = 0; row < BarRows; row++)
        {
            RowLabels.Children.Add(Label($"ROW {row + 1}", double.NaN, cell));
        }
    }

    private static TextBlock Label(string text, double width, double height)
    {
        var label = new TextBlock
        {
            Text = text,
            Width = width,
            Height = height,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = double.IsNaN(width) ? TextAlignment.Left : TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        label.Padding = new Thickness(0, double.IsNaN(width) ? height / 2 - 7 : 2, 0, 0);
        return label;
    }

    private void DrawBar()
    {
        var columns = _quickslots.Columns;
        SlotGrid.Children.Clear();
        SlotGrid.Columns = Math.Max(1, columns);
        DrawBarLabels(columns);
        for (var row = 0; row < BarRows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var slot = new QuickslotSlot(row, column);
                var main = Settings.Skills.Where(s => s.Slot == slot && !s.IsAlternative).FirstOrDefault()
                    ?? Settings.ReadyChecks.FirstOrDefault(s => s.Slot == slot);
                SlotGrid.Children.Add(_showAlt
                    ? AltCell(slot, Settings.Skills.FirstOrDefault(s => s.Slot == slot && s.IsAlternative), main)
                    : Cell(slot, main ?? Settings.Skills.FirstOrDefault(s => s.Slot == slot)));
            }
        }

        // Watched skills the grid can't show: their column is gone, or they were boxed before slots existed.
        OffBarList.Children.Clear();
        foreach (var skill in Settings.Skills.Where(s => s.Slot is not { } slot || slot.Column >= columns))
        {
            var button = new Button { Content = skill.Name, Tag = skill, Margin = new Thickness(0, 4, 6, 0) };
            button.SetResourceReference(StyleProperty, skill == _selected ? "Primary" : typeof(Button));
            button.Click += (_, _) => Select(skill);
            OffBarList.Children.Add(button);
        }
        OffBarSection.Visibility = OffBarList.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        DrawBurstStatus();
        NoSkillsText.Visibility = Settings.Skills.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // The burst and mini burst are blue and orange wherever they show: on the grid over their picture, and as chips under it.
    private static readonly Color BurstColor = Color.FromRgb(0x37, 0x8A, 0xDD);
    private static readonly Color MiniColor = Color.FromRgb(0xEF, 0x9F, 0x27);

    private Color ColorOf(WatchedSkill check) => check == Settings.BurstReady ? BurstColor : MiniColor;

    private static string LetterOf(bool burst) => burst ? "B" : "M";

    // A small square with the entry's letter in its colour.
    private Border Badge(WatchedSkill check, double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(3),
        Background = new SolidColorBrush(ColorOf(check)),
        Child = new TextBlock
        {
            Text = LetterOf(check == Settings.BurstReady),
            Foreground = Brushes.White,
            FontSize = size * 0.65,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

    // One chip per entry: its letter, its name and where it is. No slot yet: click to pick one. Else click to open its alerts.
    private void DrawBurstStatus()
    {
        BurstChips.Children.Clear();
        foreach (var check in Settings.ReadyChecks)
        {
            var picked = check.Slot is not null;
            var on = picked && check.Enabled;
            var text = new TextBlock
            {
                Text = picked ? check.Name : $"{check.Name} · pick slot",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
            };
            var badge = Badge(check, 18);
            if (!on)
            {
                // Not on: all grey.
                badge.Background = new SolidColorBrush(Color.FromRgb(0x6B, 0x70, 0x78));
                text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.ButtonMuted");
            }
            var chip = new Button
            {
                Tag = check,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(6, 3, 10, 3),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { badge, text } },
                ToolTip = picked ? "Open its alerts" : "Pick the one button that runs its sequence. It alerts when its cooldown ends.",
                BorderThickness = new Thickness(check == _selected ? 2 : 1),
                BorderBrush = on ? new SolidColorBrush(ColorOf(check)) : new SolidColorBrush(Color.FromRgb(0x6B, 0x70, 0x78)),
            };
            chip.Click += picked ? (_, _) => Select(check) : OnPickSlotClick;
            BurstChips.Children.Add(chip);
        }
    }

    // The second set: alternative looks where they are; the main skills they belong to stay faint, so the slots can be told.
    private Button AltCell(QuickslotSlot slot, WatchedSkill? look, WatchedSkill? main)
    {
        if (look is not null)
        {
            return Cell(slot, look);
        }
        var button = Cell(slot, null);
        button.ToolTip = $"Row {slot.Row + 1}, column {slot.Column + 1}: "
            + (main is { IsReadyCheck: false } ? $"\"{main.Name}\", no alternative look yet" : "no alternative look");
        if (main is { IsReadyCheck: false } && new SkillIconConverter().Convert(main.Icon, typeof(ImageSource), null, CultureInfo.InvariantCulture) is ImageSource source)
        {
            button.Content = new Image { Source = source, Margin = new Thickness(2), Opacity = 0.25 };
        }
        return button;
    }

    private Button Cell(QuickslotSlot slot, WatchedSkill? skill)
    {
        var look = skill is null || skill.IsReadyCheck ? null : Settings.AlternativeLookOf(skill);
        var shown = skill is not null && (skill == _selected || (look is not null && look == _selected));
        var button = new Button
        {
            Style = (Style)Resources["SlotCell"],
            Tag = skill,
            BorderThickness = new Thickness(shown ? 2 : 1),
            ToolTip = $"Row {slot.Row + 1}, column {slot.Column + 1}: " + (skill?.Name ?? "empty")
                + (look is not null ? $" and its alternative look \"{look.Name}\"" : ""),
        };
        button.SetResourceReference(Control.BackgroundProperty, "Theme.Bg");
        button.SetResourceReference(Control.ForegroundProperty, "Theme.Text");
        button.SetResourceReference(
            Control.BorderBrushProperty,
            skill is null ? "Theme.Line" : shown ? "Theme.Accent" : "Theme.Control");
        System.Windows.Automation.AutomationProperties.SetName(button, (string)button.ToolTip);
        if (skill is not null)
        {
            button.Opacity = skill.Enabled ? 1 : 0.4;
            var picture = new SkillIconConverter().Convert(skill.Icon, typeof(ImageSource), null, CultureInfo.InvariantCulture);
            UIElement content = picture is ImageSource source
                ? new Image { Source = source, Margin = new Thickness(2) }
                : new TextBlock
                {
                    Text = skill.Name.Length > 2 ? skill.Name[..2] : skill.Name,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            if (look is not null && !_showAlt)
            {
                // Two skills on the slot: the alternative look's picture sits small in the corner of the main one's.
                var corner = new Border
                {
                    Width = 14,
                    Height = 14,
                    CornerRadius = new CornerRadius(2),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 1, 1),
                    BorderThickness = new Thickness(1),
                    Opacity = look.Enabled ? 1 : 0.5,
                    Child = new Image
                    {
                        Source = new SkillIconConverter().Convert(look.Icon, typeof(ImageSource), null, CultureInfo.InvariantCulture) as ImageSource,
                    },
                };
                corner.SetResourceReference(Border.BackgroundProperty, "Theme.Bg");
                corner.SetResourceReference(Border.BorderBrushProperty, "Theme.Accent");
                content = new Grid { Children = { content, corner } };
            }
            if (skill.IsReadyCheck)
            {
                // The burst and mini burst: their picture with their letter in the corner.
                var badge = Badge(skill, 14);
                badge.HorizontalAlignment = HorizontalAlignment.Right;
                badge.VerticalAlignment = VerticalAlignment.Bottom;
                badge.Margin = new Thickness(0, 0, 1, 1);
                content = new Grid { Children = { content, badge } };
            }
            button.Content = content;
            button.Click += (_, _) => Select(skill);
        }
        else
        {
            // Empty slots only show where the bar is: skills are added with "+ Add skill".
            button.IsHitTestVisible = false;
            button.Focusable = false;
        }
        return button;
    }

    private void FillPresets()
    {
        _fillingPresets = true;
        try
        {
            PresetBox.ItemsSource = Settings.Presets.Select(p => p.Name).ToList();
            PresetBox.SelectedIndex = Settings.ActivePreset;
            AddPresetButton.IsEnabled = Settings.Presets.Count < SkillNotifierSettings.MaxPresets;
            DeletePresetButton.IsEnabled = Settings.Presets.Count > 1;
            ClearPresetButton.IsEnabled = Settings.Skills.Count > 0;
        }
        finally
        {
            _fillingPresets = false;
        }
    }

    private void OnPresetSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_fillingPresets && PresetBox.SelectedIndex >= 0)
        {
            Settings.SelectPreset(PresetBox.SelectedIndex);
            Refresh();
        }
    }

    private void OnAddPresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        Settings.AddPreset();
        Refresh();
    }

    private void OnClearPresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        if (_actions.Confirm("Clear preset", $"Remove every skill from the preset \"{Settings.PresetName}\"?", "Clear"))
        {
            Settings.ClearPreset();
            Refresh();
        }
    }

    private void OnDeletePresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        if (_actions.Confirm("Delete preset", $"Delete the preset \"{Settings.PresetName}\" and its skill settings?", "Delete"))
        {
            Settings.RemovePreset();
            Refresh();
        }
    }

    private void OnMoreClick(object sender, RoutedEventArgs e) => MoreMenu.IsOpen = !MoreMenu.IsOpen;

    private void OnDefaultsClick(object sender, RoutedEventArgs e)
    {
        _showingDefaults = true;
        Refresh();
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        _showingDefaults = false;
        Refresh();
    }

    private void OnRealignClick(object sender, RoutedEventArgs e)
    {
        ShowBarSetup();
    }

    private void OnBarDoneClick(object sender, RoutedEventArgs e)
    {
        _realigning = false;
        Refresh();
    }

    private void OnRenamePresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        PresetNameBox.Text = Settings.PresetName;
        PresetNameBox.Visibility = Visibility.Visible;
        PresetBox.Visibility = Visibility.Hidden;
        PresetNameBox.Focus();
        PresetNameBox.SelectAll();
    }

    private void OnPresetNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            EndPresetRename();
            e.Handled = true;
        }
    }

    private void OnPresetNameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndPresetRename();

    private void EndPresetRename()
    {
        if (PresetNameBox.Visibility != Visibility.Visible)
        {
            return;
        }
        PresetNameBox.Visibility = Visibility.Collapsed;
        PresetBox.Visibility = Visibility.Visible;
        Settings.PresetName = PresetNameBox.Text;
        FillPresets();
    }

    /// <summary>Copies one of the glow settings at the top to every skill on the page.</summary>
    public void ApplyToAll(GlowSetting setting)
    {
        var shared = _alerts?.GlowDefaults ?? GlowTuning.From(new AlertSettings());
        var style = _alerts?.DefaultGlowStyle ?? GlowStyle.SoftGlow;
        foreach (var skill in Settings.Skills.ToList())
        {
            switch (setting)
            {
                case GlowSetting.Style:
                    (skill.GlowStyle, skill.GlowSpeedPercent) = (style, shared.SpeedPercent);
                    break;
                case GlowSetting.Length:
                    skill.GlowMilliseconds = shared.Milliseconds;
                    break;
                case GlowSetting.Strength:
                    skill.GlowIntensity = shared.Intensity;
                    break;
                case GlowSetting.FadeWhenUsed:
                    skill.GlowStopFadeMilliseconds = shared.StopFadeMilliseconds;
                    break;
                case GlowSetting.Color:
                    skill.GlowColor = Settings.GlowColor;
                    break;
                case GlowSetting.GlowWhen:
                    skill.GlowOnSkipOnly = Settings.GlowOnSkipOnly;
                    break;
                case GlowSetting.Stops:
                    skill.GlowUntilUsed = Settings.GlowUntilUsed;
                    break;
                case GlowSetting.Limit:
                    skill.GlowUntilUsedSeconds = Settings.GlowUntilUsedLimitSeconds;
                    break;
            }
        }
    }


    /// <summary>Copies one of the screen glow defaults to every skill on the page.</summary>
    internal void ApplyScreenGlowToAll(ScreenGlowSetting setting)
    {
        foreach (var skill in Settings.Skills.ToList())
        {
            switch (setting)
            {
                case ScreenGlowSetting.Color:
                    skill.BorderColor = Settings.ScreenGlowColor;
                    break;
                case ScreenGlowSetting.Look:
                    (skill.BorderPattern, skill.BorderMotion, skill.BorderMotionSpeed, skill.BorderRampMilliseconds) = (Settings.ScreenGlowPattern, Settings.ScreenGlowMotion, Settings.ScreenGlowMotionSpeed, Settings.ScreenGlowRampMilliseconds);
                    break;
                case ScreenGlowSetting.Lasts:
                    skill.BorderUntilUsed = Settings.ScreenGlowUntilUsed;
                    break;
                case ScreenGlowSetting.AtMost:
                    skill.BorderUntilUsedSeconds = Settings.ScreenGlowUntilUsedSeconds;
                    break;
                case ScreenGlowSetting.When:
                    skill.BorderOnSkipOnly = Settings.ScreenGlowOnSkipOnly;
                    break;
                case ScreenGlowSetting.Length:
                    skill.BorderMilliseconds = Settings.ScreenGlowMilliseconds;
                    break;
                case ScreenGlowSetting.Strength:
                    skill.BorderIntensity = Settings.ScreenGlowIntensity;
                    break;
                case ScreenGlowSetting.Fade:
                    skill.BorderFadeMilliseconds = Settings.ScreenGlowFadeMilliseconds;
                    break;
                case ScreenGlowSetting.During:
                    (skill.BorderInBurst, skill.BorderInMiniBurst) = (Settings.ScreenGlowInBurst, Settings.ScreenGlowInMiniBurst);
                    break;
            }
        }
    }

    private void OnBorderPatternClick(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string name, DataContext: WatchedSkill skill } && Enum.TryParse<ScreenGlowPattern>(name, out var pattern))
        {
            skill.BorderPattern = pattern;
        }
    }

    private async void OnAddAltClick(object sender, RoutedEventArgs e)
    {
        if (!_quickslots.IsSetUp)
        {
            ShowBarSetup();
            return;
        }
        AddAltButton.IsEnabled = false;
        try
        {
            var room = SkillNotifierSettings.MaxSkills - Settings.Skills.Count;
            var before = Settings.Skills.Count;
            foreach (var picked in await PickAsync("Add alternative looks", null, adding: true, room, alternative: true))
            {
                Add(picked);
            }
            if (Settings.Skills.Count > before)
            {
                _selected = Settings.Skills[before];
                _showAlt = true; // the alt skills' own grid
            }
        }
        finally
        {
            Refresh();
        }
    }

    private async void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (!_quickslots.IsSetUp)
        {
            ShowBarSetup(); // the grid has to be known first
            return;
        }
        AddButton.IsEnabled = false;
        try
        {
            var room = SkillNotifierSettings.MaxSkills - Settings.Skills.Count;
            var before = Settings.Skills.Count;
            foreach (var picked in await PickAsync("Add skills", null, adding: true, room))
            {
                Add(picked);
            }
            if (Settings.Skills.Count > before)
            {
                _selected = Settings.Skills[before]; // the first of the new ones
            }
        }
        finally
        {
            Refresh();
        }
    }

    /// <summary>Adds the picked slot as "Skill N".</summary>
    internal void Add(PickedSlot picked)
    {
        var main = Settings.OpenToAlternative(picked.Slot); // a slot with one skill takes this one as its alternative look
        if (Settings.AddSkill(null) is not { } skill)
        {
            return;
        }
        skill.Name = main is null
            ? $"{WatchedSkill.DefaultName} {skill.Id[SkillNotifierSettings.IdPrefix.Length..]}"
            : $"{main.Name} (alt look)";
        skill.Icon = picked.Picture is { } picture ? SkillIcon.From(picture) : null;
        skill.AlternativeOf = main?.Id;
        skill.Slot = picked.Slot;
    }

    private void ShowBarSetup()
    {
        if (BarHost.Content is not null)
        {
            ShowSection(ISectionedSettingsView.QuickslotBarSection);
        }
        else
        {
            _quickslots.ShowSetup();
        }
    }

    /// <summary>
    /// The slot picker. Skills go on empty slots; an alternative look (<paramref name="alternative"/>) only on a slot that
    /// has a main skill with no alternative look yet, which is the only kind of slot offered then (marked "alt"). Burst and
    /// Mini burst are fixed entries and take no alternative look.
    /// </summary>
    private Task<IReadOnlyList<PickedSlot>> PickAsync(
        string title, QuickslotSlot? current, bool adding, int room, WatchedSkill? except = null, bool alternative = false)
    {
        // The skill's own slot isn't taken: it is shown as the current choice, so it can be seen and kept. A main skill
        // takes its alternative look along when it moves, so the two are not "others" to each other then.
        var moving = new List<WatchedSkill>();
        if (except is not null)
        {
            moving.Add(except);
            if (Settings.AlternativeLookOf(except) is { } carried)
            {
                moving.Add(carried);
            }
        }
        var others = Settings.Skills.Concat(Settings.ReadyChecks).Where(s => !moving.Contains(s) && s.Slot is not null).ToList();
        var occupied = others.Select(s => s.Slot!.Value).ToHashSet();
        var looks = new Dictionary<QuickslotSlot, string>();
        if (alternative)
        {
            foreach (var group in others.GroupBy(s => s.Slot!.Value))
            {
                if (group.ToList() is [{ IsReadyCheck: false, IsAlternative: false } only] && Settings.AlternativeLookOf(only) is null)
                {
                    looks[group.Key] = only.Name;
                }
            }
        }
        var full = alternative ? Enumerable.Range(0, BarRows)
            .SelectMany(row => Enumerable.Range(0, _quickslots.Columns).Select(col => new QuickslotSlot(row, col)))
            .Where(slot => !looks.ContainsKey(slot)).ToHashSet() : occupied;
        var hint = alternative
            ? "Click the skills whose icon changes (marked \"alt\"): each gets an alternative look, with its own alerts. "
                + "Pick while that look shows, since the picture is how the app tells the looks apart. A skill has one alternative look at most; Burst and Mini burst take none."
            : (adding ? "Click every skill you want to watch." : "Click the skill's slot.")
                + " The picture becomes the banner icon, so pick while the skill is ready.";
        return _quickslots.PickSlotsAsync(new SlotPickRequest(
            title, hint, full, current, adding, room, looks,
            alternative ? "no skill here, or it already has an alternative look" : "already watched"));
    }

    private void OnChangeImageClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            skill.UsesCalibratedPicture = true;
            // Opens calibration on this picture: record the game, then box it. It shows here once it is saved.
            _actions.Calibrate(
                BurstSettings.PictureId(_character, skill.Id == SkillNotifierSettings.MiniBurstReadyId), redraw: skill.HasDisplayIcon);
        }
    }

    private void OnUseSlotImageClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            skill.UsesCalibratedPicture = false;
            skill.DisplayIcon = null;
        }
    }

    private async void OnPickSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: WatchedSkill skill } button)
        {
            return;
        }
        if (!_quickslots.IsSetUp)
        {
            ShowBarSetup();
            return;
        }
        button.IsEnabled = false;
        try
        {
            if (await PickAsync(
                skill.IsAlternative ? $"Pick the skill \"{skill.Name}\" is an alternative look of" : $"Pick the slot of \"{skill.Name}\"",
                skill.Slot, adding: false, 1, except: skill, alternative: skill.IsAlternative) is [var picked, ..])
            {
                skill.Icon = picked.Picture is { } picture ? SkillIcon.From(picture) : null;
                MoveTo(skill, picked.Slot);
                if (skill.IsReadyCheck)
                {
                    skill.Enabled = true; // picking the button is turning the alert on
                }
                _selected = skill;
                Refresh();
            }
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    /// <summary>
    /// Puts <paramref name="skill"/> on a slot. On a slot with one skill it becomes that skill's alternative look; on an
    /// empty slot it stands alone (an alternative look moved there becomes a skill of its own); a skill with an alternative
    /// look takes it along (the alternative follows its main skill's slot).
    /// </summary>
    private void MoveTo(WatchedSkill skill, QuickslotSlot slot)
    {
        var main = skill.IsReadyCheck ? null : Settings.OpenToAlternative(slot, skill);
        skill.AlternativeOf = main is not null && (skill.IsAlternative || Settings.AlternativeLookOf(skill) is null) ? main.Id : null;
        skill.Slot = slot;
    }

    private void OnPreviewHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateGlowPreview(skill);
        }
    }

    private void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Parent: Panel row }
            && row.Children.OfType<Grid>().FirstOrDefault() is { } grid
            && grid.Children is [TextBlock text, TextBox box])
        {
            text.Visibility = Visibility.Collapsed;
            box.Visibility = Visibility.Visible;
            box.Focus();
            box.SelectAll();
        }
    }

    private void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box)
        {
            EndRename(box);
            e.Handled = true;
        }
    }

    private void OnNameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndRename((TextBox)sender);

    private static void EndRename(TextBox box)
    {
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
        box.Visibility = Visibility.Collapsed;
        if (box.Parent is Grid { Children: [TextBlock text, ..] })
        {
            text.Visibility = Visibility.Visible;
        }
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: WatchedSkill skill })
        {
            return;
        }
        if (skill.IsReadyCheck)
        {
            // Burst and Mini burst can't be taken out of the list: removing one lets go of its slot and turns it off.
            // Its other settings stay for when it is picked again.
            skill.Enabled = false;
            skill.Slot = null;
            skill.Icon = null;
            skill.DisplayIcon = null;
            skill.UsesCalibratedPicture = false;
            Select(null);
            return;
        }
        Settings.RemoveSkill(skill);
    }

    private void OnTestClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            // Only the tab that is open, and for Burst and Mini burst only the part of it that is open.
            if (_testPart is not null)
            {
                _testPart(skill, _tab, skill.IsReadyCheck && _parts.TryGetValue(_tab, out var part) ? part : "Ready");
            }
            else
            {
                _test(skill);
            }
        }
    }

    /// <summary>Copies the glow defaults again, colour included.</summary>
    private void ResetGlow(WatchedSkill skill)
    {
        skill.UseGlowDefaults(
            _alerts?.GlowDefaults ?? GlowTuning.From(new AlertSettings()),
            _alerts?.DefaultGlowStyle ?? GlowStyle.SoftGlow,
            Settings.GlowUntilUsedLimitSeconds);
        (skill.GlowColor, skill.GlowOnSkipOnly, skill.GlowUntilUsed) =
            (Settings.GlowColor, Settings.GlowOnSkipOnly, Settings.GlowUntilUsed);
    }

    private void OnSoundHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill);
        }
    }

    private void OnTickHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill.TickSoundOptions);
        }
    }

    // Burst and Mini burst only: the sound tab is long, so its three parts take turns.
    private void OnSoundSubChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string part } && DetailHost.Content is DependencyObject detail)
        {
            _parts["Sound"] = part;
            foreach (var (name, shows) in new[] { ("ReadySoundBlock", "Ready"), ("SoundLeadRow", "Warn"), ("TickRow", "Tick") })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name) is UIElement block)
                {
                    block.Visibility = part == shows ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }
    }

    // Burst and Mini burst: the glow and screen glow tabs split into the early warning and the ready glow.
    private void OnGlowSubChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string part, GroupName: string group } && DetailHost.Content is DependencyObject detail)
        {
            var prefix = group.StartsWith("glow-sub", StringComparison.Ordinal) ? "Glow" : "Border"; // the scoping renames the group
            _parts[prefix] = part;
            if (LogicalTreeHelper.FindLogicalNode(detail, prefix + "LeadRow") is UIElement lead)
            {
                lead.Visibility = part == "Warn" ? Visibility.Visible : Visibility.Collapsed;
            }
            if (LogicalTreeHelper.FindLogicalNode(detail, prefix + "EarlyLook") is UIElement look)
            {
                look.Visibility = part == "Warn" ? Visibility.Visible : Visibility.Collapsed;
            }
            if (LogicalTreeHelper.FindLogicalNode(detail, prefix + "Ready") is UIElement ready)
            {
                ready.Visibility = part == "Warn" ? Visibility.Collapsed : Visibility.Visible;
            }
        }
    }

    private void OnGoToBannerClick(object sender, RoutedEventArgs e)
    {
        if (DetailHost.Content is DependencyObject detail
            && LogicalTreeHelper.FindLogicalNode(detail, "BannerTab") is RadioButton tab)
        {
            tab.IsChecked = true;
        }
    }

    private void OnWarnHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill.WarnSoundOptions);
        }
    }

    // ---- early warning times of the banner and the sound, as tags with one slider for the open one ----

    private readonly Dictionary<string, int> _leadEditing = new() { ["Banner"] = 0, ["Sound"] = 0 }; // the open tag's seconds, 0: none
    private bool _fillingLead;

    private static List<int> LeadsOf(WatchedSkill skill, string kind) => kind == "Banner" ? skill.BannerLeads : skill.SoundLeads;

    private static void SetLeads(WatchedSkill skill, string kind, List<int> leads)
    {
        if (kind == "Banner")
        {
            skill.BannerLeads = leads;
        }
        else
        {
            skill.SoundLeads = leads;
        }
    }

    private void ShowLeads(DependencyObject detail, string kind)
    {
        if (_selected is not { } skill
            || LogicalTreeHelper.FindLogicalNode(detail, kind + "LeadTags") is not WrapPanel tags)
        {
            return;
        }
        tags.Children.Clear();
        var leads = LeadsOf(skill, kind);
        if (!leads.Contains(_leadEditing[kind]))
        {
            _leadEditing[kind] = 0;
        }
        foreach (var seconds in leads)
        {
            var tag = new Button { Content = $"{seconds} s before", Padding = new Thickness(10, 2, 10, 3), ToolTip = "Change this time" };
            if (seconds == _leadEditing[kind])
            {
                tag.SetResourceReference(StyleProperty, "Primary");
                tag.Padding = new Thickness(10, 2, 10, 3);
            }
            var at = seconds;
            tag.Click += (_, _) =>
            {
                _leadEditing[kind] = _leadEditing[kind] == at ? 0 : at;
                ShowLeads(detail, kind);
            };
            var remove = new Button { Content = "×", ToolTip = "Remove this time", Margin = new Thickness(2, 0, 0, 0) };
            remove.SetResourceReference(StyleProperty, "Plain");
            remove.Click += (_, _) =>
            {
                SetLeads(skill, kind, [.. LeadsOf(skill, kind).Where(t => t != at)]);
                _leadEditing[kind] = 0;
                ShowLeads(detail, kind);
            };
            tags.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 4), Children = { tag, remove },
            });
        }
        var add = new Button
        {
            Content = "+ Time", Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 0, 4),
            IsEnabled = leads.Count < WatchedSkill.MaxBannerLeads,
        };
        add.Click += (_, _) =>
        {
            var current = LeadsOf(skill, kind);
            var next = new[] { 30, 20, 10, 5, 3, 2, 1 }.FirstOrDefault(t => !current.Contains(t));
            next = next == 0 ? 1 : next;
            SetLeads(skill, kind, [.. current, next]);
            _leadEditing[kind] = next;
            ShowLeads(detail, kind);
        };
        tags.Children.Add(add);

        if (LogicalTreeHelper.FindLogicalNode(detail, kind + "LeadEditor") is UIElement editor)
        {
            editor.Visibility = _leadEditing[kind] == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_leadEditing[kind] != 0
            && LogicalTreeHelper.FindLogicalNode(detail, kind + "LeadSlider") is Slider slider
            && LogicalTreeHelper.FindLogicalNode(detail, kind + "LeadText") is TextBlock text)
        {
            _fillingLead = true;
            slider.Value = _leadEditing[kind];
            _fillingLead = false;
            text.Text = $"{_leadEditing[kind]} s";
        }
    }

    private void OnLeadSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is not Slider { Tag: string kind } || _fillingLead || _selected is not { } skill
            || _leadEditing[kind] == 0 || DetailHost.Content is not FrameworkElement detail)
        {
            return;
        }
        var seconds = (int)e.NewValue;
        var leads = LeadsOf(skill, kind);
        if (seconds == _leadEditing[kind] || leads.Contains(seconds))
        {
            return; // another tag already has that time
        }
        var old = _leadEditing[kind];
        SetLeads(skill, kind, [.. leads.Select(t => t == old ? seconds : t)]);
        _leadEditing[kind] = seconds;
        ShowLeads(detail, kind);
    }

    private void OnBorderColorHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateColorOptions(skill.BorderColorOptions, Settings);
        }
    }

    private void OnEditBannerClick(object sender, RoutedEventArgs e) => _actions.EditLayout();

    private void OnBurstHostLoaded(object sender, RoutedEventArgs e) => FillBurstHost(sender, mini: false);

    private void OnMiniBurstHostLoaded(object sender, RoutedEventArgs e) => FillBurstHost(sender, mini: true);

    private void FillBurstHost(object sender, bool mini)
    {
        if (sender is ContentControl { Content: null } host)
        {
            host.Content = new BurstOptionsView(
                mini ? "Mini burst" : "Burst", mini ? Settings.MiniBurst : Settings.Burst,
                BurstSettings.IconId(_character, mini), _icons, _actions);
        }
    }

    private void OnColorHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateColorOptions(skill, Settings);
        }
    }
}

/// <summary>For choosing one of an enum's values with radio buttons: true when the value is the one named by the parameter.</summary>
internal sealed class EnumIsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && parameter is string name && value.ToString() == name;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string name && targetType.IsEnum ? Enum.Parse(targetType, name) : Binding.DoNothing;
}

/// <summary>The other side of a two-way choice; with the parameter "Visibility", visible while the value is false.</summary>
internal sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        parameter is "Visibility" ? (value is true ? Visibility.Collapsed : Visibility.Visible) : value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>The mini burst's wait (an int, or a slider's value) as text: "Off" at 0, else the seconds.</summary>
public sealed class WaitLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        WholeNumber(value) is int seconds and > 0 ? $"{seconds} s" : "Off";

    /// <summary>An int, or a slider's double rounded to the nearest whole number; null for anything else.</summary>
    public static int? WholeNumber(object? value) => value switch
    {
        int whole => whole,
        double number when double.IsFinite(number) => (int)Math.Round(number),
        _ => null,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Is the bound enum value the one named by the parameter (for a radio button in a group).</summary>
internal sealed class IsValueConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && string.Equals(value.ToString(), parameter as string, StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>A length in milliseconds (an int, or a slider's value) as seconds with one decimal ("1.5 s").</summary>
public sealed class SecondsLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        WaitLabelConverter.WholeNumber(value) is int ms ? $"{ms / 1000.0:0.0} s" : "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// A skill's glow in one sentence, for Better dark's "glow rule" bar: when it glows (every time, or after a skip) and how
/// long (until the skill is used, up to a limit, or a set time). Inputs: skip only, until used, the until-used limit in
/// seconds, the set time in milliseconds.
/// </summary>
public sealed class GlowRuleConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 4 || values[0] is not bool skipOnly || values[1] is not bool untilUsed
            || values[2] is not int limit || values[3] is not int milliseconds)
        {
            return "";
        }
        var when = skipOnly ? "only after a skip" : "every time";
        return untilUsed
            ? string.Create(culture, $"Glows {when} until used, up to {limit} s.")
            : string.Create(culture, $"Glows {when} for {milliseconds / 1000.0:0.0} s.");
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
