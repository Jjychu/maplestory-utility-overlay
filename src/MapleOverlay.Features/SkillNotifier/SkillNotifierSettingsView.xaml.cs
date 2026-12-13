using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>The skill notifier's settings page. Its DataContext is a <see cref="SkillNotifierSettings"/>.</summary>
public partial class SkillNotifierSettingsView : UserControl
{
    private readonly Action<WatchedSkill> _test;
    private readonly IQuickslots _quickslots;

    public SkillNotifierSettingsView(SkillNotifierSettings settings, Action<WatchedSkill> test, IQuickslots? quickslots = null,
        ICharacterData? character = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _test = test ?? throw new ArgumentNullException(nameof(test));
        _quickslots = quickslots ?? NoQuickslots.Instance;
        InitializeComponent();
        DataContext = settings;
        if (character is not null)
        {
            void ShowName(object? sender, EventArgs e) => CharacterText.Text = $"Skills of {character.Name} (switch in the tray)";
            ShowName(null, EventArgs.Empty);
            CharacterText.Visibility = Visibility.Visible;
            Loaded += (_, _) =>
            {
                character.Changed -= ShowName;
                character.Changed += ShowName;
                ShowName(null, EventArgs.Empty);
            };
            Unloaded += (_, _) => character.Changed -= ShowName;
        }
        settings.Skills.CollectionChanged += OnSkillsChanged;
        Unloaded += (_, _) => settings.Skills.CollectionChanged -= OnSkillsChanged;
        Loaded += (_, _) =>
        {
            settings.Skills.CollectionChanged -= OnSkillsChanged;
            settings.Skills.CollectionChanged += OnSkillsChanged;
            UpdateHints();
        };
        UpdateHints();
    }

    /// <summary>Quick glow colours offered next to the colour box.</summary>
    public static IReadOnlyList<string> PresetColors { get; } =
        ["#FFD54A", "#FF8C1A", "#FF3B3B", "#FF4FD8", "#8C6BFF", "#33B5FF", "#3BFF8C", "#FFFFFF"];

    private SkillNotifierSettings Settings => (SkillNotifierSettings)DataContext;

    private void OnSkillsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateHints();

    private void UpdateHints()
    {
        NoSkillsText.Visibility = Settings.Skills.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        AddButton.IsEnabled = Settings.Skills.Count < SkillNotifierSettings.MaxSkills;
    }

    /// <summary>Enter applies the typed limit (the setting clamps it; the box shows the clamped value).</summary>
    private void OnLimitKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            LimitBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            LimitBox.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            e.Handled = true;
        }
    }

    private void OnAddClick(object sender, RoutedEventArgs e) => AddSkill();

    private void OnNewSkillKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddSkill();
            e.Handled = true;
        }
    }

    private void AddSkill()
    {
        if (Settings.AddSkill(NewSkillName.Text) is not null)
        {
            NewSkillName.Text = "";
        }
    }

    private void OnSetupClick(object sender, RoutedEventArgs e) => _quickslots.ShowSetup();

    private async void OnPickSlotClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: WatchedSkill skill } button)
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
            var pictures = await _quickslots.CaptureCellsAsync();
            var picked = SlotPickerWindow.Pick(skill.Name, _quickslots.Columns, pictures, skill.Slot, Window.GetWindow(this));
            if (picked is { } choice)
            {
                skill.Icon = choice.Picture is { } picture ? SkillIcon.From(picture) : null;
                skill.Slot = choice.Slot;
            }
        }
        finally
        {
            button.IsEnabled = true;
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

    /// <summary>Back to the Alerts page's glow style and the default colour; the other choices are kept.</summary>
    private void OnResetGlowClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WatchedSkill skill })
        {
            skill.GlowStyle = null;
            skill.GlowColor = AlertColor.DefaultGlow.ToHex();
        }
    }

    private void OnPresetColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string color } element && FindSkill(element) is { } skill)
        {
            skill.GlowColor = color;
        }
    }

    /// <summary>The watched skill whose row contains <paramref name="element"/>.</summary>
    private static WatchedSkill? FindSkill(DependencyObject? element)
    {
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is FrameworkElement { DataContext: WatchedSkill skill })
            {
                return skill;
            }
        }
        return null;
    }
}
