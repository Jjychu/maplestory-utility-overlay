using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MapleOverlay.App.Settings;

/// <summary>One thing calibration looks for, and whether it has it.</summary>
/// <param name="Optional">Missing is fine, so it is never drawn as a warning.</param>
/// <param name="Scaled">An icon other calibrations provide here, scaled: not missing, and drawn as "Scaled", as the wizard does.</param>
internal sealed record CalibrationItem(string Name, bool Found, bool Optional, bool Scaled = false);

/// <summary>How things stand, for the Home page.</summary>
/// <param name="BarSummary">The quickslot bar in words; null while it isn't set up.</param>
/// <param name="ShowBar">False when nothing uses the bar.</param>
internal sealed record HomeState(
    string Game, bool GameWarning, string Calibration, bool CalibrationWarning, IReadOnlyList<CalibrationItem> Items,
    string? BarSummary, bool ShowBar, bool DetectionOn, string DetectionStatus, string Hotkey, bool AutoDetect)
{
    // Records compare lists by reference; this is what tells whether the page needs drawing again.
    internal string Signature => ToString() + string.Join("|", Items);
}

/// <summary>What the Home page's buttons do.</summary>
internal sealed record HomeActions(
    Action Calibrate, Action SetUpBar, Action EditLayout, Action ChangeHotkey,
    Action ToggleAutoDetect);

/// <summary>
/// The first page: the game, calibration, the quickslot bar and automatic character detection at a glance, with amber on whatever needs
/// the player and its button on the same row.
/// </summary>
internal sealed class HomeView : StackPanel
{
    private readonly Func<HomeState> _state;
    private readonly HomeActions _actions;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _drawn;
    private bool _expanded;
    private readonly bool _compact;

    /// <param name="compact">Plain rows with a thin rule between them instead of cards.</param>
    public HomeView(Func<HomeState> state, HomeActions actions, bool compact = false)
    {
        _compact = compact;
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Refresh();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        };
        Refresh();
    }

    internal void Refresh()
    {
        var state = _state();
        if (state.Signature == _drawn)
        {
            return;
        }
        _drawn = state.Signature;
        Children.Clear();
        Children.Add(SettingsUi.Title("Home"));
        Children.Add(Wrap(Line("Game", state.Game, state.GameWarning, null)));
        Children.Add(Calibration(state));
        if (state.ShowBar)
        {
            Children.Add(Wrap(Line(
                "Quickslot Bar", state.BarSummary ?? "Not set up", state.BarSummary is null,
                SettingsUi.Button(state.BarSummary is null ? "Set up" : "Redo", _actions.SetUpBar))));
        }
        Children.Add(Wrap(Line(
            "Auto Detect",
            state.AutoDetect
                ? "On. Switches character by the name in game."
                : "Off. Can switch character by the name in game.",
            false,
            SettingsUi.Button(state.AutoDetect ? "Turn off" : "Turn on", () =>
            {
                _actions.ToggleAutoDetect();
                Refresh();
            }))));
        Children.Add(Wrap(Line(
            "Edit layout", "Move and resize overlays", false, SettingsUi.Button("Edit", _actions.EditLayout))));
        Children.Add(Wrap(Line(
            "Quick Menu", state.Hotkey, false, SettingsUi.Button("Change key", _actions.ChangeHotkey))));
    }

    private Border Calibration(HomeState state)
    {
        var button = SettingsUi.Button("Calibrate", _actions.Calibrate);
        if (state.CalibrationWarning)
        {
            button.SetResourceReference(StyleProperty, "Primary");
        }
        var line = Line("Calibration", state.Calibration, state.CalibrationWarning, button);
        if (state.Items.Count == 0)
        {
            return Wrap(line);
        }

        var items = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var item in state.Items)
        {
            var mark = new TextBlock
            {
                Text = item.Scaled ? "Scaled" : item.Found ? "Ready" : item.Optional ? "Optional" : "Missing",
            };
            mark.SetResourceReference(TextBlock.ForegroundProperty,
                item.Scaled ? "Theme.Accent" : item.Found ? "Theme.Ok" : item.Optional ? "Theme.Muted" : "Theme.Warn");
            items.Children.Add(SettingsUi.Row(new TextBlock { Text = item.Name }, mark));
        }
        var details = new Expander { Header = "Details", Content = items, IsExpanded = _expanded };
        details.SetResourceReference(StyleProperty, "SubExpander");
        details.Margin = new Thickness(110, 2, 0, 0);
        details.Expanded += (_, _) => _expanded = true;
        details.Collapsed += (_, _) => _expanded = false;
        return Wrap(new StackPanel { Children = { line, details } });
    }

    private Border Wrap(UIElement content) => _compact ? SettingsUi.PlainRow(content) : SettingsUi.Box(content);

    private static DockPanel Line(string name, string value, bool warning, FrameworkElement? control)
    {
        var label = new TextBlock { Text = name, Width = 110, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(label, Dock.Left);
        var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, warning ? "Theme.Warn" : "Theme.Muted");
        var line = new DockPanel { MinHeight = 26, Children = { label } };
        if (control is not null)
        {
            DockPanel.SetDock(control, Dock.Right);
            control.Margin = new Thickness(10, 0, 0, 0);
            control.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(control);
        }
        line.Children.Add(text);
        return line;
    }
}
