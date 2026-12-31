using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MapleOverlay.Core;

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
    /// <summary>What is switched on, by feature, for the list at the bottom.</summary>
    public IReadOnlyList<AlertGroup> Alerts { get; init; } = [];

    // Records compare lists by reference; this is what tells whether the page needs drawing again.
    internal string Signature => ToString() + string.Join("|", Items)
        + string.Join("|", Alerts.Select(g => g.Page + string.Join(";", g.Alerts)));
}

/// <summary>What one feature has switched on.</summary>
/// <param name="Page">The feature's name, which is also the title of its settings page.</param>
internal sealed record AlertGroup(string Page, IReadOnlyList<ActiveAlert> Alerts);

/// <summary>What the Home page's buttons do.</summary>
internal sealed record HomeActions(
    Action Calibrate, Action SetUpBar, Action EditLayout, Action ChangeHotkey,
    Action ToggleAutoDetect)
{
    /// <summary>Opens the settings page with this title.</summary>
    public Action<string> OpenPage { get; init; } = _ => { };
}

/// <summary>
/// The first page: the game, calibration, the quickslot bar and automatic character detection at a glance, with amber on whatever needs
/// the player and its button on the same row. Below them, every banner, sound and glow that is switched on.
/// </summary>
internal sealed class HomeView : StackPanel
{
    private readonly Func<HomeState> _state;
    private readonly HomeActions _actions;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _drawn;
    private bool _expanded;

    public HomeView(Func<HomeState> state, HomeActions actions)
    {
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
                SettingsUi.Button(state.BarSummary is null ? "Set Up" : "Redo", _actions.SetUpBar))));
        }
        Children.Add(Wrap(Line(
            "Auto Detect",
            state.AutoDetect
                ? "On. Switches character by the name in game."
                : "Off. Can switch character by the name in game.",
            false,
            SettingsUi.Button(state.AutoDetect ? "Turn Off" : "Turn On", () =>
            {
                _actions.ToggleAutoDetect();
                Refresh();
            }))));
        Children.Add(Wrap(Line(
            "Edit Layout", "Move and resize overlays", false, SettingsUi.Button("Edit", _actions.EditLayout))));
        Children.Add(Wrap(Line(
            "Quick Menu", state.Hotkey, false, SettingsUi.Button("Change Key", _actions.ChangeHotkey))));
        // Last, so its length moves nothing above it.
        Children.Add(ActiveAlerts(state));
    }

    private StackPanel ActiveAlerts(HomeState state)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        panel.Children.Add(new TextBlock { Text = "Active Alerts", FontWeight = FontWeights.SemiBold });
        if (!state.DetectionOn)
        {
            panel.Children.Add(SettingsUi.Note("Detection is off, so nothing fires."));
            return panel;
        }
        var waiting = new List<string>();
        foreach (var group in state.Alerts)
        {
            waiting.AddRange(group.Alerts.Where(a => !a.Ready).Select(a => $"{a.Name} ({group.Page})"));
            var ready = group.Alerts.Where(a => a.Ready).ToList();
            if (ready.Count == 0)
            {
                continue;
            }
            var heading = SettingsUi.Note(group.Page);
            heading.Margin = new Thickness(0, 10, 0, 2);
            panel.Children.Add(heading);
            foreach (var alert in ready)
            {
                panel.Children.Add(AlertRow(group.Page, alert));
            }
        }
        if (panel.Children.Count == 1)
        {
            panel.Children.Add(SettingsUi.Note("Nothing is switched on."));
        }
        if (waiting.Count > 0)
        {
            panel.Children.Add(SettingsUi.Note($"Not set up yet, so not listed: {string.Join(", ", waiting)}"));
        }
        return panel;
    }

    private Border AlertRow(string page, ActiveAlert alert)
    {
        var name = new TextBlock { Text = alert.Name, TextWrapping = TextWrapping.Wrap };
        if (alert.Note.Length > 0)
        {
            var note = new System.Windows.Documents.Run($"  {alert.Note}");
            note.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Muted");
            name.Inlines.Add(note);
        }
        var kinds = new TextBlock { Text = Describe(alert.Kinds) };
        kinds.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        var content = SettingsUi.Row(name, kinds);
        content.Margin = default;
        var button = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = $"Open {page}" };
        button.SetResourceReference(StyleProperty, "Plain");
        button.Click += (_, _) => _actions.OpenPage(page);
        System.Windows.Automation.AutomationProperties.SetName(button, $"{alert.Name}: {Describe(alert.Kinds)}. Open {page}");
        var row = new Border { Child = button, Padding = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(0, 0, 0, 1) };
        row.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        return row;
    }

    internal static string Describe(AlertKinds kinds) => string.Join(", ", new (AlertKinds Kind, string Text)[]
    {
        (AlertKinds.Banner, "Banner"), (AlertKinds.Sound, "Sound"), (AlertKinds.Glow, "Glow"), (AlertKinds.ScreenGlow, "Screen Glow"),
    }.Where(k => kinds.HasFlag(k.Kind)).Select(k => k.Text));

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

    private static Border Wrap(UIElement content) => SettingsUi.PlainRow(content);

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
