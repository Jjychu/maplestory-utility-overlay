using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MapleOverlay.App.Theme;
using MapleOverlay.Calibration;
using MapleOverlay.Core;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The first step of calibration when the game window is bigger than the game (expanded UI): the player draws a box over
/// the scene, it snaps to a game size, and the arrow keys adjust it (<see cref="GameAreaEditor"/>). Skipped for a window that is
/// already a game size. <see cref="Result"/> is the saved choice: an area, or null for "use the whole window".
/// </summary>
internal sealed class GameAreaWindow : Window
{
    private readonly GameAreaEditor _editor;
    private readonly Canvas _canvas;
    private readonly Rectangle _box;
    private readonly TextBlock _label;
    private readonly TextBlock _status;
    private readonly double _labelOffset;
    private readonly MagnifierView _bottomLeft;
    private readonly MagnifierView _bottomRight;

    /// <summary>Pixels across each corner magnifier: few enough that the pixel grid shows.</summary>
    internal const int MagnifierSpan = 20;
    private Point? _dragStart;
    private bool _dragging;

    /// <summary>How far (in screenshot pixels) the mouse must move before a press counts as drawing; a plain click keeps the box.</summary>
    internal const double DragThreshold = 8;

    public GameAreaWindow(TemplateImage screenshot, GameArea? saved)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        _editor = new GameAreaEditor(screenshot.Width, screenshot.Height, saved);
        Title = "MapleOverlay: game area";
        Width = 1240;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        DarkTheme.Apply(this);

