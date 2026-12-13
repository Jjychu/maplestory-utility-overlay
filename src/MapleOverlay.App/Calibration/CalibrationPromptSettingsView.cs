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
            "Ask me to calibrate when the game needs it", settings.Get<RecalibrationPromptSettings>().Enabled,
            on => Save(s => s.Enabled = on));
        AskToCalibrate.ToolTip =
            "The question shown when the game's size has no calibration, or a feature that is on needs more boxes. "
            + "Off: the Home page still shows it and calibration still works.";
        Children.Add(AskToCalibrate);

        Suggestion = SettingsUi.Button(
            $"Don't ask at {Suggested.Width}×{Suggested.Height}", () => Silence(Suggested),
            "Character select and the cash shop use this size, and there is nothing to watch there.");
        Children.Add(Suggestion);

        CalibratedList = new StackPanel();
        SilencedList = new StackPanel();
        if (profiles is not null)
        {
            Children.Add(SettingsUi.Label("Calibrated"));
            Children.Add(CalibratedList);
        }
        Children.Add(SettingsUi.Label("Don't ask at"));
        Children.Add(SilencedList);
        NewSize = new ComboBox { Width = 130, ToolTip = "A game resolution to stop asking about" };
        AddSize = SettingsUi.Button("+ Add", AddSelected);
        AddSize.Margin = new Thickness(8, 0, 0, 0);
        NewSize.SelectionChanged += (_, _) => AddSize.IsEnabled = NewSize.SelectedItem is PixelSize;
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { NewSize, AddSize } });

        // The prompt and the wizard change these while this page is away.
        IsVisibleChanged += (_, _) => Refresh();
        Refresh();
    }

    internal CheckBox AskToCalibrate { get; }

    internal Button Suggestion { get; }

    internal StackPanel CalibratedList { get; }

    internal StackPanel SilencedList { get; }

    internal ComboBox NewSize { get; }

    internal Button AddSize { get; }

    internal void Refresh()
    {
        var silenced = _settings.Get<RecalibrationPromptSettings>().SilencedSizes ?? [];
        var keys = _profiles?.ListKeys() ?? [];
        Suggestion.Visibility = silenced.Contains(Suggested.ToString()) || keys.Any(k => k.ClientSize == Suggested)
            ? Visibility.Collapsed
            : Visibility.Visible;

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
        NewSize.SelectedIndex = NewSize.Items.Count > 0 ? 0 : -1;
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

    private static void Fill(StackPanel list, IEnumerable<(string Text, Action Remove)> rows, string empty)
    {
        list.Children.Clear();
        foreach (var (text, remove) in rows)
        {
            var button = SettingsUi.Button("×", remove, "Remove");
            button.Margin = new Thickness(0);
            button.Padding = new Thickness(7, 0, 7, 1);
            list.Children.Add(SettingsUi.Row(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }, button));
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
