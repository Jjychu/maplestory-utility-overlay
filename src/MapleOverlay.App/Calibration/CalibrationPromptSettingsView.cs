using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Calibration;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The calibration prompt options on the "General" page: turn the prompt off, the sizes already calibrated (which can
/// be deleted) and the sizes it doesn't ask about (which can be added to and removed from).
/// </summary>
internal sealed class CalibrationPromptSettingsView : StackPanel
{
    /// <summary>Character select and the cash shop switch the game to this size.</summary>
    internal static readonly PixelSize Suggested = new(1366, 768);

    /// <summary>The sizes the game can be set to, plus the one character select and the cash shop use.</summary>
    internal static IReadOnlyList<PixelSize> GameSizes { get; } =
        [new(1024, 768), new(1280, 720), Suggested, new(1920, 1080), new(1920, 1200), new(2560, 1440)];

    private readonly ISettingsSection _settings;
    private readonly CalibrationProfileStore? _profiles;
    private readonly Func<string, bool> _confirm;
    private readonly Action _profilesChanged;

    /// <param name="profiles">Null leaves out the calibrated sizes.</param>
    /// <param name="confirm">Asks before deleting a calibration.</param>
    public CalibrationPromptSettingsView(
        ISettingsSection settings, CalibrationProfileStore? profiles = null, Func<string, bool>? confirm = null,
        Action? profilesChanged = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _profiles = profiles;
        _confirm = confirm ?? (question => Theme.AppDialog.Ask("MapleOverlay", question, "Delete", "Cancel", danger: true));
        _profilesChanged = profilesChanged ?? (() => { });

        AskToCalibrate = SettingsUi.Switch(
            "Ask Me to Calibrate When the Game Needs It", settings.Get<RecalibrationPromptSettings>().Enabled,
            on => Save(s => s.Enabled = on));
        AskToCalibrate.ToolTip =
            "The question shown when the game's size has no calibration, or a feature that is on needs more boxes. "
            + "Off: the Home page still shows it and calibration still works.";
        Children.Add(AskToCalibrate);

        CalibratedList = new WrapPanel();
        SilencedList = new WrapPanel();
        if (profiles is not null)
        {
            Children.Add(SettingsUi.Label("Calibrated"));
            Children.Add(CalibratedList);
        }
        NewSize = new ComboBox { Width = 130, ToolTip = "A game resolution to stop asking about. 1366×768 is what character select and the cash shop use." };
        AddSize = SettingsUi.Button("+ Add", AddSelected);
        AddSize.Margin = new Thickness(8, 0, 0, 0);
        NewSize.SelectionChanged += (_, _) => AddSize.IsEnabled = NewSize.SelectedItem is PixelSize;
        Children.Add(SettingsUi.Row(
            new TextBlock { Text = "Don't Ask At", VerticalAlignment = VerticalAlignment.Center },
            new StackPanel { Orientation = Orientation.Horizontal, Children = { NewSize, AddSize } }));
        SilencedList.HorizontalAlignment = HorizontalAlignment.Right;
        Children.Add(SilencedList);

        // The prompt and the wizard change these while this page is away.
        IsVisibleChanged += (_, _) => Refresh();
        Refresh();
    }

    internal CheckBox AskToCalibrate { get; }

    internal WrapPanel CalibratedList { get; }

    internal WrapPanel SilencedList { get; }

    internal ComboBox NewSize { get; }

    internal Button AddSize { get; }

    internal void Refresh()
    {
        var silenced = _settings.Get<RecalibrationPromptSettings>().SilencedSizes ?? [];
        var keys = _profiles?.ListKeys() ?? [];
        Fill(CalibratedList, keys.Select(key => (
            $"{key.ClientSize}, {key.UiScale} UI", (Action)(() => Delete(key)))), "Nothing yet.");
        Fill(SilencedList, silenced.Select(size => (
            size, (Action)(() =>
            {
                Save(s => s.SilencedSizes.Remove(size));
                Refresh();
            }))), "No sizes.");

        // Only the sizes not already on the list.
        NewSize.ItemsSource = GameSizes.Where(size => !silenced.Contains(size.ToString())).ToList();
        // Character select and the cash shop use this size, and there is nothing to watch there.
        var suggested = NewSize.Items.IndexOf(Suggested);
        NewSize.SelectedIndex = NewSize.Items.Count > 0 ? Math.Max(suggested, 0) : -1;
        NewSize.IsEnabled = AddSize.IsEnabled = NewSize.Items.Count > 0;
    }

    /// <summary>Adds the size picked in the list.</summary>
    internal void AddSelected()
    {
        if (NewSize.SelectedItem is PixelSize size)
        {
            Silence(size);
        }
    }

    private void Silence(PixelSize size)
    {
        Save(s => s.Silence(size));
        Refresh();
    }

    private void Delete(ProfileKey key)
    {
        if (_confirm($"Delete the calibration for {key.ClientSize} ({key.UiScale} UI)? This can't be undone."))
        {
            _profiles!.Delete(key);
            _profilesChanged();
            Refresh();
        }
    }

    /// <summary>One tag per entry (its text and a × to remove it), wrapping like the early warning times.</summary>
    private static void Fill(WrapPanel list, IEnumerable<(string Text, Action Remove)> rows, string empty)
    {
        list.Children.Clear();
        foreach (var (text, remove) in rows)
        {
            var label = new Border
            {
                Padding = new Thickness(10, 2, 4, 3), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center },
            };
            label.SetResourceReference(Border.BackgroundProperty, "Theme.Hover");
            label.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
            label.BorderThickness = new Thickness(1);
            label.CornerRadius = new CornerRadius(4);
            var button = new Button { Content = "\u00d7", ToolTip = "Delete", Margin = new Thickness(0) };
            button.SetResourceReference(StyleProperty, "Plain");
            button.Click += (_, _) => remove();
            list.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 4), Children = { label, button },
            });
        }
        if (list.Children.Count == 0)
        {
            list.Children.Add(SettingsUi.Note(empty));
        }
    }

    private void Save(Action<RecalibrationPromptSettings> change)
    {
        var value = _settings.Get<RecalibrationPromptSettings>();
        value.SilencedSizes ??= [];
        change(value);
        _settings.Set(value);
    }
}
