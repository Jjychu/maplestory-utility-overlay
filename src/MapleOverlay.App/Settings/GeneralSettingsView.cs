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

        // Collected in two lists only to keep the order below readable.
        var left = new StackPanel();
        var right = new StackPanel();
        if (quickMenu is not null)
        {
            left.Children.Add(SettingsUi.Card("Quick Menu", quickMenu));
        }
        if (characterDetect is not null)
        {
            left.Children.Add(SettingsUi.Card("Character Detection", characterDetect));
        }
        left.Children.Add(SettingsUi.Card("Updates", updates));
        if (appearance is not null)
        {
            right.Children.Add(SettingsUi.Card("Appearance", appearance));
        }
        right.Children.Add(SettingsUi.Card("Overlay", overlay));
        right.Children.Add(SettingsUi.Card("Calibration Prompt", calibrationPrompt));
        if (troubleshooting is not null)
        {
            right.Children.Add(Card(troubleshooting));
        }

        // One column, in this order.
        foreach (var card in left.Children.Cast<UIElement>().Concat(right.Children.Cast<UIElement>()).ToList())
        {
            (card is FrameworkElement { Parent: Panel parent } ? parent : null)?.Children.Remove(card);
            Children.Add(card);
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
