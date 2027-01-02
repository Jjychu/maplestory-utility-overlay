using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Summons;

/// <summary>A choice in the glow style box; an empty value is the default.</summary>
public sealed record SummonGlowStyleOption(string Value, string Label);

/// <summary>The summon timers' settings page. Its DataContext is a <see cref="SummonSettings"/>.</summary>
public partial class SummonSettingsView : UserControl
{
    private readonly Action<Summon> _test;
    private readonly Func<Summon, string> _iconIdOf;
    private readonly IQuickslots _quickslots;
    private readonly ICharacterData? _character;
    private readonly IAlertServices? _alerts;
    private readonly IAppActions _actions;
    private bool _fillingPresets;
    private Summon? _selected;

    // Which section is open: kept when another summon is picked.
    private string _tab = "Alerts";

    // The warning whose tag is open in the slider: -1 none, 0 the first one, n the nth extra one.
    private object? _timelineOwner;

    // What "Undo" goes back to: the settings as they were when this page was made (or the character switched).
    private (List<SummonPreset> Presets, int Active, List<Summon> Summons) _opened;
    private string _openedState = "";
    private int _openedLoad;
    private readonly Dictionary<(SummonPreset, string), Summon> _openedSummons = [];

    public SummonSettingsView(SummonSettings settings, Action<Summon> test, IQuickslots? quickslots = null,
        ICharacterData? character = null, IAlertServices? alerts = null, IAppActions? actions = null,
        Func<Summon, string>? iconIdOf = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _test = test ?? throw new ArgumentNullException(nameof(test));
        _quickslots = quickslots ?? NoQuickslots.Instance;
        _character = character;
        _alerts = alerts;
        _actions = actions ?? NoAppActions.Instance;
        _iconIdOf = iconIdOf ?? (summon => summon.Id);
        InitializeComponent();
        ArrangePage();
        DetailHost.SizeChanged += (_, e) =>
        {
            if (DetailHost.MinHeight > 0 && e.NewSize.Height > DetailHost.MinHeight)
            {
                DetailHost.MinHeight = e.NewSize.Height;
            }
        };
        DataContext = settings;
        RememberForUndo();

        // Subscribed only while shown: the module outlives every copy of this page.
        Loaded += (_, _) =>
        {
            Subscribe(false);
            Subscribe(true);
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            Subscribe(false);
            StopSelecting();
        };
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
        StopSelecting();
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
            if (!IsWritingSeveral) // it is shown once all of them have the change
            {
                Refresh();
            }
        }
    }

    private void OnSummonChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsWritingSeveral)
        {
            return;
        }
        if (e.PropertyName is nameof(Summon.IsMissing) or nameof(Summon.Enabled) or nameof(Summon.Slot))
        {
            Refresh();
        }
        else
        {
            ShowUndo();
            if (Edited.Contains(sender) && HasDetail)
            {
                ShowWarnings(); // the timeline shows the switches and the countdown
            }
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
        DropGoneFromSelection();
        ShowSelecting();
        ShowDetail();
        ShowList();
        ShowUndo();
    }

    // Built afresh only when the selection changes, so editing a summon doesn't rebuild the controls being used.
    private int _detailBuilt;

    /// <summary>An editor is open, not the hint to pick summons.</summary>
    private bool HasDetail => DetailHost.Content is not (null or TextBlock);

    private void ShowDetail()
    {
        if (_selecting && _picked.Count == 0)
        {
            ShowGroup(null);
            DetailHost.Content = Selecting.Hint("summons");
            return;
        }
        if (_picked.Count > 1 ? _group?.Summons.SequenceEqual(Edited) != true || !HasDetail
            : _group is not null || (DetailHost.Content as FrameworkElement)?.DataContext != _selected)
        {
            var tall = _group is not null && _picked.Count > 1 && DetailHost.MinHeight > 0; // trying the tabs again at each click is slow
            ShowGroup(_picked.Count > 1 ? new SummonGroup(Edited) : null);
            if (_selected is null)
            {
                DetailHost.Content = null;
                return;
            }
            var built = (FrameworkElement)((DataTemplate)Resources["SummonDetail"]).LoadContent();
            RadioGroups.Scope(built, ++_detailBuilt);
            if (_group is not null)
            {
                MakeForGroup(built, _group);
            }
            built.DataContext = _group ?? (object)_selected;
            DetailHost.Content = built;
            Part<RadioButton>(_tab + "Tab").IsChecked = true;
            ShowTab();
            if (!tall)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => KeepPageHeight(built));
            }
        }
        if (_group is not null)
        {
            ShowGroupDetail(_group);
            ShowWarnings();
        }
        else if (_selected is not null)
        {
            var hasSlot = _selected.Slot is not null;
            var boxed = _selected.Icon is not null;
            var calibrate = Part<Button>("CalibrateSummonButton");
            calibrate.Content = boxed ? "Recalibrate Icon" : "Calibrate Icon";
            calibrate.ToolTip = boxed ? "Takes this summon's icon again" : "Takes this summon's icon";
            Part<FrameworkElement>("GlowOptions").Visibility = hasSlot ? Visibility.Visible : Visibility.Collapsed;
            Part<FrameworkElement>("NoSlotHint").Visibility = hasSlot ? Visibility.Collapsed : Visibility.Visible;
            ShowWarnings();
        }
    }

    // Collapsed: the buttons follow the open tab's last row.
    private void ShowTab()
    {
        foreach (var name in new[] { "Alerts", "Glow", "Border" })
        {
            Part<FrameworkElement>(name + "Panel").Visibility = name == _tab ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_group is not null)
        {
            Part<FrameworkElement>("TestButton").Visibility = _tab == "Border" ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Keeps the page as tall as it is with the summon's tallest tab, as on the Skill Notifier: the card and its buttons
    /// fit the open tab, and the spare room is left under them, so switching tabs doesn't move the scroll position.
    /// </summary>
    private void KeepPageHeight(FrameworkElement card)
    {
        if (DetailHost.Content != card)
        {
            return;
        }
        DetailHost.MinHeight = 0;
        var tallest = 0.0;
        var open = _tab;
        foreach (var name in new[] { "Alerts", "Glow", "Border" })
        {
            _tab = name;
            ShowTab();
            DetailHost.UpdateLayout();
            tallest = Math.Max(tallest, DetailHost.DesiredSize.Height);
        }
        _tab = open;
        ShowTab();
        DetailHost.MinHeight = tallest;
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
            var on = IsLit((Summon)row.Tag);
            row.BorderThickness = new Thickness(on ? 2 : 1);
            row.SetResourceReference(Control.BorderBrushProperty, on ? "Theme.Accent" : "Theme.Line");
            ((FrameworkElement)row.Content).Opacity = ((Summon)row.Tag).Enabled ? 1 : 0.55;
        }
    }

    /// <summary>One summon in the list: its icon.</summary>
    private Button Row(Summon summon)
    {
        var picture = new Image();
        picture.SetBinding(Image.SourceProperty, new Binding(nameof(Summon.Icon)) { Source = summon, Converter = new IconImageConverter() });
        var frame = new Border
        {
            Width = IconSize - 6, Height = IconSize - 6, CornerRadius = new CornerRadius(4), Child = picture,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        frame.SetResourceReference(Border.BackgroundProperty, "Theme.Bg");
        var row = new Button
        {
            Tag = summon,
            Content = frame,
            Width = IconSize,
            Height = IconSize,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 2, 4, 2),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        row.SetResourceReference(StyleProperty, "Plain");
        row.SetResourceReference(BackgroundProperty, "Theme.Bg");
        row.SetBinding(ToolTipProperty, new Binding(nameof(Summon.Name)) { Source = summon });
        row.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(Summon.Name)) { Source = summon });
        row.Click += (_, _) => OnSummonClick(summon);
        row.MouseRightButtonUp += (_, _) => OpenMatchMenu(summon);
        return row;
    }

    // ---- warning times, on one timeline ----

    private static string Time(int seconds) => seconds > 0 ? $"{seconds}s" : seconds < 0 ? $"+{-seconds}s" : "0";

    private static int SecondsOf(Summon summon, int index) =>
        index == 0 ? summon.WarnSeconds : summon.ExtraWarnings[index - 1].Seconds;

    private static int IndexOf(Summon summon, int seconds) =>
        Enumerable.Range(0, summon.ExtraWarnings.Count + 1).First(i => SecondsOf(summon, i) == seconds);

    private AlertTimeline WarningTimeline()
    {
        var host = Part<StackPanel>("WarningTags");
        if (host.Children.Count > 0)
        {
            return (AlertTimeline)host.Children[0];
        }
        var timeline = new AlertTimeline(Summon.MinWarnSeconds, Summon.MaxWarnSeconds, "30 s before it runs out", "30 s after");
        timeline.AddRequested += seconds =>
        {
            if (Edited.All(s => s.CanAddWarning))
            {
                EditEach(summon =>
                {
                    summon.AddWarning();
                    summon.ExtraWarnings[^1].Seconds = seconds;
                });
            }
        };
        timeline.RemoveRequested += seconds => EditEach(summon =>
        {
            (summon.BannerOff, summon.SoundOff) = ([.. summon.BannerOff.Where(t => t != seconds)], [.. summon.SoundOff.Where(t => t != seconds)]);
            RemoveWarning(summon, IndexOf(summon, seconds));
        });
        timeline.Moved += (from, to) => EditEach(summon =>
        {
            var index = IndexOf(summon, from);
            (summon.BannerOff, summon.SoundOff) = ([.. summon.BannerOff.Select(t => t == from ? to : t)], [.. summon.SoundOff.Select(t => t == from ? to : t)]);
            if (index == 0)
            {
                summon.WarnSeconds = to;
            }
            else
            {
                summon.ExtraWarnings[index - 1].Seconds = to;
            }
        });
        timeline.BannerToggled += seconds => EditEach(summon => summon.BannerOff = Toggled(summon.BannerOff, seconds));
        timeline.SoundToggled += seconds => EditEach(summon => summon.SoundOff = Toggled(summon.SoundOff, seconds));
        timeline.CanRemove = _ => Edited is { Count: > 0 } edited && edited.All(s => s.ExtraWarnings.Count > 0);
        host.Children.Add(timeline);
        return timeline;
    }

    private static List<int> Toggled(List<int> off, int seconds) =>
        off.Contains(seconds) ? [.. off.Where(t => t != seconds)] : [.. off, seconds];

    private void ShowWarnings()
    {
        var edited = Edited;
        var first = edited[0];
        var differ = _group is { TimesDiffer: true };
        var timeline = WarningTimeline();
        if (!ReferenceEquals(_timelineOwner, _group ?? (object)first) || differ)
        {
            _timelineOwner = _group ?? (object)first;
            timeline.Select(null);
        }
        Part<TextBlock>("TimesHint").Text = differ ? MixedValue.Word : "Double-click the timeline to add a time";
        var use = Part<Button>("UseTimesButton");
        use.Visibility = differ ? Visibility.Visible : Visibility.Collapsed;
        if (differ)
        {
            use.Content = $"Use {first.Name}'s Times";
            use.ToolTip = $"Gives the selected summons the alert times of {first.Name}. After that you can change them together.";
        }
        timeline.Differs = differ;
        timeline.IsEnabled = !differ;
        timeline.Opacity = differ ? 0.5 : 1;
        timeline.CanAdd = edited.All(s => s.CanAddWarning);
        timeline.BannerOn = t => !first.BannerOff.Contains(t);
        timeline.SoundOn = t => !first.SoundOff.Contains(t);
        timeline.BannerEnabled = edited.Any(s => s.ShowBanner);
        timeline.SoundEnabled = edited.Any(s => s.PlaySound);
        // A countdown that differs isn't drawn: it would show one summon's as if it were everyone's.
        timeline.Countdown = !edited.Any(s => s.ShowBanner || s.TickSound) || _group?.IsMixed(nameof(Summon.CountdownSeconds)) == true ? 0 : first.CountdownSeconds;
        timeline.CountdownSound = edited.All(s => s.TickSound);
        timeline.SetTimes(edited.SelectMany(s => Enumerable.Range(0, s.ExtraWarnings.Count + 1).Select(i => SecondsOf(s, i))).Distinct());
    }

    private static void RemoveWarning(Summon summon, int index)
    {
        if (index == 0)
        {
            summon.WarnSeconds = summon.ExtraWarnings[0].Seconds; // the first extra one becomes the first
            index = 1;
        }
        summon.ExtraWarnings.RemoveAt(index - 1);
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
        if (_group is not null)
        {
            Part<Button>("UndoSummonButton").IsEnabled = _group.Summons.Any(IsChangedSinceSelecting);
        }
        else if (HasDetail)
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
        StopSelecting();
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
        if (_group is not null)
        {
            PutBack(_group.Summons);
            return;
        }
        ShowUndo(); // forgets another character's summons first
        if (_selected is { } summon && _openedSummons.TryGetValue(UndoKey(summon), out var was))
        {
            summon.Restore(was.Copy());
            Refresh();
        }
    }

    private void OnEditLayoutClick(object sender, RoutedEventArgs e) => _actions.EditLayout();

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Undo All Changes",
            "Put every summon and preset back as they were when you opened this window?", "Undo All Changes"))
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

    private void OnMoreClick(object sender, RoutedEventArgs e) => OpenToggle.Toggle(MoreButton, MoreMenu);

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
        if (_actions.Confirm("Clear Preset",
            $"Clear the preset \"{Settings.PresetName}\"? Its class summons and summon settings are removed.", "Clear"))
        {
            Settings.ClearPreset();
        }
    }

    private void OnDeletePresetClick(object sender, RoutedEventArgs e)
    {
        MoreMenu.IsOpen = false;
        if (_actions.Confirm("Delete Preset", $"Delete the preset \"{Settings.PresetName}\" and its summon settings?", "Delete"))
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
            _actions.Calibrate(_iconIdOf(summon), redraw: false);
        }
    }

    private void OnRecalibrateClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Summon summon })
        {
            _actions.Calibrate(_iconIdOf(summon), redraw: summon.Icon is not null);
        }
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (_group is not null)
        {
            DeleteSelected();
        }
        else if (sender is FrameworkElement { Tag: Summon summon })
        {
            Settings.RemoveSummon(summon);
        }
    }

    private void OnTestClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SummonGroup group })
        {
            PendingChanges.Apply((DependencyObject)DetailHost.Content);
            if (_alerts is not null && group.Summons.FirstOrDefault(s => s.BorderGlow) is { } first)
            {
                ScreenGlowLimits.Flash(_alerts.Flash, first.BorderGlowOptions);
            }
            return;
        }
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
                $"Pick the Slot of \"{summon.Name}\"", "Click the summon's skill slot: it glows when the warning fires.",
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

    private void OnSoundHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: ISoundChoice sound } host)
        {
            host.Content = _alerts?.CreateSoundOptions(sound, "Warning");
        }
    }

    private void OnTickHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null } host && (host.DataContext is SummonGroup group ? group.TickSoundOptions : (host.DataContext as Summon)?.TickSoundOptions) is { } tick)
        {
            host.Content = _alerts?.CreateSoundOptions(tick, "Countdown");
        }
    }

    private void OnBannerDefaultsClick(object sender, RoutedEventArgs e) => _actions.OpenSettingsPage(AppPages.Banners);

    private void OnAlertsSwitchClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox { DataContext: Summon summon } box)
        {
            var on = box.IsChecked == true;
            (summon.ShowBanner, summon.PlaySound) = (on, on);
        }
        else if (sender is System.Windows.Controls.CheckBox { DataContext: SummonGroup group, IsChecked: { } all })
        {
            group.Edit(s => (s.ShowBanner, s.PlaySound) = (all, all));
        }
    }

    private void OnBorderOptionsHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null } host
            && (host.DataContext is SummonGroup group ? group.ScreenGlow : (host.DataContext as Summon)?.BorderGlowOptions) is { } look)
        {
            host.Content = _alerts?.CreateScreenGlowOptions(look, Settings, host.DataContext as Summon);
        }
    }

    private void OnColorHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: IGlowColorChoice color } host)
        {
            host.Content = _alerts?.CreateColorOptions(color, Settings, icon: color as IIconSource);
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

    public bool? GlowPlayOnce => _summon.GlowPlayOnce;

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

/// <summary>A calibrated icon as an image; nothing without one.</summary>
internal sealed class IconImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not TemplateImageData image)
        {
            return null;
        }
        return IconBitmap.From(image);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