        // The picture is shown shrunk to fit (a 2348-wide window at about 0.4), so the box's line and label are sized in
        // screenshot pixels to still read at that scale.
        var unit = Math.Max(1.0, screenshot.Width / 1000.0);
        _box = new Rectangle
        {
            Stroke = Brushes.Gold, StrokeThickness = 3 * unit, Fill = new SolidColorBrush(Color.FromArgb(40, 255, 215, 0)),
            IsHitTestVisible = false,
        };
        _label = new TextBlock
        {
            Foreground = Brushes.Black, Background = Brushes.Gold, FontWeight = FontWeights.Bold, FontSize = 14 * unit,
            Padding = new Thickness(6 * unit, 2 * unit, 6 * unit, 2 * unit), IsHitTestVisible = false,
        };
        _labelOffset = 8 * unit;
        _canvas = new Canvas { Width = screenshot.Width, Height = screenshot.Height, Background = Brushes.Black, Focusable = true };
        _canvas.Children.Add(new Image { Source = BitmapConversion.ToBitmapSource(screenshot), Width = screenshot.Width, Height = screenshot.Height });
        RenderOptions.SetBitmapScalingMode(_canvas, BitmapScalingMode.HighQuality);
        _canvas.Children.Add(_box);
        _canvas.Children.Add(_label);
        _canvas.MouseLeftButtonDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseLeftButtonUp += OnUp;

        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        var intro = new TextBlock
        {
            Text = "The game window is bigger than the game. Draw a box over the game scene so MapleOverlay knows where it is. "
                + "If the whole window is the game, choose \"Use the whole window\".",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4),
        };
        var keys = new TextBlock { Text = GameAreaEditor.KeyHint, TextWrapping = TextWrapping.Wrap, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 8) };

        var save = AppDialog.Button("Save game area", "Primary");
        save.Click += (_, _) => Finish(_editor.Area);
        var whole = AppDialog.Button("Use the whole window", null);
        whole.Click += (_, _) => Finish(null);
        var cancel = AppDialog.Button("Cancel", null);
        cancel.IsCancel = true;
        cancel.Click += (_, _) =>
        {
            Cancelled = true;
            Close();
        };

        var image = BitmapConversion.ToBitmapSource(screenshot);
        _bottomLeft = Magnifier(image);
        _bottomRight = Magnifier(image);
        var magnifiers = new StackPanel
        {
            Margin = new Thickness(12, 0, 0, 0),
            Width = MagnifierView.ViewSize + 2,
            Children =
            {
                new TextBlock
                {
                    Text = "Check the edges pixel by pixel: the line should sit exactly on the edge of the game, with none of the "
                        + "dark border inside it and none of the game outside it.",
                    TextWrapping = TextWrapping.Wrap, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 8),
                },
                Caption("Bottom-left corner"),
                Framed(_bottomLeft),
                Caption("Bottom-right corner"),
                Framed(_bottomRight),
            },
        };
        DockPanel.SetDock(magnifiers, Dock.Right);

        var buttons = AppDialog.Buttons(cancel, whole, save);
        buttons.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(buttons, Dock.Bottom);
        var top = new StackPanel { Children = { intro, keys, _status } };
        DockPanel.SetDock(top, Dock.Top);
        Content = new DockPanel
        {
            Margin = new Thickness(14),
            Children = { top, buttons, magnifiers, new Viewbox { Stretch = Stretch.Uniform, Child = _canvas } },
        };

        PreviewKeyDown += OnKeyDown;
        ContentRendered += (_, _) =>
        {
            Activate();
            _canvas.Focus();
        };
        Refresh();
    }

    /// <summary>The player's choice when the window was closed with a button; meaningless if <see cref="Cancelled"/>.</summary>
    public GameArea? Result { get; private set; }

    public bool Cancelled { get; private set; } = true;

    private void Finish(GameArea? area)
    {
        Result = area;
        Cancelled = false;
        Close();
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(_canvas);
        _dragging = false;
        _canvas.Focus();
        _canvas.CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is { } start && e.LeftButton == MouseButtonState.Pressed)
        {
            var now = e.GetPosition(_canvas);
            _dragging |= Math.Abs(now.X - start.X) >= DragThreshold || Math.Abs(now.Y - start.Y) >= DragThreshold;
            if (_dragging && _editor.Draw((int)start.X, (int)start.Y, (int)now.X, (int)now.Y))
            {
                Refresh();
            }
        }
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        _dragStart = null;
        _dragging = false;
        _canvas.ReleaseMouseCapture();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        GameAreaKey? key = e.Key switch
        {
            Key.Left => GameAreaKey.Left,
            Key.Right => GameAreaKey.Right,
            Key.Up => GameAreaKey.Up,
            Key.Down => GameAreaKey.Down,
            _ => null,
        };
        if (key is null)
        {
            return;
        }
        e.Handled = true; // arrows must not move the focus between the buttons
        _editor.Press(key.Value, Keyboard.Modifiers.HasFlag(ModifierKeys.Control), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        Refresh();
    }

    private static MagnifierView Magnifier(System.Windows.Media.Imaging.BitmapSource image) =>
        new() { Image = image, FixedSpan = MagnifierSpan };

    private static TextBlock Caption(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) };

    private static Border Framed(MagnifierView view) =>
        new() { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = view, HorizontalAlignment = HorizontalAlignment.Left };

    private void Refresh()
    {
        var corners = _editor.Corners;
        var box = _editor.Area is { } shown ? new PixelRect(shown.Left, 0, shown.Width, shown.Height) : (PixelRect?)null;
        foreach (var (view, at) in new[] { (_bottomLeft, corners?.BottomLeft), (_bottomRight, corners?.BottomRight) })
        {
            view.Visibility = at is null ? Visibility.Hidden : Visibility.Visible;
            view.Box = box;
            if (at is { } center)
            {
                view.Center = center;
            }
        }

        if (_editor.Area is not { } area)
        {
            _box.Visibility = _label.Visibility = Visibility.Collapsed;
            _status.Text = $"Window: {_editor.WindowWidth}x{_editor.WindowHeight}. No box drawn yet.";
            return;
        }
        _box.Visibility = _label.Visibility = Visibility.Visible;
        _box.Width = area.Width;
        _box.Height = area.Height;
        Canvas.SetLeft(_box, area.Left);
        Canvas.SetTop(_box, 0);
        _label.Text = $"{_editor.Label}  (left edge {area.Left})";
        Canvas.SetLeft(_label, area.Left + _labelOffset);
        Canvas.SetTop(_label, _labelOffset);
        _status.Text = $"Window: {_editor.WindowWidth}x{_editor.WindowHeight}. Game: {_editor.Label}, starting {area.Left} px from the left.";
    }
}
