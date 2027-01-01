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
using MapleOverlay.Features.Common;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>The skill notifier's settings page. Its DataContext is a <see cref="SkillNotifierSettings"/>.</summary>
public partial class SkillNotifierSettingsView : UserControl, ISectionedSettingsView
{
    // The game's quickslot bar has two rows.
    private const int BarRows = 2;

    private readonly Action<WatchedSkill> _test;
    private readonly Action<WatchedSkill, string, string>? _testPart;

    /// <summary>The part open on each of the tabs that have parts: "Warn" or "Ready".</summary>
    private readonly Dictionary<string, string> _parts = new() { ["Glow"] = "Ready", ["Border"] = "Ready" };
    private readonly IQuickslots _quickslots;
    private readonly IAlertServices? _alerts;
    private readonly ICharacterData? _character;
    private readonly IAppActions _actions;
    private readonly ITemplateImages? _icons;
    private bool _fillingPresets;
    private bool _realigning;
    private bool _showingDefaults;
    private bool _showingBurst;
    private WatchedSkill? _selected;

    // Which alert's settings are open: kept when another skill is picked.
    private string _tab = "Alerts";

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
        ArrangePage();
        DataContext = settings;
        RememberForUndo();

        BarHost.Content = _quickslots.CreateSetupView();
        ShowDefaultsCards();
        ManageEffectsButton.Visibility = _alerts is null ? Visibility.Collapsed : Visibility.Visible;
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
        Unloaded += (_, _) =>
        {
            Subscribe(false);
            CloseSkillPopup();
        };
        Refresh();
    }

    private SkillNotifierSettings Settings => (SkillNotifierSettings)DataContext;

    /// <summary>The skill whose settings show under the bar; null with none watched.</summary>
    public WatchedSkill? Selected => _selected;

    public void ShowSection(string section)
    {
        if (section == ISectionedSettingsView.QuickslotBarSection)
        {
            (_realigning, _showingDefaults, _showingBurst) = (true, false, false);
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

    private void OnManageEffectsClick(object sender, RoutedEventArgs e) => _alerts?.ManageEffects();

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
        Settings.GlowColor,
        Settings.GlowOnSkipOnly,
        Settings.ScreenGlowColor,
        Settings.ScreenGlowOnSkipOnly,
        Settings.ScreenGlowIntensity,
        Settings.ScreenGlowMilliseconds,
        Settings.ScreenGlowPattern,
        Settings.ScreenGlowMotion,
        Settings.ScreenGlowMotionSpeed,
        Settings.ScreenGlowCycles,
        Settings.ScreenGlowAfter,
        Settings.ScreenGlowRampMilliseconds,
        Settings.ScreenGlowBarPercent,
        Settings.ScreenGlowRepeat,
        Settings.ScreenGlowCorners,
        Settings.ScreenGlowSizePercent,
        Settings.ScreenGlowSides,
        SecondGlow = Settings.ScreenGlowSecond.Signature(),
        Settings.ScreenGlowFadeInMilliseconds,
        Settings.ScreenGlowPatternSpeed,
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

    private void OnEditLayoutClick(object sender, RoutedEventArgs e) => _actions.EditLayout();

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Undo All Changes",
            "Put every skill, preset and default back as they were when you opened the Skill Notifier window?", "Undo All Changes"))
        {
            UndoChanges();
        }
    }

    private void OnBarChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        ShowAddButton();
        AltViewToggle.IsChecked = _showAlt;
        ShowSkillSet();
        BarSummary.Text = _quickslots.BarSummary ?? (_quickslots.IsSetUp ? $"{_quickslots.Columns} columns" : "Bar not set up");
        BarSummary.SetResourceReference(TextBlock.ForegroundProperty, _quickslots.IsSetUp ? "Theme.Muted" : "Theme.Warn");
        FillPresets();
        if (_character is not null)
        {
            CharacterText.Text = $"Skills of {_character.Name}";
            CharacterText.Visibility = Visibility.Visible;
        }

        var setup = BarHost.Content is not null && (_realigning || !_quickslots.IsSetUp);
        var elsewhere = _showingDefaults || _showingBurst;
        BarSection.Visibility = setup && !elsewhere ? Visibility.Visible : Visibility.Collapsed;
        BarDoneButton.Visibility = _quickslots.IsSetUp ? Visibility.Visible : Visibility.Collapsed;
        SkillsSection.Visibility = elsewhere ? Visibility.Collapsed : Visibility.Visible;
        BurstSection.Visibility = _showingBurst ? Visibility.Visible : Visibility.Collapsed;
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
    /// "Main" on the alternative look); none otherwise (Burst and Mini burst take no alternative look).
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
            DetailHost.MinHeight = 0;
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
        // The new page starts out short: without the old one's height a page scrolled down would jump up, then back.
        DetailHost.MinHeight = DetailHost.ActualHeight;
        DetailHost.Content = detail;
        if (LogicalTreeHelper.FindLogicalNode(detail, _tab + "Tab") is RadioButton tab)
        {
            tab.IsChecked = true;
        }
        ShowTab(detail);
        if (_selected.IsReadyCheck)
        {
            // Fixed entries: no rename or remove, and nothing to skip or to limit to a burst.
            foreach (var name in new[] { "RenameButton", "GlowWhenRow", "BorderWhenRow", "GlowResetRow", "BorderResetRow", "BorderDuringRow" })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name) is UIElement part)
                {
                    part.Visibility = Visibility.Collapsed;
                }
            }
            // The countdown takes the right column, which the banner's row otherwise reaches across.
            if (LogicalTreeHelper.FindLogicalNode(detail, "BannerHead") is UIElement head)
            {
                Grid.SetColumnSpan(head, 1);
            }
            // Only these have a cooldown to count down: each alert can also come ahead of it.
            foreach (var name in new[] { "LeadBlock", "CountdownRow", "SoundLeadRow", "TickRow", "GlowSubTabs" })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name) is UIElement part)
                {
                    part.Visibility = Visibility.Visible;
                }
            }
            // They open on the ready alert (the last of the early warning, countdown tick and ready tabs).
            foreach (var (name, shown) in new[] { ("GlowReady", true), ("GlowLeadRow", false), ("GlowAtReadyRow", true), ("GlowEarlyLook", false) })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name) is UIElement block)
                {
                    block.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            if (LogicalTreeHelper.FindLogicalNode(detail, "RemoveButton") is Button remove)
            {
                remove.ToolTip = "Lets go of its slot and turns it off. Its other settings stay for when you pick it again.";
            }
        }
        ShowLeads(detail);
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
            foreach (var name in new[] { "Alerts", "Glow", "Border" })
            {
                if (LogicalTreeHelper.FindLogicalNode(detail, name + "Panel") is UIElement panel)
                {
                    panel.Visibility = name == tab ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }
        foreach (var tab in new[] { "Alerts", "Glow", "Border" })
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
        LetGoOfHeight();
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

    /// <summary>
    /// Gives up the height kept from the skill before, except what the scroll position still needs: a shorter page would
    /// move what is on screen.
    /// </summary>
    private void LetGoOfHeight()
    {
        DependencyObject? above = DetailHost;
        while (above is not (null or ScrollViewer))
        {
            above = VisualTreeHelper.GetParent(above);
        }
        var spare = above is ScrollViewer scroller ? scroller.ScrollableHeight - scroller.VerticalOffset : double.PositiveInfinity;
        DetailHost.MinHeight = Math.Max(0, DetailHost.MinHeight - Math.Max(0, spare));
    }

    private void ShowTab(DependencyObject detail)
    {
        foreach (var name in new[] { "Alerts", "Glow", "Border" })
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
        var (tabName, label) = _tab switch { "Alerts" => ("alerts", "Alerts"), "Glow" => ("glow", "Glow"), _ => ("screen effect", "Screen Effect") };
        if (LogicalTreeHelper.FindLogicalNode(detail, "ResetTabButton") is Button reset)
        {
            reset.Content = $"Reset {label}";
            reset.ToolTip = _tab switch
            {
                "Alerts" => "This skill's early warning times, countdown and sounds back to their starting values (the on/off boxes stay)",
                "Glow" => "This skill's glow settings back to the glow defaults on the defaults page (the on/off box stays)",
                _ => "This skill's screen effect settings back to the screen effect defaults on the defaults page (the on/off box stays)",
            };
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "UndoTabButton") is Button undo)
        {
            undo.Content = $"Undo {label}";
            undo.ToolTip = $"Puts this skill's {tabName} settings back as they were when you first opened the {tabName} tab for it";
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
                ShowLeads(detail);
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
            case "Alerts":
                Settings.ResetBanner(skill);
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
            ShowLeads(detail);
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

    /// <summary>The selected skill's icon opens and closes the quickslot grid on its own: a click on a skill goes to it.</summary>
    private void OnSkillIconClick(object sender, RoutedEventArgs e)
    {
        if (SkillPopup.IsOpen)
        {
            CloseSkillPopup();
            return;
        }
        if (_quickslots.Columns < 1)
        {
            return; // no bar yet, so no grid to show
        }
        (_showAlt ? SkillPopupAlt : SkillPopupMain).IsChecked = true;
        FillGrid(SkillPopupGrid, _showAlt);
        SkillPopup.PlacementTarget = (UIElement)sender;
        SkillPopup.CustomPopupPlacementCallback = BesideIcon;
        SkillPopup.IsOpen = true;
        if (Window.GetWindow(this) is { } window)
        {
            _popupWindow = window;
            window.PreviewMouseDown += OnMouseWithPopup;
            window.PreviewMouseWheel += OnMouseWithPopup;
            window.Deactivated += OnWindowWithPopup;
            window.LocationChanged += OnWindowWithPopup;
            window.SizeChanged += OnWindowWithPopup;
        }
    }

    /// <summary>
    /// To the right of the icon, level with its top. Placement "Right" won't do: Windows' setting for right-handed menus
    /// (<see cref="SystemParameters.MenuDropAlignment"/>) turns it into left, which is outside the window.
    /// </summary>
    internal static CustomPopupPlacement[] BesideIcon(Size popup, Size icon, Point offset) =>
        [new CustomPopupPlacement(new Point(icon.Width * 1.1, 0), PopupPrimaryAxis.Horizontal)];

    // The window whose mouse and moves close the popup, while it is open. The popup's own StaysOpen="False" won't do:
    // it closes on the press on the icon, whose click then opens it again.
    private Window? _popupWindow;

    private void CloseSkillPopup()
    {
        SkillPopup.IsOpen = false;
        if (_popupWindow is { } window)
        {
            _popupWindow = null;
            window.PreviewMouseDown -= OnMouseWithPopup;
            window.PreviewMouseWheel -= OnMouseWithPopup;
            window.Deactivated -= OnWindowWithPopup;
            window.LocationChanged -= OnWindowWithPopup;
            window.SizeChanged -= OnWindowWithPopup;
        }
    }

    private void OnMouseWithPopup(object sender, MouseEventArgs e)
    {
        // The popup's own presses pass here too; the icon's click closes it itself.
        bool From(UIElement? part) => part is not null && e.OriginalSource is Visual source && (source == part || part.IsAncestorOf(source));
        if (!From(SkillPopup.Child) && (e is MouseWheelEventArgs || !From(SkillPopup.PlacementTarget)))
        {
            CloseSkillPopup();
        }
    }

    private void OnWindowWithPopup(object? sender, EventArgs e) => CloseSkillPopup();

    private void OnSkillPopupSetClick(object sender, RoutedEventArgs e) => FillGrid(SkillPopupGrid, SkillPopupAlt.IsChecked == true);

    private void FillGrid(UniformGrid grid, bool alternatives)
    {
        var columns = _quickslots.Columns;
        grid.Children.Clear();
        grid.Columns = Math.Max(1, columns);
        for (var row = 0; row < BarRows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var slot = new QuickslotSlot(row, column);
                var main = Settings.Skills.Where(s => s.Slot == slot && !s.IsAlternative).FirstOrDefault()
                    ?? Settings.ReadyChecks.FirstOrDefault(s => s.Slot == slot);
                grid.Children.Add(alternatives
                    ? AltCell(slot, Settings.Skills.FirstOrDefault(s => s.Slot == slot && s.IsAlternative), main)
                    : Cell(slot, main ?? Settings.Skills.FirstOrDefault(s => s.Slot == slot)));
            }
        }
    }

    private void DrawBar()
    {
        var columns = _quickslots.Columns;
        FillGrid(SlotGrid, _showAlt);
        if (SkillPopup.IsOpen)
        {
            FillGrid(SkillPopupGrid, SkillPopupAlt.IsChecked == true);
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
            // One on the grid has its letter there, so only the others get a chip.
            if (check.Slot is { } shown && shown.Column < _quickslots.Columns)
            {
                continue;
            }
            var picked = check.Slot is not null;
            var on = picked && check.Enabled;
            var text = new TextBlock
            {
                Text = picked ? check.Name : $"{check.Name} · Pick Slot",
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
        button.Width = button.Height = 28;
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
            if (look is not null)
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
            button.Click += (_, _) =>
            {
                CloseSkillPopup(); // the cell may be the popup's
                Select(skill);
            };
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
        if (_actions.Confirm("Clear Preset", $"Remove every skill from the preset \"{Settings.PresetName}\"?", "Clear"))
        {
            Settings.ClearPreset();
            Refresh();
        }
    }

    private void OnDeletePresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        if (_actions.Confirm("Delete Preset", $"Delete the preset \"{Settings.PresetName}\" and its skill settings?", "Delete"))
        {
            Settings.RemovePreset();
            Refresh();
        }
    }

    private void OnMoreClick(object sender, RoutedEventArgs e) => OpenToggle.Toggle(MoreButton, MoreMenu);

    private void OnDefaultsClick(object sender, RoutedEventArgs e)
    {
        if (_showingDefaults)
        {
            OnBackClick(sender, e); // a second click goes back
            return;
        }
        (_showingDefaults, _showingBurst) = (true, false);
        Refresh();
    }

    private void OnBurstSetupClick(object sender, RoutedEventArgs e)
    {
        if (_showingBurst)
        {
            OnBackClick(sender, e);
            return;
        }
        BurstSetupList.Children.Clear(); // fresh: the character's icons may have changed
        foreach (var mini in new[] { false, true })
        {
            BurstSetupList.Children.Add(new BurstOptionsView(
                mini ? "Mini Burst" : "Burst", mini ? Settings.MiniBurst : Settings.Burst, mini ? Settings.MiniBurstReady : Settings.BurstReady,
                () => BurstSettings.IconId(_character, mini), _icons, _actions, PickBurstSlotAsync, _character)
            {
                Margin = mini ? new Thickness(14, 0, 0, 0) : new Thickness(0, 0, 14, 0),
            });
        }
        (_showingDefaults, _showingBurst) = (false, true);
        Refresh();
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        (_showingDefaults, _showingBurst) = (false, false);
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
                    (skill.BorderPattern, skill.BorderMotion, skill.BorderMotionSpeed, skill.BorderRampMilliseconds, skill.BorderBarPercent, skill.BorderRepeat) = (Settings.ScreenGlowPattern, Settings.ScreenGlowMotion, Settings.ScreenGlowMotionSpeed, Settings.ScreenGlowRampMilliseconds, Settings.ScreenGlowBarPercent, Settings.ScreenGlowRepeat);
                    skill.BorderSecond.CopyFrom(Settings.ScreenGlowSecond);
                    skill.BorderCycles = Settings.ScreenGlowCycles;
                    skill.BorderAfter = Settings.ScreenGlowAfter;
                    skill.BorderPatternSpeed = Settings.ScreenGlowPatternSpeed;
                    skill.BorderCorners = Settings.ScreenGlowCorners;
                    (skill.BorderSizePercent, skill.BorderSides) = (Settings.ScreenGlowSizePercent, Settings.ScreenGlowSides);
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
                    skill.BorderFadeInMilliseconds = Settings.ScreenGlowFadeInMilliseconds;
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

    /// <summary>Adds to the side that is open: skills, or alternative looks of the skills that have none yet.</summary>
    private async void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (!_quickslots.IsSetUp)
        {
            ShowBarSetup(); // the grid has to be known first
            return;
        }
        var alternative = _showAlt; // the side it was clicked on, also if the other is opened meanwhile
        _adding = true;
        ShowAddButton();
        try
        {
            var room = SkillNotifierSettings.MaxSkills - Settings.Skills.Count;
            var before = Settings.Skills.Count;
            foreach (var picked in await PickAsync(alternative ? "Add Alternative Looks" : "Add Skills", null, adding: true, room, alternative: alternative))
            {
                Add(picked);
            }
            if (Settings.Skills.Count > before)
            {
                _selected = Settings.Skills[before]; // the first of the new ones
                _showAlt = alternative;
            }
        }
        finally
        {
            _adding = false;
            Refresh();
        }
    }

    /// <summary>The slots are being picked.</summary>
    private bool _adding;

    /// <summary>"+ Add Skill" is greyed out while nothing can be added to the open side; its tooltip says why.</summary>
    private void ShowAddButton()
    {
        var blocked = WhyNothingCanBeAdded();
        AddButton.IsEnabled = blocked is null && !_adding;
        AddButton.ToolTip = blocked ?? (_showAlt
            ? "Add an alternative look to a skill whose icon changes on the same slot (a stance or upgrade), with its own alerts and colours"
            : null);
    }

    private string? WhyNothingCanBeAdded()
    {
        if (Settings.Skills.Count >= SkillNotifierSettings.MaxSkills)
        {
            return $"This preset has {SkillNotifierSettings.MaxSkills} skills and alt skills, the most it can have.";
        }
        if (!_showAlt)
        {
            return null;
        }
        var skills = Settings.Skills.Where(s => !s.IsAlternative).ToList();
        if (skills.Count == 0)
        {
            return "Add a skill on the Skills side first.";
        }
        var open = skills.Where(s => Settings.AlternativeLookOf(s) is null).ToList();
        return open.Count == 0 ? "Every skill already has an alt look. Add a skill on the Skills side first."
            : open.All(s => s.Slot is null) ? "Pick the slot of a skill on the Skills side first."
            : null;
    }

    /// <summary>Adds the picked slot as "Skill N".</summary>
    public void Add(PickedSlot picked)
    {
        var main = Settings.OpenToAlternative(picked.Slot); // a slot with one skill takes this one as its alternative look
        if (Settings.AddSkill(null, startOff: true) is not { } skill)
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
                + "Pick while that look shows, since the picture is how the app tells the looks apart. A skill has one alternative look at most; Burst and Mini Burst take none."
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
                skill.IsAlternative ? $"Pick the Skill \"{skill.Name}\" Is an Alternative Look Of" : $"Pick the Slot of \"{skill.Name}\"",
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

    /// <summary>Picks a burst's button from its setup. Its alerts stay as they are, unlike when it is picked on the grid.</summary>
    private async Task PickBurstSlotAsync(WatchedSkill check)
    {
        if (!_quickslots.IsSetUp)
        {
            (_showingDefaults, _showingBurst) = (false, false); // the bar's setup takes the page
            ShowBarSetup();
            return;
        }
        if (await PickAsync($"Pick the Slot of \"{check.Name}\"", check.Slot, adding: false, 1, except: check) is [var picked, ..])
        {
            check.Icon = picked.Picture is { } picture ? SkillIcon.From(picture) : null;
            MoveTo(check, picked.Slot);
            Refresh();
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
        if (DetailHost.Content is DependencyObject detail
            && LogicalTreeHelper.FindLogicalNode(detail, "NameText") is TextBlock text
            && LogicalTreeHelper.FindLogicalNode(detail, "NameBox") is TextBox box)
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
            _alerts?.DefaultGlowStyle ?? GlowStyle.SoftGlow);
        (skill.GlowColor, skill.GlowOnSkipOnly) = (Settings.GlowColor, Settings.GlowOnSkipOnly);
    }

    private void OnSoundHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill, "Ready");
        }
    }

    private void OnTickHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill.TickSoundOptions, "Countdown");
        }
    }

    private void OnAlertsSwitchClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox { DataContext: WatchedSkill skill } box)
        {
            var on = box.IsChecked == true;
            (skill.ShowBanner, skill.PlaySound) = (on, on);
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

    private void OnWarnHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill.WarnSoundOptions, "Early Warning");
        }
    }

    // ---- the early warning times, one line for the banner and the sound; "Ready" is its fixed end ----

    private WatchedSkill? _leadOwner;

    private static List<int> LeadsOf(WatchedSkill skill) => [.. skill.BannerLeads.Union(skill.SoundLeads).Union(skill.SilentLeads).OrderDescending()];

    private void ShowLeads(DependencyObject detail)
    {
        if (_selected is not { IsReadyCheck: true } skill || LogicalTreeHelper.FindLogicalNode(detail, "LeadTags") is not StackPanel host)
        {
            return;
        }
        var timeline = host.Children.OfType<AlertTimeline>().FirstOrDefault() ?? LeadTimeline(host);
        if (!ReferenceEquals(_leadOwner, skill))
        {
            if (_leadOwner is not null)
            {
                _leadOwner.PropertyChanged -= OnLeadOwnerChanged;
            }
            _leadOwner = skill;
            skill.PropertyChanged += OnLeadOwnerChanged;
            timeline.Select(null);
        }
        var leads = LeadsOf(skill);
        timeline.CanAdd = leads.Count < WatchedSkill.MaxBannerLeads;
        timeline.BannerOn = t => t == 0 ? !skill.ReadyBannerOff : skill.BannerLeads.Contains(t);
        timeline.SoundOn = t => t == 0 ? !skill.ReadySoundOff : skill.SoundLeads.Contains(t);
        timeline.BannerEnabled = skill.ShowBanner;
        timeline.SoundEnabled = skill.PlaySound;
        timeline.Countdown = skill.ShowBanner || skill.TickSound ? skill.CountdownSeconds : 0;
        timeline.CountdownSound = skill.TickSound;
        timeline.SetTimes([.. leads, 0]);
    }

    private void OnLeadOwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _selected) && DetailHost.Content is DependencyObject detail)
        {
            ShowLeads(detail);
        }
    }

    // Switching a time's banner or sound keeps the time itself, also with both off.
    private static void SetLead(WatchedSkill skill, int seconds, bool banner, bool sound)
    {
        static List<int> With(List<int> times, int time, bool on) => on ? [.. times, time] : [.. times.Where(t => t != time)];
        // Held in the silent list while the two others change, so the time is never missing from all three.
        skill.SilentLeads = With(skill.SilentLeads, seconds, true);
        skill.BannerLeads = With(skill.BannerLeads, seconds, banner);
        skill.SoundLeads = With(skill.SoundLeads, seconds, sound);
        skill.SilentLeads = With(skill.SilentLeads, seconds, !banner && !sound);
    }

    private AlertTimeline LeadTimeline(StackPanel host)
    {
        var timeline = new AlertTimeline(0, WatchedSkill.MaxLeadSeconds, $"{WatchedSkill.MaxLeadSeconds} s before", "ready")
        {
            DragMin = 1,
            Fixed = 0,
            CanRemove = t => t != 0,
        };
        void Change(Func<List<int>, List<int>> change)
        {
            if (_selected is { } skill)
            {
                (skill.BannerLeads, skill.SoundLeads, skill.SilentLeads) = (change(skill.BannerLeads), change(skill.SoundLeads), change(skill.SilentLeads));
                ShowLeads(Detail);
            }
        }
        timeline.AddRequested += seconds =>
        {
            if (_selected is { } skill && seconds > 0)
            {
                SetLead(skill, seconds, banner: true, sound: true);
                ShowLeads(Detail);
            }
        };
        timeline.RemoveRequested += seconds => Change(times => [.. times.Where(t => t != seconds)]);
        timeline.Moved += (from, to) => Change(times => [.. times.Select(t => t == from ? to : t)]);
        timeline.BannerToggled += seconds =>
        {
            if (_selected is not { } skill)
            {
                return;
            }
            if (seconds == 0)
            {
                skill.ReadyBannerOff = !skill.ReadyBannerOff;
            }
            else
            {
                SetLead(skill, seconds, !skill.BannerLeads.Contains(seconds), skill.SoundLeads.Contains(seconds));
            }
            ShowLeads(Detail);
        };
        timeline.SoundToggled += seconds =>
        {
            if (_selected is not { } skill)
            {
                return;
            }
            if (seconds == 0)
            {
                skill.ReadySoundOff = !skill.ReadySoundOff;
            }
            else
            {
                SetLead(skill, seconds, skill.BannerLeads.Contains(seconds), !skill.SoundLeads.Contains(seconds));
            }
            ShowLeads(Detail);
        };
        host.Children.Add(timeline);
        return timeline;
    }

    private DependencyObject Detail => (DependencyObject)DetailHost.Content;


    private void OnBorderGlowHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateScreenGlowOptions(skill.BorderGlowOptions, Settings, skill);
            // The page's own trigger rows go into the panel's timing column.
            if (host.Content is IExtraRows panel && DetailHost.Content is DependencyObject detail
                && LogicalTreeHelper.FindLogicalNode(detail, "BorderExtras") is StackPanel extras)
            {
                foreach (var row in extras.Children.OfType<FrameworkElement>().ToList())
                {
                    extras.Children.Remove(row);
                    panel.AddRow(row);
                }
            }
        }
    }

    private void OnColorHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateColorOptions(skill, Settings, icon: skill);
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

/// <summary>Is the bound enum value the one named by the parameter (for a radio button in a group).</summary>
internal sealed class IsValueConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && string.Equals(value.ToString(), parameter as string, StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
