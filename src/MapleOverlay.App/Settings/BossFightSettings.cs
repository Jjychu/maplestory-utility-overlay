using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Settings;
using MapleOverlay.Vision.BossBar;

namespace MapleOverlay.App.Settings;

/// <summary>How boss fights are told, saved in the global <see cref="SectionKey"/> section.</summary>
internal sealed class BossFightSettings
{
    public const string SectionKey = "boss-fight";

    /// <summary>Seconds the boss HP bar must be gone, with the game's UI showing, before a fight counts as over.</summary>
    public int EndAfterSeconds { get; set; } = (int)BossFightTracker.DefaultEndAfter.TotalSeconds;

    /// <summary><see cref="EndAfterSeconds"/> within the tracker's limits (a hand-edited file may hold anything).</summary>
    public TimeSpan EndAfter => TimeSpan.FromSeconds(Math.Clamp(
        EndAfterSeconds, BossFightTracker.MinEndAfter.TotalSeconds, BossFightTracker.MaxEndAfter.TotalSeconds));
}

/// <summary>The "Boss fights" page under App: what counts as a boss fight, and the card with how long after the bar goes it ends.</summary>
internal sealed class BossFightsPageView : StackPanel
{
    public const string Title = "Boss fights";

    public BossFightsPageView(BossFightSettingsView settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Title(Title));
        var note = SettingsUi.Note(
            "A boss fight starts when the boss HP bar has been on screen for about half a second. It ends once the bar has been gone for the time below. "
            + "Cutscenes between phases don't count as a gap, because the game's UI is hidden then. "
            + "The \"Only in boss fights\" switches on the Skill notifier, Fatal and Summons pages use this.");
        note.Margin = new Thickness(note.Margin.Left, note.Margin.Top, note.Margin.Right, note.Margin.Bottom + 8);
        Children.Add(note);
        Children.Add(SettingsUi.Card("Fight ends", settings));
    }
}

/// <summary>The card on the Boss fights page: how long after the bar goes the fight ends.</summary>
internal sealed class BossFightSettingsView : StackPanel
{
    public BossFightSettingsView(ISettingsSection settings, Action<TimeSpan>? changed = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var seconds = settings.Get<BossFightSettings>().EndAfter.TotalSeconds;
        EndAfter = new Slider
        {
            Minimum = BossFightTracker.MinEndAfter.TotalSeconds,
            Maximum = BossFightTracker.MaxEndAfter.TotalSeconds,
            SmallChange = 1,
            LargeChange = 5,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            Value = seconds,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var value = new TextBlock { MinWidth = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        value.Text = Seconds(seconds);
        EndAfter.ValueChanged += (_, e) =>
        {
            value.Text = Seconds(e.NewValue);
            var saved = settings.Get<BossFightSettings>();
            saved.EndAfterSeconds = (int)e.NewValue;
            settings.Set(saved);
            changed?.Invoke(saved.EndAfter);
        };
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var label = new TextBlock { Text = "Fight ends after", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(value);
        row.Children.Add(EndAfter);
        row.ToolTip = ToolTipText;
        Children.Add(row);
    }

    public const string ToolTipText =
        "How long the boss HP bar must be gone, while the game's UI shows, before the fight counts as over. "
        + "Longer rides out a slow phase change; shorter ends the fight sooner after the boss dies.";

    internal Slider EndAfter { get; }

    private static string Seconds(double seconds) => string.Create(CultureInfo.InvariantCulture, $"{seconds:0} s");
}
