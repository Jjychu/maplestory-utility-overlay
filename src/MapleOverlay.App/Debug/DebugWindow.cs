using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Debug;

/// <summary>
/// The debug view: a transparent window over the game's client area that draws the calibrated region boxes and the
/// latest detector hits with their scores, refreshed about five times a second while shown. It is an
/// <see cref="AlertWindow"/>, so like the overlay it never takes focus and clicks pass through to the game.
/// </summary>
internal sealed class DebugWindow : AlertWindow
{
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(200);

    private readonly IGameWindowTracker _tracker;
    private readonly Func<DebugSnapshot> _snapshot;
    private readonly Canvas _canvas = new() { ClipToBounds = true };
    private readonly DispatcherTimer _timer;
    private PixelRect? _bounds;
    private bool _active;

    public DebugWindow(IGameWindowTracker tracker, Func<DebugSnapshot> snapshot)
    {
        _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        Title = "MapleOverlay Debug View";
        Width = 1;
        Height = 1;
        Content = _canvas;
        _timer = new DispatcherTimer(RefreshEvery, DispatcherPriority.Background, (_, _) => Redraw(), Dispatcher);
        _tracker.Changed += OnGameWindowChanged;
        Closed += (_, _) =>
        {
            _timer.Stop();
            _tracker.Changed -= OnGameWindowChanged;
        };
    }

    /// <summary>True while the debug view is switched on (it is only visible while the game window is too).</summary>
    public bool IsShown => _active;

    /// <summary>Switches the view on or off (the tray's "Debug view").</summary>
    public void SetActive(bool active)
    {
        _active = active;
        Apply(_tracker.State);
    }

    /// <summary>The boxes and labels currently drawn, for tests.</summary>
    internal int DrawnElementCount => _canvas.Children.Count;

    internal void Redraw()
    {
        if (!_active || _bounds is null)
        {
            return;
        }
        Draw(_snapshot(), PixelScale);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(() =>
        {
            if (_bounds is { } bounds)
            {
                PlaceInPixels(bounds);
            }
            Redraw();
        });
    }

    private void OnGameWindowChanged(object? sender, GameWindowState state) => Apply(state);

    private void Apply(GameWindowState state)
    {
        if (!_active || !state.CanOverlay)
        {
            _bounds = null;
            _timer.Stop();
            if (IsVisible)
            {
                Hide();
            }
            return;
        }

        _bounds = state.ClientBounds;
        EnsureHandle();
        PlaceInPixels(state.ClientBounds);
        if (!IsVisible)
        {
            Show();
            PlaceInPixels(state.ClientBounds);
        }
        _timer.Start();
        Redraw();
    }

    private void Draw(DebugSnapshot snapshot, double scale)
    {
        _canvas.Children.Clear();
        foreach (var box in snapshot.Boxes)
        {
            var brush = BrushFor(box.Kind);
            var x = PixelConversion.ToDips(box.X, scale);
            var y = PixelConversion.ToDips(box.Y, scale);
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = Math.Max(1, PixelConversion.ToDips(box.Width, scale)),
                Height = Math.Max(1, PixelConversion.ToDips(box.Height, scale)),
                Stroke = brush,
                StrokeThickness = box.Kind == DebugBoxKind.Region ? 1 : 2,
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            _canvas.Children.Add(rect);

            if (box.Label.Length == 0)
            {
                continue;
            }

            var label = Label(box.Label, brush);
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, Math.Max(0, Math.Min(x, Width - label.DesiredSize.Width)));
            Canvas.SetTop(label, Math.Max(0, y - 16));
            _canvas.Children.Add(label);
        }

        _canvas.Children.Add(Status(snapshot.Lines, new Size(Width, Height)));
    }

    /// <summary>The status lines at the top left, whole on screen however many there are: long ones wrap, what is too much for
    /// one column goes in more beside it, and all of it gets smaller if that isn't enough.</summary>
    internal static FrameworkElement Status(IReadOnlyList<string> lines, Size window)
    {
        const double Edge = 8, Column = 420, Inside = 16;
        var room = new Size(Math.Max(1, window.Width - (2 * Edge)), Math.Max(1, window.Height - (2 * Edge)));
        var text = new WrapPanel { Orientation = Orientation.Vertical, MaxHeight = Math.Max(1, room.Height - 10) };
        foreach (var line in lines)
        {
            text.Children.Add(new TextBlock
            {
                Text = line, Foreground = Brushes.White, FontSize = 11, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap,
                MaxWidth = Math.Max(1, Math.Min(Column, room.Width - Inside)), Margin = new Thickness(0, 0, 12, 0),
            });
        }
        var status = new Viewbox
        {
            StretchDirection = StretchDirection.DownOnly, MaxWidth = room.Width, MaxHeight = room.Height, IsHitTestVisible = false,
            Child = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x17, 0x19, 0x1E)), Padding = new Thickness(8, 5, 0, 5), CornerRadius = new CornerRadius(6), Child = text,
            },
        };
        Canvas.SetLeft(status, Edge);
        Canvas.SetTop(status, Edge);
        return status;
    }

    internal static Brush BrushFor(DebugBoxKind kind) => kind switch
    {
        DebugBoxKind.Hit => Brushes.LimeGreen,
        DebugBoxKind.Miss => Brushes.OrangeRed,
        _ => Brushes.DeepSkyBlue,
    };

    private static Border Label(string text, Brush foreground) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)),
        Padding = new Thickness(3, 0, 3, 0),
        IsHitTestVisible = false,
        Child = new TextBlock { Text = text, Foreground = foreground, FontSize = 11, FontFamily = new FontFamily("Consolas") },
    };
}
