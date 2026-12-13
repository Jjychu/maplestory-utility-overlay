using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Debug;
using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;

namespace MapleOverlay.App.Quickslots;

/// <summary>
/// Sets up the quickslot bar: guesses it from a screenshot, draws the resulting grid over the game, and saves it
/// once the player says it lines up. Screen-reading only.
/// </summary>
internal sealed class QuickslotSetupWindow : Window
{
    private readonly QuickslotService _service;
    private readonly IGameWindowTracker _gameWindow;
    private readonly IScreenshotSource _screenshots;
    private readonly ComboBox _alignment = new() { ItemsSource = new[] { "Left", "Right" }, SelectedIndex = 1 };
    private readonly ComboBox _columns = new()
    {
        ItemsSource = Enumerable.Range(1, UiLayout.MaxQuickslotColumns).ToArray(),
        SelectedItem = UiLayout.MaxQuickslotColumns,
    };
    private readonly ComboBox _uiScale = new() { ItemsSource = ProfileResolver.UiScales };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
    private readonly Button _accept = new() { Content = "It lines up", Padding = new Thickness(10, 3, 10, 3), IsDefault = true };
    private DebugWindow? _preview;

    public QuickslotSetupWindow(
        QuickslotService service, IGameWindowTracker gameWindow, IScreenshotSource screenshots,
        string uiScale, QuickslotBarSetup? current)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _gameWindow = gameWindow ?? throw new ArgumentNullException(nameof(gameWindow));
        _screenshots = screenshots ?? throw new ArgumentNullException(nameof(screenshots));
        Title = "MapleOverlay quickslot bar";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _uiScale.SelectedItem = uiScale;
        if (current is not null)
        {
            Select(current);
        }

        var detect = new Button { Content = "Detect again", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
        detect.Click += async (_, _) => await DetectAsync();
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        cancel.Click += (_, _) => Close();
        _accept.Click += (_, _) =>
        {
            _service.Confirm(Chosen(), (string)_uiScale.SelectedItem);
            Close();
        };
        foreach (var box in new[] { _alignment, _columns, _uiScale })
        {
            box.SelectionChanged += (_, _) => _preview?.Redraw();
        }

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                _status,
                Row("Bar aligned", _alignment),
                Row("Columns", _columns),
                Row("In-game UI size", _uiScale),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 12, 0, 0),
                    Children = { detect, _accept, cancel },
                },
            },
        };

        Loaded += async (_, _) =>
        {
            _preview = new DebugWindow(_gameWindow, Preview);
            _preview.SetActive(true);
            if (current is null)
            {
                await DetectAsync();
            }
            else
            {
                _status.Text = "The boxes over the game show your quickslot bar. Change anything that doesn't line up.";
            }
        };
        Closed += (_, _) => _preview?.Close();
    }

    private async Task DetectAsync()
    {
        _status.Text = "Looking at the game...";
        try
        {
            var screenshot = await _screenshots.GrabGameAsync(CancellationToken.None);
            var found = QuickslotDetection.Detect(screenshot, (string)_uiScale.SelectedItem);
            if (found is { } guess)
            {
                _uiScale.SelectedItem = guess.UiScale;
                Select(guess.Bar);
                _status.Text = "Check that the boxes over the game sit on your quickslots, and correct anything that doesn't.";
            }
            else
            {
                _status.Text = "Couldn't find the quickslot bar. Set it below until the boxes over the game line up.";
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
        var grid = bounds.IsEmpty
            ? null
            : UiLayout.Quickslots(new PixelSize(bounds.Width, bounds.Height), (string)_uiScale.SelectedItem, Chosen());
        _accept.IsEnabled = grid is not null;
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

    private static DockPanel Row(string label, ComboBox box)
    {
        var text = new TextBlock { Text = label, Width = 120, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(text, Dock.Left);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { text, box } };
    }
}
