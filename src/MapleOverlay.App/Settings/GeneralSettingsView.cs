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
        CharacterDetectSettingsView? characterDetect = null, bool compact = false, ReadRateSettingsView? readRate = null)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(calibrationPrompt);
        ArgumentNullException.ThrowIfNull(updates);
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Title(Title));

        // One column, in this order. Compact folds each part into a section: Appearance open, the rest closed.
        UIElement Part(string title, UIElement content) => compact
            ? SettingsUi.Section(title, content, open: title == "Appearance")
            : SettingsUi.Card(title, content);
        if (appearance is not null)
        {
            Children.Add(Part("Appearance", appearance));
        }
        Children.Add(Part("Overlay", overlay));
        if (quickMenu is not null)
        {
            Children.Add(Part("Quick Menu", quickMenu));
        }
        if (characterDetect is not null)
        {
            Children.Add(Part("Character Detection", characterDetect));
        }
        if (readRate is not null)
        {
            Children.Add(Part("Screen Reading", readRate));
        }
        Children.Add(Part("Calibration Prompt", calibrationPrompt));
        Children.Add(Part("Updates", updates));
        if (troubleshooting is not null)
        {
            if (compact)
            {
                var body = TroubleshootingBody(troubleshooting, out var debugBox);
                var section = SettingsUi.Section("Troubleshooting", body);
                section.IsVisibleChanged += (_, _) => debugBox.IsChecked = troubleshooting.DebugViewOn();
                Children.Add(section);
            }
            else
            {
                Children.Add(Card(troubleshooting));
            }
        }
    }

    private static Expander Card(Troubleshooting actions)
    {
        var panel = TroubleshootingBody(actions, out var debug);
        var card = new Expander { Header = "Troubleshooting", Content = panel };
        card.SetResourceReference(StyleProperty, "CardExpander");
        card.IsVisibleChanged += (_, _) => debug.IsChecked = actions.DebugViewOn();
        return card;
    }

    private static StackPanel TroubleshootingBody(Troubleshooting actions, out CheckBox debug)
    {
        debug = SettingsUi.Switch("Debug view", actions.DebugViewOn(), actions.SetDebugView);
        debug.ToolTip = "Boxes and scores over the game";
        return new StackPanel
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
    }
}
