using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.Summons;

/// <summary>A choice in the glow style box; an empty value is the default.</summary>
public sealed record SummonGlowStyleOption(string Value, string Label);

/// <summary>The summon timers' settings page. Its DataContext is a <see cref="SummonSettings"/>.</summary>
public partial class SummonSettingsView : UserControl
{
    private readonly Action<Summon> _test;
    private readonly IQuickslots _quickslots;
    private readonly ICharacterData? _character;
    private readonly IAlertServices? _alerts;
    private readonly IAppActions _actions;
    private bool _fillingPresets;
    private Summon? _selected;

    // Which section is open: kept when another summon is picked.
    private string _tab = "When";

    // The warning whose tag is open in the slider: -1 none, 0 the first one, n the nth extra one.
    private int _editing = -1;
    private bool _fillingWarning;

    // What "Undo" goes back to: the settings as they were when this page was made (or the character switched).
    private (List<SummonPreset> Presets, int Active, List<Summon> Summons) _opened;
    private string _openedState = "";
    private int _openedLoad;
    private readonly Dictionary<(SummonPreset, string), Summon> _openedSummons = [];

    public SummonSettingsView(SummonSettings settings, Action<Summon> test, IQuickslots? quickslots = null,
        ICharacterData? character = null, IAlertServices? alerts = null, IAppActions? actions = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _test = test ?? throw new ArgumentNullException(nameof(test));
        _quickslots = quickslots ?? NoQuickslots.Instance;
        _character = character;
        _alerts = alerts;
        _actions = actions ?? NoAppActions.Instance;
        InitializeComponent();
        DataContext = settings;
        RememberForUndo();

        // Subscribed only while shown: the module outlives every copy of this page.
        Loaded += (_, _) =>
        {
            Subscribe(false);
            Subscribe(true);
            Refresh();
        };
        Unloaded += (_, _) => Subscribe(false);
        Refresh();
    }

    public static IReadOnlyList<SummonGlowStyleOption> GlowStyleOptions { get; } =
    [
        new("", "Default"),
        .. GlowStyles.All.Select(s => new SummonGlowStyleOption(s.Style.ToString(), s.Label)),
    ];

    private SummonSettings Settings => (SummonSettings)DataContext;

    /// <summary>The summon whose settings show beside the list.</summary>
    public Summon? Selected => _selected;

    /// <summary>Shows <paramref name="summon"/>'s settings beside the list.</summary>
    public void Select(Summon? summon)
    {
        _selected = summon;
        Refresh();
    }

    private void Subscribe(bool on)
    {
        if (on)
        {
            Settings.PropertyChanged += OnSettingsChanged;
            foreach (var summon in Settings.Summons)
            {
                summon.PropertyChanged += OnSummonChanged;
            }
            if (_character is not null)
            {
                _character.Changed += OnCharacterChanged;
            }
        }
        else
        {
            Settings.PropertyChanged -= OnSettingsChanged;
            foreach (var summon in Settings.Summons)
            {
                summon.PropertyChanged -= OnSummonChanged;
            }
            if (_character is not null)
            {
                _character.Changed -= OnCharacterChanged;
            }
        }
    }

