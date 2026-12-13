using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>The skill notifier's settings page. Its DataContext is a <see cref="SkillNotifierSettings"/>.</summary>
public partial class SkillNotifierSettingsView : UserControl, ISectionedSettingsView
{
    private readonly Action<WatchedSkill> _test;
    private readonly IQuickslots _quickslots;
    private readonly IAlertServices? _alerts;
    private readonly ICharacterData? _character;
    private readonly IAppActions _actions;
    private bool _fillingPresets;

    public SkillNotifierSettingsView(SkillNotifierSettings settings, Action<WatchedSkill> test, IQuickslots? quickslots = null,
        ICharacterData? character = null, IAlertServices? alerts = null, IAppActions? actions = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _test = test ?? throw new ArgumentNullException(nameof(test));
        _quickslots = quickslots ?? NoQuickslots.Instance;
        _alerts = alerts;
        _character = character;
        _actions = actions ?? NoAppActions.Instance;
        InitializeComponent();
        DataContext = settings;

        BarHost.Content = _quickslots.CreateSetupView();
        BarSection.IsExpanded = !_quickslots.IsSetUp && BarHost.Content is not null;
        BannerHost.Content = alerts?.CreateBannerSettingsView();
        GlowHost.Content = alerts?.CreateGlowSettingsView(LimitOption(settings), ApplyToAll);
        SharedSection.Visibility = BannerHost.Content is null && GlowHost.Content is null ? Visibility.Collapsed : Visibility.Visible;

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

    public void ShowSection(string section)
    {
        if (section == ISectionedSettingsView.QuickslotBarSection)
        {
            BarSection.IsExpanded = true;
            BarSection.BringIntoView();
        }
    }

    private void Subscribe(bool on)
    {
        if (on)
        {
            Settings.Skills.CollectionChanged += OnSkillsChanged;
            _quickslots.Changed += OnBarChanged;
            if (_character is not null)
            {
                _character.Changed += OnBarChanged;
            }
        }
        else
        {
            Settings.Skills.CollectionChanged -= OnSkillsChanged;
            _quickslots.Changed -= OnBarChanged;
            if (_character is not null)
            {
                _character.Changed -= OnBarChanged;
            }
        }
    }

    private void OnSkillsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void OnBarChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        NoSkillsText.Visibility = Settings.Skills.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        AddButton.IsEnabled = Settings.Skills.Count < SkillNotifierSettings.MaxSkills;
        BarSummary.Text = _quickslots.BarSummary ?? (_quickslots.IsSetUp ? $"{_quickslots.Columns} columns" : "Not set up");
        BarSummary.SetResourceReference(TextBlock.ForegroundProperty, _quickslots.IsSetUp ? "Theme.Muted" : "Theme.Warn");
        FillPresets();
        if (_character is not null)
        {
            CharacterText.Text = $"Skills of {_character.Name}";
            CharacterText.Visibility = Visibility.Visible;
        }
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
        Settings.AddPreset();
        Refresh();
    }

    private void OnClearPresetClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Clear preset", $"Remove every skill from the preset \"{Settings.PresetName}\"?", "Clear"))
        {
            Settings.ClearPreset();
            Refresh();
        }
    }

    private void OnDeletePresetClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Delete preset", $"Delete the preset \"{Settings.PresetName}\" and its skill settings?", "Delete"))
        {
            Settings.RemovePreset();
            Refresh();
        }
    }

    private void OnRenamePresetClick(object sender, RoutedEventArgs e)
    {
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
            }
        }
    }

    /// <summary>The "glow until used" safety limit, which joins the glow card's less used options.</summary>
    private UIElement LimitOption(SkillNotifierSettings settings)
    {
        var box = new TextBox { Width = 50, Margin = new Thickness(8, 0, 6, 0) };
        box.SetBinding(TextBox.TextProperty, new Binding(nameof(SkillNotifierSettings.GlowUntilUsedLimitSeconds))
        {
            Source = settings,
            UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
        });
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                var binding = box.GetBindingExpression(TextBox.TextProperty);
                binding?.UpdateSource();
                binding?.UpdateTarget(); // the setting clamps it: show what was kept
                e.Handled = true;
            }
        };
        var apply = new Button { Content = "Apply to all", FontSize = 11, Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(8, 0, 0, 0) };
        apply.ToolTip = "Give every skill on this page this limit.";
        apply.Click += (_, _) =>
        {
            foreach (var skill in settings.Skills.ToList())
            {
                skill.GlowUntilUsedSeconds = settings.GlowUntilUsedLimitSeconds;
            }
        };
        return new WrapPanel
        {
            Margin = new Thickness(0, 4, 0, 4),
            Background = Brushes.Transparent,
            ToolTip = "A skill set to glow until used stops glowing when you use it, when detection pauses (game minimized or "
                + "closed, detection off, recalibration), and at the latest after this many seconds, in case the use wasn't seen.",
            Children =
            {
                new TextBlock { Text = "\"Glow until used\" limit", VerticalAlignment = VerticalAlignment.Center },
                box,
                new TextBlock { Text = "seconds (5-600)", VerticalAlignment = VerticalAlignment.Center },
                apply,
            },
        };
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
            foreach (var picked in await PickAsync("Add skills", null, adding: true, room))
            {
                Add(picked);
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

    /// <summary>Back to the glow style for all skills and the default colour; the other choices are kept.</summary>
    private void OnResetGlowClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            skill.UseGlowDefaults(
                _alerts?.GlowDefaults ?? GlowTuning.From(new AlertSettings()),
                _alerts?.DefaultGlowStyle ?? GlowStyle.SoftGlow,
                Settings.GlowUntilUsedLimitSeconds);
            skill.GlowColor = AlertColor.DefaultGlow.ToHex();
        }
    }

    private void OnSoundHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: WatchedSkill skill } host)
        {
            host.Content = _alerts?.CreateSoundOptions(skill);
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
