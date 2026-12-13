using System.ComponentModel;
using System.Globalization;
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
        new("", "Default (set on the Skill notifier page)"),
        .. GlowStyles.All.Select(s => new SummonGlowStyleOption(s.Style.ToString(), s.Label)),
    ];

    private SummonSettings Settings => (SummonSettings)DataContext;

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
        if (e.PropertyName is nameof(Summon.IsMissing) or nameof(Summon.Enabled))
        {
            Refresh();
        }
    }

    private void OnCharacterChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        FillPresets();
        AddButton.IsEnabled = Settings.ClassSummons < SummonSettings.MaxClassSummons;
        CalibrateButton.Visibility = Settings.Summons.Any(s => s.Enabled) ? Visibility.Visible : Visibility.Collapsed;
        CalibrateButton.Content = Settings.Summons.Any(s => s.IsMissing) ? "Calibrate the icons" : "Recalibrate icons";
        if (_character is not null)
        {
            CharacterText.Text = $"Summons of {_character.Name}";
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
            AddPresetButton.IsEnabled = Settings.Presets.Count < SummonSettings.MaxPresets;
            DeletePresetButton.IsEnabled = Settings.Presets.Count > 1;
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
        }
    }

    private void OnAddPresetClick(object sender, RoutedEventArgs e) => Settings.AddPreset();

    private void OnClearPresetClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Clear preset",
            $"Clear the preset \"{Settings.PresetName}\"? Its class summons and summon settings are removed.", "Clear"))
        {
            Settings.ClearPreset();
        }
    }

    private void OnDeletePresetClick(object sender, RoutedEventArgs e)
    {
        if (_actions.Confirm("Delete preset", $"Delete the preset \"{Settings.PresetName}\" and its summon settings?", "Delete"))
        {
            Settings.RemovePreset();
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

    private void OnAddClick(object sender, RoutedEventArgs e) => Settings.AddClassSummon();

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

    private void OnMoveBannerClick(object sender, RoutedEventArgs e) => _actions.EditLayout();

    private void OnAddWarningClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Summon summon })
        {
            summon.AddWarning();
        }
    }

    private void OnRemoveWarningClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SummonWarning warning })
        {
            foreach (var summon in Settings.Summons)
            {
                summon.ExtraWarnings.Remove(warning);
            }
        }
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

    private void OnColorHostLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ContentControl { Content: null, DataContext: Summon summon } host)
        {
            host.Content = _alerts?.CreateColorOptions(summon, Settings);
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