    // The list itself may have changed: watch the summons that are in it now.
    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SummonSettings.Summons))
        {
            foreach (var summon in Settings.Summons)
            {
                summon.PropertyChanged -= OnSummonChanged;
                summon.PropertyChanged += OnSummonChanged;
            }
            Refresh();
        }
    }

    private void OnSummonChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Summon.IsMissing) or nameof(Summon.Enabled) or nameof(Summon.Slot))
        {
            Refresh();
        }
        else
        {
            ShowUndo();
        }
    }

    private void OnCharacterChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        FillPresets();
        AddButton.IsEnabled = Settings.ClassSummons < SummonSettings.MaxClassSummons;
        // Once every icon is taken, each summon's own "Recalibrate icon" is enough.
        CalibrateButton.Visibility = Settings.Summons.Any(s => s.IsMissing) ? Visibility.Visible : Visibility.Collapsed;
        if (_character is not null)
        {
            CharacterText.Text = $"Summons of {_character.Name}";
            CharacterText.Visibility = Visibility.Visible;
        }
        if (_selected is null || !Settings.Summons.Contains(_selected))
        {
            _selected = Settings.Summons.FirstOrDefault();
        }
        ShowDetail();
        ShowList();
        ShowUndo();
    }

    // Built afresh only when the selection changes, so editing a summon doesn't rebuild the controls being used.
    private int _detailBuilt;

    /// <summary>The Compact style: the editor's tabs go along its top instead of down its left side.</summary>
    private static void TabsAlongTheTop(DependencyObject detail)
    {
        if (LogicalTreeHelper.FindLogicalNode(detail, "AlertGrid") is not Grid grid
            || LogicalTreeHelper.FindLogicalNode(detail, "AlertTabs") is not Border tabs
            || LogicalTreeHelper.FindLogicalNode(detail, "TabStack") is not StackPanel stack
            || LogicalTreeHelper.FindLogicalNode(detail, "AlertPages") is not Grid pages)
        {
            return;
        }
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(tabs, 0);
        Grid.SetRow(pages, 1);
        Grid.SetColumn(pages, 0);
        tabs.BorderThickness = new Thickness(0, 0, 0, 1);
        tabs.Padding = new Thickness(0, 0, 0, 6);
        stack.Orientation = Orientation.Horizontal;
        foreach (var child in stack.Children.OfType<FrameworkElement>())
        {
            child.Margin = new Thickness(0, 0, 8, 0);
        }
        pages.Margin = new Thickness(0, 10, 0, 0);
    }

    private void ShowDetail()
    {
        if ((DetailHost.Content as FrameworkElement)?.DataContext != _selected)
        {
            _editing = -1;
            if (_selected is null)
            {
                DetailHost.Content = null;
                return;
            }
            var built = (FrameworkElement)((DataTemplate)Resources["SummonDetail"]).LoadContent();
            RadioGroups.Scope(built, ++_detailBuilt);
            if (_actions.CompactLayout)
            {
                TabsAlongTheTop(built);
            }
            built.DataContext = _selected;
            DetailHost.Content = built;
            Part<RadioButton>(_tab + "Tab").IsChecked = true;
            ShowTab();
        }
        if (_selected is not null)
        {
            var hasSlot = _selected.Slot is not null;
            Part<FrameworkElement>("GlowOptions").Visibility = hasSlot ? Visibility.Visible : Visibility.Collapsed;
            Part<FrameworkElement>("ClearSlotButton").Visibility = hasSlot ? Visibility.Visible : Visibility.Collapsed;
            Part<Button>("PickSlotButton").Content = hasSlot ? "Change" : "Pick";
            ShowWarnings();
        }
    }

    // Hidden, not collapsed: the box stays as tall as the tallest section, so switching doesn't move things.
    private void ShowTab()
    {
        foreach (var name in new[] { "When", "Banner", "Sound", "Glow", "Border" })
        {
            Part<FrameworkElement>(name + "Panel").Visibility = name == _tab ? Visibility.Visible : Visibility.Hidden;
        }
    }

    private void OnAlertTabChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tab } && DetailHost.Content is not null)
        {
            _tab = tab;
            ShowTab();
        }
    }

    private T Part<T>(string name)
        where T : class =>
        (T)(object)LogicalTreeHelper.FindLogicalNode((DependencyObject)DetailHost.Content, name)!;

    private void ShowList()
    {
        // The rows follow their summon by binding; rebuild them only for another set of summons.
        if (!SummonList.Children.OfType<Button>().Select(b => b.Tag).SequenceEqual(Settings.Summons))
        {
            SummonList.Children.Clear();
            foreach (var summon in Settings.Summons)
            {
                SummonList.Children.Add(Row(summon));
            }
        }
        foreach (var row in SummonList.Children.OfType<Button>())
        {
            var on = row.Tag == _selected;
            row.BorderThickness = new Thickness(on ? 2 : 1);
            row.SetResourceReference(Control.BorderBrushProperty, on ? "Theme.Accent" : "Theme.Line");
            ((FrameworkElement)row.Content).Opacity = ((Summon)row.Tag).Enabled ? 1 : 0.55;
        }
    }

    private Button Row(Summon summon)
    {
        var picture = new Image();
        picture.SetBinding(Image.SourceProperty, new Binding(nameof(Summon.Icon)) { Source = summon, Converter = new IconImageConverter() });
        var frame = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 7, 0), Child = picture };
        frame.SetResourceReference(Border.BackgroundProperty, "Theme.Bg");

        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(Summon.Name)) { Source = summon });
        var status = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(Summon.Status)) { Source = summon });
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("Theme.Muted")));
        var missing = new DataTrigger { Binding = new Binding(nameof(Summon.IsMissing)) { Source = summon }, Value = true };
        missing.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("Theme.Warn")));
        style.Triggers.Add(missing);
        status.Style = style;

        DockPanel.SetDock(frame, Dock.Left);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, status } };
        var row = new Button
        {
            Style = (Style)Resources["SummonRow"],
            Tag = summon,
            Content = new DockPanel { Children = { frame, text } },
        };
        row.SetResourceReference(Control.BackgroundProperty, "Theme.Card");
        row.SetResourceReference(Control.ForegroundProperty, "Theme.Text");
        row.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(Summon.Name)) { Source = summon });
        row.Click += (_, _) => Select(summon);
        return row;
    }

    // ---- warning times, as tags with one slider for the open one ----

    private static string Time(int seconds) =>
        seconds > 0 ? $"{seconds} s before" : seconds < 0 ? $"{-seconds} s after" : "at 0";

    private static int SecondsOf(Summon summon, int index) =>
        index == 0 ? summon.WarnSeconds : summon.ExtraWarnings[index - 1].Seconds;

    private void ShowWarnings()
    {
        var summon = _selected!;
        var count = summon.ExtraWarnings.Count + 1;
        if (_editing >= count)
        {
            _editing = -1;
        }
        var tags = Part<WrapPanel>("WarningTags");
        tags.Children.Clear();
        foreach (var index in Enumerable.Range(0, count).OrderByDescending(i => SecondsOf(summon, i)))
        {
            var tag = new Button { Content = Time(SecondsOf(summon, index)), Tag = index, Padding = new Thickness(10, 2, 10, 3) };
            if (index == _editing)
            {
                tag.SetResourceReference(StyleProperty, "Primary");
                tag.Padding = new Thickness(10, 2, 10, 3);
            }
            tag.ToolTip = "Change this warning";
            tag.Click += (_, _) =>
            {
                _editing = _editing == index ? -1 : index;
                ShowWarnings();
            };
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 4), Children = { tag } };
            if (count > 1)
            {
                var remove = new Button { Content = "×", ToolTip = "Remove this warning", Margin = new Thickness(2, 0, 0, 0) };
                remove.SetResourceReference(StyleProperty, "Plain");
                remove.Click += (_, _) => RemoveWarning(index);
                pair.Children.Add(remove);
            }
            tags.Children.Add(pair);
        }
        var add = new Button
        {
            Content = "+ Time", Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 0, 4),
            IsEnabled = summon.CanAddWarning,
        };
        add.Click += (_, _) =>
        {
            summon.AddWarning();
            _editing = summon.ExtraWarnings.Count;
            ShowWarnings();
        };
        tags.Children.Add(add);

        Part<FrameworkElement>("WarningEditor").Visibility = _editing < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_editing >= 0)
        {
            _fillingWarning = true;
            Part<Slider>("WarningSlider").Value = SecondsOf(summon, _editing);
            _fillingWarning = false;
            Part<TextBlock>("WarningText").Text = Time(SecondsOf(summon, _editing));
        }
    }

    // Only the open tag's text follows the slider: the tags are put back in order when another is opened.
    private void OnWarningSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_fillingWarning || _selected is not { } summon || _editing < 0 || _editing > summon.ExtraWarnings.Count)
        {
            return;
        }
        var seconds = (int)e.NewValue;
        if (_editing == 0)
        {
            summon.WarnSeconds = seconds;
        }
        else
        {
            summon.ExtraWarnings[_editing - 1].Seconds = seconds;
        }
        Part<TextBlock>("WarningText").Text = Time(seconds);
        var tag = Part<WrapPanel>("WarningTags").Children.OfType<StackPanel>()
            .Select(p => (Button)p.Children[0]).Single(b => (int)b.Tag == _editing);
        tag.Content = Time(seconds);
    }

    private void RemoveWarning(int index)
    {
        var summon = _selected!;
        if (index == 0)
        {
            summon.WarnSeconds = summon.ExtraWarnings[0].Seconds; // the first extra one becomes the first
            index = 1;
        }
        summon.ExtraWarnings.RemoveAt(index - 1);
        _editing = -1;
        ShowWarnings();
    }

    // ---- undo ----

    private void RememberForUndo()
    {
        _opened = Settings.Snapshot();
        _openedState = State();
        _openedLoad = Settings.LoadCount;
        _openedSummons.Clear();
        for (var i = 0; i < Settings.Presets.Count; i++)
        {
            var preset = Settings.Presets[i];
            foreach (var summon in i == Settings.ActivePreset ? Settings.Summons : (IEnumerable<Summon>)preset.Summons)
            {
                _openedSummons.TryAdd((preset, summon.Id), summon.Copy());
            }
        }
    }

    private (SummonPreset, string) UndoKey(Summon summon) => (Settings.Presets[Settings.ActivePreset], summon.Id);

    private string State() => JsonSerializer.Serialize(new { Settings.Summons, Settings.Presets, Settings.ActivePreset });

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
        UndoButton.IsEnabled = State() != _openedState;
        if (DetailHost.Content is not null)
        {
            Part<Button>("UndoSummonButton").IsEnabled = _selected is not null
                && _openedSummons.TryGetValue(UndoKey(_selected), out var was)
                && JsonSerializer.Serialize(was) != JsonSerializer.Serialize(_selected);
        }
    }

    /// <summary>Puts the summons and presets back as they were when the page was opened.</summary>
    public void UndoChanges()
    {
        if (Settings.LoadCount != _openedLoad)
        {
            ShowUndo();
            return;
        }
        var selected = _selected?.Id;
        Settings.RestoreFrom(_opened);
        RememberForUndo(); // the summons are new objects now
        _selected = selected is null ? null : Settings.Find(selected);
        DetailHost.Content = null;
        Refresh();
    }

    /// <summary>Puts the selected summon back as it was when the page was opened; one added since has nothing to go back to.</summary>
    public void UndoSelectedSummon()
    {
        ShowUndo(); // forgets another character's summons first
        if (_selected is { } summon && _openedSummons.TryGetValue(UndoKey(summon), out var was))
        {
            summon.Restore(was.Copy());
            _editing = -1;
            Refresh();
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Undo all changes",
            "Put every summon and preset back as they were when you opened this window?", "Undo all changes"))
        {
            UndoChanges();
        }
    }

    private void OnUndoSummonClick(object sender, RoutedEventArgs e) => UndoSelectedSummon();


    private void FillPresets()
    {
        _fillingPresets = true;
        try
        {
            PresetBox.ItemsSource = Settings.Presets.Select(p => p.Name).ToList();
            PresetBox.SelectedIndex = Settings.ActivePreset;
            AddPresetButton.IsEnabled = Settings.Presets.Count < SummonSettings.MaxPresets;
            DeletePresetButton.IsEnabled = Settings.Presets.Count > 1;
        }
        finally
        {
            _fillingPresets = false;
        }
    }

    private void OnMoreClick(object sender, RoutedEventArgs e) => MoreMenu.IsOpen = !MoreMenu.IsOpen;

    private void OnPresetSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_fillingPresets && PresetBox.SelectedIndex >= 0)
        {
            Settings.SelectPreset(PresetBox.SelectedIndex);
        }
    }

    private void OnAddPresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        Settings.AddPreset();
    }

    private void OnClearPresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        if (_actions.Confirm("Clear preset",
            $"Clear the preset \"{Settings.PresetName}\"? Its class summons and summon settings are removed.", "Clear"))
        {
            Settings.ClearPreset();
        }
    }

    private void OnDeletePresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        if (_actions.Confirm("Delete preset", $"Delete the preset \"{Settings.PresetName}\" and its summon settings?", "Delete"))
        {
            Settings.RemovePreset();
        }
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

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (Settings.AddClassSummon() is { } added)
        {
            Select(added);
        }
    }

    private void OnCalibrateClick(object sender, RoutedEventArgs e)
    {
        // At the first icon still to take, else the first one.
        var summon = Settings.Summons.FirstOrDefault(s => s.IsMissing) ?? Settings.Summons.FirstOrDefault(s => s.Enabled);
        if (summon is null)
        {
            _actions.Calibrate();
        }
        else
        {
            _actions.Calibrate(summon.Id, redraw: false);
        }
    }

    private void OnRecalibrateClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Summon summon })
        {
            _actions.Calibrate(summon.Id, redraw: true);
        }
    }

    private void OnMoveBannerClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        _actions.EditLayout();
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Summon summon })
        {
            Settings.RemoveSummon(summon);
        }
    }

    private void OnTestClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Summon summon })
        {
            _test(summon);
        }
    }

    private async void OnPickSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: Summon summon } button)
        {
            return;
        }
        if (!_quickslots.IsSetUp)
        {
            _quickslots.ShowSetup(); // the grid has to be known first
            return;
        }
        button.IsEnabled = false;
        try
        {
            var request = new SlotPickRequest(
                $"Pick the slot of \"{summon.Name}\"", "Click the summon's skill slot: it glows when the warning fires.",
                new HashSet<QuickslotSlot>(), summon.Slot, Multiple: false, Room: 1);
            if (await _quickslots.PickSlotsAsync(request) is [var picked, ..])
            {
                summon.Picture = SlotPicture.From(picked.Picture);
                summon.Slot = picked.Slot;
            }
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void OnClearSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Summon summon })
        {
            summon.Slot = null;
            summon.Picture = null;
        }
    }

    private void OnSoundHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: Summon summon } host)
        {
            host.Content = _alerts?.CreateSoundOptions(summon);
        }
    }

    private void OnTickHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: Summon summon } host)
        {
            host.Content = _alerts?.CreateSoundOptions(summon.TickSoundOptions);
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

    private void OnBorderOptionsHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: Summon summon } host)
        {
            host.Content = _alerts?.CreateScreenGlowOptions(summon.BorderGlowOptions, Settings);
        }
    }

    private void OnColorHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: Summon summon } host)
        {
            host.Content = _alerts?.CreateColorOptions(summon, Settings);
        }
    }

    private void OnPreviewHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: Summon summon } host && _alerts is not null)
        {
            var preview = new SummonPreview(summon, _alerts);
            host.Content = _alerts.CreateGlowPreview(preview);
            host.Unloaded += (_, _) => preview.Detach();
            host.Loaded += (_, _) => preview.Attach();
        }
    }

    private void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Parent: Panel row }
            && row.Children.OfType<Grid>().FirstOrDefault() is { Children: [TextBlock text, TextBox box] })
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
}

