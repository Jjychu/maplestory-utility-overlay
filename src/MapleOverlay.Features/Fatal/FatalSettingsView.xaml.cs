using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;
using Microsoft.Win32;

namespace MapleOverlay.Features.Fatal;

/// <summary>The Fatal tracker's settings page. Its DataContext is a <see cref="FatalSettings"/>.</summary>
public partial class FatalSettingsView : UserControl
{
    // Big enough to read the digits; the size on the game is set in edit layout.
    private const double PreviewIconSize = 80;

    private readonly IModuleContext? _context;
    private readonly FatalWidgetViewModel _preview = new();
    private readonly Dictionary<FatalDisplayMode, RadioButton> _modes = [];
    // What "Undo all changes" goes back to: the settings as they were when this page was made.
    private FatalSettings? _opened;
    private readonly TimelineEditor _timeline = new(0, FatalSettings.MaxLeadSeconds, t => t == 0 ? "At 0" : $"{t}s", $"{FatalSettings.MaxLeadSeconds} s before", "At 0");
    private bool _filling;

    public FatalSettingsView(IModuleContext? context = null)
    {
        _context = context;
        InitializeComponent();
        DigitStyleBox.ItemsSource = DigitStyle.All;
        _preview.Size = PreviewIconSize;
        Preview.Content = new FatalWidget { DataContext = _preview };
        foreach (var option in FatalSettings.DisplayModeOptions)
        {
            var choice = new RadioButton
            {
                Content = option.Label,
                Margin = new Thickness(0, 0, 0, 4),
                ToolTip = option.ToolTip,
            };
            choice.SetResourceReference(StyleProperty, "Segment");
            choice.Checked += (_, _) =>
            {
                if (!_filling && Settings is { } settings)
                {
                    settings.DisplayMode = option.Mode;
                }
            };
            _modes[option.Mode] = choice;
            ModeChoices.Children.Add(choice);
        }
        TimeHost.Children.Add(_timeline);
        _timeline.AddRequested += AddTime;
        _timeline.RemoveRequested += RemoveTime;
        _timeline.Moved += (from, to) =>
        {
            if (Settings is { } settings)
            {
                SetTime(settings, to, true);
                SetTime(settings, from, false);
            }
        };
        _timeline.CanRemove = _ => _timeline.Times.Count > 1; // the last one stays: the switch is how the sound is turned off
        ApplyCompact(); // one card in both styles

        DataContextChanged += (_, e) =>
        {
            DigitColorHost.Content = e.NewValue is FatalSettings shown
                ? _context?.Alerts?.CreateColorOptions(shown.DigitColorChoice, shown, [.. DigitColor.Presets.Select(c => c.Hex)])
                : null;
            Watch(e.OldValue as FatalSettings, false);
            Watch(e.NewValue as FatalSettings, IsLoaded);
            _opened = null;
            if (e.NewValue is FatalSettings settings)
            {
                _opened = new FatalSettings();
                _opened.CopyFrom(settings);
            }
            Refresh();
        };
        // Subscribed only while shown: the module and the profile images outlive every copy of this page.
        Loaded += (_, _) =>
        {
            Watch(Settings, false);
            Watch(Settings, true);
            if (_context is not null)
            {
                _context.TemplateImages.Changed -= OnImagesChanged;
                _context.TemplateImages.Changed += OnImagesChanged;
            }
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            Watch(Settings, false);
            if (_context is not null)
            {
                _context.TemplateImages.Changed -= OnImagesChanged;
            }
        };
        Refresh();
    }

    private FatalSettings? Settings => DataContext as FatalSettings;

