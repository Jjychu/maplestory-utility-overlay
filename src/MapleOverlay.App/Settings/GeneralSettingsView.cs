using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Characters;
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
        QuickMenuSettingsView? quickMenu = null, Troubleshooting? troubleshooting = null, AppearanceSettingsView? appearance = null,
        CharacterDetectSettingsView? characterDetect = null)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(calibrationPrompt);
        ArgumentNullException.ThrowIfNull(updates);
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Title(Title));

        // One column, in this order.
        if (appearance is not null)
        {
            Children.Add(SettingsUi.Card("Appearance", appearance));
        }
        Children.Add(SettingsUi.Card("Overlay", overlay));
        if (quickMenu is not null)
        {
            Children.Add(SettingsUi.Card("Quick Menu", quickMenu));
        }
        if (characterDetect is not null)
        {
            Children.Add(SettingsUi.Card("Character Detection", characterDetect));
        }
        Children.Add(SettingsUi.Card("Calibration Prompt", calibrationPrompt));
        Children.Add(SettingsUi.Card("Updates", updates));
        if (troubleshooting is not null)
        {
            Children.Add(Card(troubleshooting));
        }
    }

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