/// <summary>A summon's glow as the preview shows it: the default style and strength where it has none of its own.</summary>
internal sealed class SummonPreview : IGlowPreviewChoice
{
    private readonly Summon _summon;
    private readonly IAlertServices _alerts;
    private bool _attached;

    public SummonPreview(Summon summon, IAlertServices alerts)
    {
        (_summon, _alerts) = (summon, alerts);
        Attach();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public GlowStyle? GlowStyle => _summon.GlowStyle ?? _alerts.DefaultGlowStyle;

    public string GlowColor => _summon.GlowColor;

    public double GlowIntensity => _alerts.GlowDefaults.Intensity;

    public int GlowSpeedPercent => _alerts.GlowDefaults.SpeedPercent;

    public void Attach()
    {
        if (!_attached)
        {
            _summon.PropertyChanged += OnChanged;
            _attached = true;
        }
    }

    public void Detach()
    {
        _summon.PropertyChanged -= OnChanged;
        _attached = false;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => PropertyChanged?.Invoke(this, e);
}

/// <summary>The other side of a two-way choice; with the parameter "Visibility", visible while the value is false.</summary>
internal sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        parameter is "Visibility" ? (value is true ? Visibility.Collapsed : Visibility.Visible) : value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>A calibrated icon as an image; nothing without one.</summary>
internal sealed class IconImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not TemplateImageData image)
        {
            return null;
        }
        var source = BitmapSource.Create(
            image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Bgra.ToArray(), image.Width * 4);
        source.Freeze();
        return source;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