    private void Watch(FatalSettings? settings, bool on)
    {
        if (settings is null)
        {
            return;
        }
        if (on)
        {
            // Not the list's own event: it is emptied and refilled on a change, and this one comes once it is whole.
            settings.PropertyChanged += OnSettingChanged;
        }
        else
        {
            settings.PropertyChanged -= OnSettingChanged;
        }
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void OnImagesChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>Everything on the page that isn't bound, from the settings and the calibration.</summary>
    private void Refresh()
    {
        var icon = _context?.TemplateImages.Get(FatalModule.FatalIconId);
        MissingCard.Visibility = _context is not null && icon is null ? Visibility.Visible : Visibility.Collapsed;
        if (Settings is not { } settings)
        {
            return;
        }
        _preview.DigitSizePercent = settings.DigitSizePercent;
        _preview.DigitStyleId = settings.DigitStyleId;
        _preview.DigitColorHex = settings.DigitColorHex;
        _preview.SetIcon(icon);
        _preview.Show(TimeSpan.FromSeconds(12));
        SoundNameText.Text = settings.SoundPath is { } path ? Path.GetFileName(path) : "Built-in";
        BuiltInButton.Visibility = settings.SoundPath is null ? Visibility.Collapsed : Visibility.Visible;
        _filling = true;
        foreach (var (mode, choice) in _modes)
        {
            choice.IsChecked = mode == settings.DisplayMode;
        }
        _filling = false;
        ResetDigitsButton.Visibility = settings.DigitSizePercent == FatalSettings.DefaultDigitSizePercent
            ? Visibility.Hidden
            : Visibility.Visible;
        SoundSwitch.IsChecked = settings.PlaySound;
        SoundBody.Visibility = settings.PlaySound ? Visibility.Visible : Visibility.Collapsed;
        ShowTimes(settings);
        UndoButton.IsEnabled = _opened is not null && !settings.SameAs(_opened);
    }

    /// <summary>The times the sound plays at, in seconds before 0 (0 is "at 0"), longest first.</summary>
    private static List<int> Times(FatalSettings settings)
    {
        var times = settings.LeadAlertSeconds.ToList();
        if (settings.PlaySoundAtZero)
        {
            times.Add(0);
        }
        return times;
    }

    private void ShowTimes(FatalSettings settings)
    {
        var times = Times(settings);
        _timeline.CanAdd = times.Count <= FatalSettings.MaxLeadSeconds;
        _timeline.SetTimes(times);
    }

    /// <summary>Adds "at 0" if it is missing, else the first free time from 5 s before upwards.</summary>
    private void AddTime()
    {
        if (Settings is not { } settings)
        {
            return;
        }
        var times = Times(settings);
        var free = new[] { 0 }.Concat(Enumerable.Range(5, FatalSettings.MaxLeadSeconds - 4)).Concat(Enumerable.Range(1, 4))
            .Where(s => !times.Contains(s)).Cast<int?>().FirstOrDefault();
        if (free is { } seconds)
        {
            SetTime(settings, seconds, true);
            _timeline.Select(seconds);
        }
    }

    private void RemoveTime(int seconds)
    {
        if (Settings is { } settings)
        {
            SetTime(settings, seconds, false);
        }
    }

    private void SetTime(FatalSettings settings, int seconds, bool on)
    {
        if (seconds == 0)
        {
            settings.PlaySoundAtZero = on;
        }
        else if (on)
        {
            settings.AddLeadAlert(seconds);
        }
        else
        {
            settings.RemoveLeadAlert(seconds);
        }
        Refresh();
    }

    private void OnSoundSwitchClick(object sender, RoutedEventArgs e)
    {
        if (Settings is not { } settings)
        {
            return;
        }
        var on = SoundSwitch.IsChecked == true;
        if (on && Times(settings).Count == 0)
        {
            settings.PlaySoundAtZero = true;
        }
        settings.PlaySound = on;
        Refresh();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings && _opened is not null)
        {
            settings.CopyFrom(_opened);
            Refresh();
        }
    }

    private void OnResetDigitSizeClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings)
        {
            settings.DigitSizePercent = FatalSettings.DefaultDigitSizePercent;
        }
    }

    private void OnEditClick(object sender, RoutedEventArgs e) => _context?.Actions.EditLayout();

    private void OnCalibrateClick(object sender, RoutedEventArgs e) => _context?.Actions.Calibrate();

    private void OnChooseSoundClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Sound files (*.wav;*.mp3)|*.wav;*.mp3|All files|*.*", Title = "Choose an alert sound" };
        if (Settings is { } settings && dialog.ShowDialog() == true)
        {
            settings.SoundPath = dialog.FileName;
        }
    }

    private void OnBuiltInSoundClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings)
        {
            settings.SoundPath = null;
        }
    }

    private void OnPlaySoundClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings)
        {
            _context?.Alerts.Sound.Play(settings.SoundPath, settings.SoundVolume);
        }
    }
}
