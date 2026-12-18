using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MapleOverlay.App.Settings;

/// <summary>The Home page as Better dark draws it: a game chip, one "next step" card and grouped overlay controls.</summary>
internal sealed partial class HomeView
{
    private void DrawBetterDark(HomeState state)
    {
        var roomy = SettingsLayout.GetIsRoomy(this);

        // Header: the title (and, roomy, a line under it) with the game's state as a chip beside it when compact.
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, roomy ? 12 : 10) };
        var titles = new StackPanel();
        titles.Children.Add(SettingsUi.Title("Home"));
        ((TextBlock)titles.Children[0]).Margin = new Thickness(0, 0, 0, 2);
        titles.Children.Add(Muted(roomy ? "Check your game connection and get your overlays ready." : "Set up your game window and overlays."));
        if (!roomy)
        {
            var chip = GameChip(state);
            DockPanel.SetDock(chip, Dock.Right);
            chip.VerticalAlignment = VerticalAlignment.Top;
            header.Children.Add(chip);
        }
        header.Children.Add(titles);
        Children.Add(header);

        if (roomy)
        {
            var row = new DockPanel();
            var chip = GameChip(state, sizeInChip: false);
            DockPanel.SetDock(chip, Dock.Right);
            row.Children.Add(chip);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = "Game connection", FontWeight = FontWeights.SemiBold });
            text.Children.Add(Muted(state.Game));
            row.Children.Add(text);
            Children.Add(SettingsUi.Box(row));
        }

        Children.Add(NextStep(state));

        var heading = new TextBlock { Text = "Overlay controls", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 8) };
        Children.Add(heading);
        var group = new StackPanel();
        if (state.ShowBar)
        {
            group.Children.Add(ControlRow("Quickslot bar", state.BarSummary ?? "Not set up", state.BarSummary is null,
                SettingsUi.Button(state.BarSummary is null ? "Set up" : "Realign quickslot bar", _actions.SetUpBar)));
        }
        group.Children.Add(ControlRow("Overlay layout", "Move and resize overlays", false, SettingsUi.Button("Edit layout", _actions.EditLayout)));
        group.Children.Add(ControlRow("Quick Menu", $"Current shortcut: {state.Hotkey}", false, SettingsUi.Button("Change key", _actions.ChangeHotkey)));
        ((Border)group.Children[^1]).BorderThickness = new Thickness(0);
        var box = SettingsUi.Box(group);
        box.Padding = new Thickness(0);
        box.SetValue(Border.ClipToBoundsProperty, true);
        Children.Add(box);
    }

    private Border GameChip(HomeState state, bool sizeInChip = true)
    {
        // "Found, 1280×720" shows as a teal "Game found" chip and the size beside it; anything else is one chip (amber when it needs attention).
        var found = state.Game.StartsWith("Found, ", StringComparison.Ordinal);
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var label = new TextBlock { Text = found ? "Game found" : state.Game, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 3, 9, 3), Child = label };
        if (state.GameWarning)
        {
            pill.SetResourceReference(Border.BackgroundProperty, "Theme.Danger");
            label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        }
        else
        {
            pill.SetResourceReference(Border.BackgroundProperty, "Theme.AccentSoft");
            label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.AccentBright");
        }
        panel.Children.Add(pill);
        if (found && sizeInChip)
        {
            var size = new TextBlock { Text = state.Game["Found, ".Length..].Replace("×", " × ", StringComparison.Ordinal), FontSize = 12, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            size.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
            panel.Children.Add(size);
        }
        var outer = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(5, 4, 5, 4), Child = panel };
        outer.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        outer.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        return outer;
    }

    private Border NextStep(HomeState state)
    {
        var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 14) };
        card.SetResourceReference(Border.BackgroundProperty, state.CalibrationWarning ? "BetterDark.NextStepBack" : "Theme.Card");
        card.SetResourceReference(Border.BorderBrushProperty, state.CalibrationWarning ? "BetterDark.NextStepLine" : "Theme.Line");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var calibrate = SettingsUi.Button("Calibrate", _actions.Calibrate);
        calibrate.Margin = new Thickness(8, 0, 0, 0);
        if (state.CalibrationWarning)
        {
            calibrate.SetResourceReference(StyleProperty, "Primary");
        }
        var items = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed };
        foreach (var item in state.Items)
        {
            var mark = new TextBlock { Text = item.Scaled ? "Scaled" : item.Found ? "Ready" : item.Optional ? "Optional" : "Missing" };
            mark.SetResourceReference(TextBlock.ForegroundProperty,
                item.Scaled ? "Theme.Accent" : item.Found ? "Theme.Ok" : item.Optional ? "Theme.Muted" : "Theme.Warn");
            items.Children.Add(SettingsUi.Row(new TextBlock { Text = item.Name }, mark));
        }
        if (state.Items.Count > 0)
        {
            var details = SettingsUi.Button(_expanded ? "Details ⌄" : "Details ›", () => { });
            details.Margin = new Thickness(0);
            details.Click += (_, _) =>
            {
                _expanded = !_expanded;
                items.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
                details.Content = _expanded ? "Details ⌄" : "Details ›";
            };
            buttons.Children.Add(details);
        }
        buttons.Children.Add(calibrate);

        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var kicker = new TextBlock { Text = state.CalibrationWarning ? "NEXT STEP" : "CALIBRATION", FontSize = 10.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 2) };
        kicker.SetResourceReference(TextBlock.ForegroundProperty, state.CalibrationWarning ? "Theme.Accent" : "Theme.Muted");
        title.Children.Add(kicker);
        title.Children.Add(new TextBlock { Text = state.Calibration, FontSize = 20, FontWeight = FontWeights.Bold });
        if (state.CalibrationWarning)
        {
            title.Children.Add(Muted("Calibrate the detected game window."));
        }
        var top = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(buttons);
        top.Children.Add(title);
        card.Child = new StackPanel { Children = { top, items } };
        return card;
    }

    private static Border ControlRow(string name, string value, bool warning, Button button)
    {
        button.Margin = new Thickness(10, 0, 0, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(button, Dock.Right);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold });
        var sub = Muted(value);
        if (warning)
        {
            sub.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        }
        text.Children.Add(sub);
        var row = new Border { Padding = new Thickness(14, 10, 14, 10), Child = new DockPanel { Children = { button, text } } };
        row.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        row.BorderThickness = new Thickness(0, 0, 0, 1);
        return row;
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return block;
    }
}
