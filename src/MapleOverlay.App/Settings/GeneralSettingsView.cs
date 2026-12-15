using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Theme;
using MapleOverlay.App.Updates;

namespace MapleOverlay.App.Settings;

/// <summary>The "Troubleshooting" card's actions.</summary>
internal sealed record Troubleshooting(
    Func<bool> DebugViewOn, Action<bool> SetDebugView, Action SaveScreenshot, Action OpenSettingsFolder);

/// <summary>The "General" page: the appearance, overlay, quick menu, calibration prompt and update options, one card each.</summary>
internal sealed class GeneralSettingsView : StackPanel
{
    public const string Title = "General";

    public GeneralSettingsView(OverlaySettingsView overlay, CalibrationPromptSettingsView calibrationPrompt, UpdatesSettingsView updates,
        QuickMenuSettingsView? quickMenu = null, Troubleshooting? troubleshooting = null, AppearanceSettingsView? appearance = null)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(calibrationPrompt);
        ArgumentNullException.ThrowIfNull(updates);
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Title(Title));

        // Two columns, so nothing needs scrolling; one when the window is narrow.
        var left = new StackPanel();
        var right = new StackPanel();
        if (quickMenu is not null)
        {
            left.Children.Add(SettingsUi.Card("Quick menu", quickMenu));
        }
        left.Children.Add(SettingsUi.Card("Updates", updates));
        if (appearance is not null)
        {
            right.Children.Add(SettingsUi.Card("Appearance", appearance));
        }
        right.Children.Add(SettingsUi.Card("Overlay", overlay));
        right.Children.Add(SettingsUi.Card("Calibration prompt", calibrationPrompt));
        if (troubleshooting is not null)
        {
            right.Children.Add(Card(troubleshooting));
        }

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        columns.Children.Add(left);
        columns.Children.Add(right);
        Children.Add(columns);
        void Place(bool narrow)
        {
            columns.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(right, narrow ? 0 : 1);
            Grid.SetRow(right, narrow ? 1 : 0);
            right.Margin = new Thickness(narrow ? 0 : 8, 0, 0, 0);
        }
        Place(false);
        columns.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
            {
                Place(e.NewSize.Width < NarrowWidth);
            }
        };
    }

    /// <summary>Below this width the two columns are stacked.</summary>
    private const double NarrowWidth = 540;

    private static Expander Card(Troubleshooting actions)
    {
        var debug = SettingsUi.Switch("Debug view", actions.DebugViewOn(), actions.SetDebugView);
        debug.ToolTip = "Boxes and scores over the game";
        var panel = new StackPanel
        {
            Children =
            {
                debug,
                SettingsUi.Buttons(
                    SettingsUi.Button("Save debug screenshot", actions.SaveScreenshot,
                        "Saves the game picture, plain and with the debug boxes, to Pictures\\MapleOverlay. Nothing is uploaded."),
                    SettingsUi.Button("Open settings folder", actions.OpenSettingsFolder)),
            },
        };
        var card = new Expander { Header = "Troubleshooting", Content = panel };
        card.SetResourceReference(StyleProperty, "CardExpander");
        card.IsVisibleChanged += (_, _) => debug.IsChecked = actions.DebugViewOn();
        return card;
    }
}
