using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Debug;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;

namespace MapleOverlay.App.Quickslots;

/// <summary>
/// Sets up the quickslot bar, as a section of the Skill notifier page: guesses it from a screenshot and, while the
/// section is open, draws the resulting grid over the game. Nothing is kept until the player saves. Screen-reading only.
/// </summary>
internal sealed class QuickslotSetupPanel : StackPanel
{
    private static readonly string[] Ratios = ["Default ratio", "Ideal ratio"];

    private readonly QuickslotService _service;
    private readonly IGameWindowTracker _gameWindow;
    private readonly IScreenshotSource _screenshots;
    private readonly Func<(string? UiScale, QuickslotBarSetup? Bar)> _saved;
    private readonly ComboBox _alignment = new() { ItemsSource = new[] { "Left aligned", "Right aligned" }, SelectedIndex = 1 };
    private readonly ComboBox _columns = new()
    {
        ItemsSource = Enumerable.Range(1, UiLayout.MaxQuickslotColumns).ToArray(),
        SelectedItem = UiLayout.MaxQuickslotColumns,
    };
    private readonly ComboBox _ratio = new() { ItemsSource = Ratios, SelectedIndex = 0 };
    private readonly TextBlock _status = SettingsUi.Note("");
    private readonly Button _save;
    private readonly UIElement _ratioRow;
    private DebugWindow? _preview;
    private Window? _host;

    public QuickslotSetupPanel(
        QuickslotService service, IGameWindowTracker gameWindow, IScreenshotSource screenshots,
        Func<(string? UiScale, QuickslotBarSetup? Bar)> saved)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _gameWindow = gameWindow ?? throw new ArgumentNullException(nameof(gameWindow));
        _screenshots = screenshots ?? throw new ArgumentNullException(nameof(screenshots));
        _saved = saved ?? throw new ArgumentNullException(nameof(saved));

        var detect = SettingsUi.Button("Detect again", async () => await DetectAsync());
        _save = SettingsUi.Button("Save", () =>
        {
            _service.Confirm(Chosen(), UiScale);
            _status.Text = "Saved.";
        });
        _save.SetResourceReference(StyleProperty, "Primary");
        foreach (var box in new[] { _alignment, _columns, _ratio })
        {
            box.SelectionChanged += (_, _) => _preview?.Redraw();
        }

        _status.Margin = new Thickness(0, 0, 0, 8);
        Children.Add(_status);
        _ratioRow = SettingsUi.Row(Text("In-game UI size"), Sized(_ratio));
        Children.Add(_ratioRow);
        Children.Add(SettingsUi.Row(Text("Bar"), Sized(_alignment)));
        Children.Add(SettingsUi.Row(Text("Columns"), Sized(_columns)));
        Children.Add(SettingsUi.Buttons(_save, detect));

        IsVisibleChanged += async (_, _) => await ShowPreviewAsync(IsVisible);
    }

    private string UiScale => ProfileResolver.UiScales[Math.Max(0, _ratio.SelectedIndex)];

    private static TextBlock Text(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private static ComboBox Sized(ComboBox box)
    {
        box.Width = 170;
        return box;
    }

    private async Task ShowPreviewAsync(bool show)
    {
        if (!show)
        {
            _preview?.Close();
            _preview = null;
            if (_host is not null)
            {
                _host.StateChanged -= OnHostStateChanged;
                _host = null;
            }
            return;
        }
        if (_preview is not null)
        {
            return;
        }
        _host = Window.GetWindow(this);
        if (_host is not null)
        {
            _host.StateChanged += OnHostStateChanged;
        }
        _preview = new DebugWindow(_gameWindow, Preview);
        _preview.SetActive(true);

        var (uiScale, bar) = _saved();
        _ratio.SelectedIndex = Math.Max(0, ProfileResolver.UiScales.ToList().IndexOf(uiScale ?? ""));
        if (bar is null || uiScale is null)
        {
            await DetectAsync();
        }
        else
        {
            Select(bar);
            _status.Text = "The boxes over the game show your quickslot bar. Change anything that doesn't line up, then Save.";
        }
    }

    // A minimized window (e.g. during edit layout) leaves its children "visible": take the boxes off the game anyway.
    private void OnHostStateChanged(object? sender, EventArgs e) => _preview?.SetActive(_host?.WindowState != WindowState.Minimized);

    private async Task DetectAsync()
    {
        _status.Text = "Looking at the game...";
        try
        {
            var screenshot = await _screenshots.GrabGameAsync(CancellationToken.None);
            if (QuickslotDetection.Detect(screenshot, UiScale) is { } guess)
            {
                _ratio.SelectedIndex = Math.Max(0, ProfileResolver.UiScales.ToList().IndexOf(guess.UiScale));
                Select(guess.Bar);
                _status.Text = "Check that the boxes over the game sit on your quickslots, correct anything that doesn't, then Save.";
            }
            else
            {
                _status.Text = "Couldn't find the quickslot bar. Set it below until the boxes over the game line up, then Save.";
            }
        }
        catch (ScreenshotException ex)
        {
            _status.Text = ex.Message;
        }
        _preview?.Redraw();
    }

    private void Select(QuickslotBarSetup bar)
    {
        _alignment.SelectedIndex = bar.Alignment == QuickslotAlignment.Left ? 0 : 1;
        _columns.SelectedItem = bar.Columns;
    }

    private QuickslotBarSetup Chosen() => new(
        _alignment.SelectedIndex == 0 ? QuickslotAlignment.Left : QuickslotAlignment.Right,
        (int)_columns.SelectedItem);

    // The chosen grid's cells, drawn over the game by the debug view's window.
    private DebugSnapshot Preview()
    {
        var bounds = _gameWindow.State.ClientBounds;
        // No ratio to pick where both draw the same.
        _ratioRow.Visibility = bounds.IsEmpty || UiLayout.UiScalesDiffer(new PixelSize(bounds.Width, bounds.Height))
            ? Visibility.Visible
            : Visibility.Collapsed;
        var grid = bounds.IsEmpty
            ? null
            : UiLayout.Quickslots(new PixelSize(bounds.Width, bounds.Height), UiScale, Chosen());
        _save.IsEnabled = grid is not null;
        if (grid is null)
        {
            return new DebugSnapshot([], ["This bar doesn't fit the game window."]);
        }
        var boxes = new List<DebugBox>();
        for (var row = 0; row < UiLayout.QuickslotRows; row++)
        {
            for (var column = 0; column < grid.Columns; column++)
            {
                var cell = grid.Cell(row, column);
                boxes.Add(new DebugBox(DebugBoxKind.Hit, "", cell.X, cell.Y, cell.Width, cell.Height));
            }
        }
        return new DebugSnapshot(boxes, ["Quickslot bar preview"]);
    }
}
