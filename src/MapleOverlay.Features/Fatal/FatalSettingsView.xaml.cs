using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core;
using Microsoft.Win32;

namespace MapleOverlay.Features.Fatal;

/// <summary>The Fatal tracker's settings page. Its DataContext is a <see cref="FatalSettings"/>.</summary>
public partial class FatalSettingsView : UserControl
{
    private readonly IModuleContext? _context;
    private readonly FatalWidgetViewModel _preview = new();

    public FatalSettingsView(IModuleContext? context = null)
    {
        _context = context;
        InitializeComponent();
        Preview.Content = new FatalWidget { DataContext = _preview };
        LeadChoice.ItemsSource = Enumerable.Range(FatalSettings.MinLeadSeconds, FatalSettings.MaxLeadSeconds - FatalSettings.MinLeadSeconds + 1).ToList();
        LeadChoice.SelectedItem = 5;
        DataContextChanged += (_, e) =>
        {
            Watch(e.OldValue as FatalSettings, false);
            Watch(e.NewValue as FatalSettings, true);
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
            settings.LeadAlertSeconds.CollectionChanged += OnLeadsChanged;
            settings.PropertyChanged += OnSettingChanged;
        }
        else
        {
            settings.LeadAlertSeconds.CollectionChanged -= OnLeadsChanged;
            settings.PropertyChanged -= OnSettingChanged;
        }
    }

    private void OnLeadsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void OnImagesChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>The preview, the sound's name, the "silent" hint and the calibration warning.</summary>
    private void Refresh()
    {
        var icon = _context?.TemplateImages.Get(FatalModule.FatalIconId);
        MissingCard.Visibility = _context is not null && icon is null ? Visibility.Visible : Visibility.Collapsed;
        if (Settings is not { } settings)
        {
            return;
        }
        _preview.Size = settings.IconSize;
        _preview.DigitSizePercent = settings.DigitSizePercent;
        _preview.SetIcon(icon);
        _preview.Show(TimeSpan.FromSeconds(12));
        SoundNameText.Text = settings.SoundPath is { } path ? Path.GetFileName(path) : "Built-in";
        SilentText.Visibility = settings.PlaySoundAtZero || settings.LeadAlertSeconds.Count > 0
            ? Visibility.Collapsed
            : Visibility.Visible;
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

    private void OnAddLeadClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings && LeadChoice.SelectedItem is int seconds)
        {
            settings.AddLeadAlert(seconds);
        }
    }

    private void OnRemoveLeadClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings && sender is FrameworkElement { Tag: int seconds })
        {
            settings.RemoveLeadAlert(seconds);
        }
    }
}
