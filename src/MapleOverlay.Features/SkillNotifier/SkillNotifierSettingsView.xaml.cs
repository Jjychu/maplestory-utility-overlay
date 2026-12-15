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
        ITemplateImages? icons = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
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
            Grid.SetColumn(GlowHost, narrow ? 0 : 2);
            Grid.SetRow(GlowHost, narrow ? 1 : 0);
        };
        DefaultsButton.Visibility = BannerHost.Content is null && GlowHost.Content is null ? Visibility.Collapsed : Visibility.Visible;

        // Subscribed only while shown: the module and the App outlive every copy of this page.
        Loaded += (_, _) =>
        {
            Subscribe(false);
            Subscribe(true);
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
        if (e.PropertyName == nameof(SkillNotifierSettings.Skills))
        {
            DrawBar();
        }
        ShowUndo();
    }

    private void ShowDefaultsCards()
    {
        BannerHost.Content = _alerts?.CreateBannerSettingsView();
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
        foreach (var skill in Settings.Skills.Concat(Settings.Presets.SelectMany(p => p.Skills)))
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
        Settings.Burst,
        Settings.MiniBurst,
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
        if (Settings.Skills.Any(other => other != skill && other.Slot is not null && other.Slot == from.Slot))
        {
            (from.Slot, from.Icon) = (skill.Slot, skill.Icon);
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
            "Put every skill, preset and default back as they were when you opened this window?", "Undo all changes"))
        {
            UndoChanges();
        }
    }

    private void OnBarChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        AddButton.IsEnabled = Settings.Skills.Count < SkillNotifierSettings.MaxSkills;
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

        if (_selected is null || !Settings.Skills.Contains(_selected))
        {
            _selected = Settings.Skills.FirstOrDefault();
        }
        ShowDetail();
        DrawBar();
        ShowUndo();
    }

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
        var detail = (FrameworkElement)((DataTemplate)Resources["SkillDetail"]).LoadContent();
        detail.DataContext = _selected;
        DetailHost.Content = detail;
        if (LogicalTreeHelper.FindLogicalNode(detail, _tab + "Tab") is RadioButton tab)
        {
            tab.IsChecked = true;
        }
        ShowTab(detail);
    }

    private void ShowTab(DependencyObject detail)
    {
        foreach (var name in new[] { "Banner", "Sound", "Glow", "Border" })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name + "Panel") is UIElement panel)
            {
                // Hidden, not collapsed: the box stays as tall as the tallest of the four, so switching doesn't move things.
                panel.Visibility = name == _tab ? Visibility.Visible : Visibility.Hidden;
            }
        }
    }

    private void OnAlertTabChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tab } && DetailHost.Content is DependencyObject detail)
        {
            _tab = tab;
            ShowTab(detail);
        }
    }

    private void DrawBar()
    {
        var columns = _quickslots.Columns;
        SlotGrid.Children.Clear();
        SlotGrid.Columns = Math.Max(1, columns);
        for (var row = 0; row < BarRows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var slot = new QuickslotSlot(row, column);
                SlotGrid.Children.Add(Cell(slot, Settings.Skills.FirstOrDefault(s => s.Slot == slot)));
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
        NoSkillsText.Visibility = Settings.Skills.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private Button Cell(QuickslotSlot slot, WatchedSkill? skill)
    {
        var button = new Button
        {
            Style = (Style)Resources["SlotCell"],
            Tag = skill,
            BorderThickness = new Thickness(skill is not null && skill == _selected ? 2 : 1),
            ToolTip = $"Row {slot.Row + 1}, column {slot.Column + 1}: " + (skill?.Name ?? "click to add a skill"),
        };
        button.SetResourceReference(Control.BackgroundProperty, "Theme.Bg");
        button.SetResourceReference(Control.ForegroundProperty, "Theme.Text");
        button.SetResourceReference(
            Control.BorderBrushProperty,
            skill is null ? "Theme.Line" : skill == _selected ? "Theme.Accent" : "Theme.Control");
        System.Windows.Automation.AutomationProperties.SetName(button, (string)button.ToolTip);
        if (skill is not null)
        {
            button.Opacity = skill.Enabled ? 1 : 0.4;
            var picture = new SkillIconConverter().Convert(skill.Icon, typeof(ImageSource), null, CultureInfo.InvariantCulture);
            button.Content = picture is ImageSource source
                ? new Image { Source = source, Margin = new Thickness(2) }
                : new TextBlock
                {
                    Text = skill.Name.Length > 2 ? skill.Name[..2] : skill.Name,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            button.Click += (_, _) => Select(skill);
        }
        else
        {
            button.Click += OnAddClick;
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
                    skill.GlowStyle = style;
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
                case ScreenGlowSetting.When:
                    skill.BorderOnSkipOnly = Settings.ScreenGlowOnSkipOnly;
                    break;
                case ScreenGlowSetting.Length:
                    skill.BorderMilliseconds = Settings.ScreenGlowMilliseconds;
                    break;
                case ScreenGlowSetting.Strength:
                    skill.BorderIntensity = Settings.ScreenGlowIntensity;
                    break;
            }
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
        if (Settings.AddSkill(null) is not { } skill)
        {
            return;
        }
        skill.Name = $"{WatchedSkill.DefaultName} {skill.Id[SkillNotifierSettings.IdPrefix.Length..]}";
        skill.Icon = picked.Picture is { } picture ? SkillIcon.From(picture) : null;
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

    private Task<IReadOnlyList<PickedSlot>> PickAsync(string title, QuickslotSlot? current, bool adding, int room)
    {
        var watched = Settings.Skills.Where(s => s.Slot is not null).Select(s => s.Slot!.Value).ToHashSet();
        var hint = (adding ? "Click every skill you want to watch." : "Click the skill's slot.")
            + " The picture becomes the banner icon, so pick while the skill is ready.";
        return _quickslots.PickSlotsAsync(new SlotPickRequest(title, hint, watched, current, adding, room));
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
            if (await PickAsync($"Pick the slot of \"{skill.Name}\"", skill.Slot, adding: false, 1) is [var picked, ..])
            {
                skill.Icon = picked.Picture is { } picture ? SkillIcon.From(picture) : null;
                skill.Slot = picked.Slot;
            }
        }
        finally
        {
            button.IsEnabled = true;
        }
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
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            Settings.RemoveSkill(skill);
        }
    }

    private void OnTestClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            _test(skill);
        }
    }

    /// <summary>Copies the glow defaults again, colour included.</summary>
    private void OnResetGlowClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            skill.UseGlowDefaults(
                _alerts?.GlowDefaults ?? GlowTuning.From(new AlertSettings()),
                _alerts?.DefaultGlowStyle ?? GlowStyle.SoftGlow,
                Settings.GlowUntilUsedLimitSeconds);
            (skill.GlowColor, skill.GlowOnSkipOnly, skill.GlowUntilUsed) =
                (Settings.GlowColor, Settings.GlowOnSkipOnly, Settings.GlowUntilUsed);
        }
    }

    private void OnSoundHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill);
        }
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

/// <summary>The other side of a two-way choice; with the parameter "Visibility", visible while the value is false.</summary>
internal sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        parameter is "Visibility" ? (value is true ? Visibility.Collapsed : Visibility.Visible) : value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}
