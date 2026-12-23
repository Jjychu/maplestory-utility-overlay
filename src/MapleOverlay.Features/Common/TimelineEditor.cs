using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MapleOverlay.Features.Common;

/// <summary>
/// One timeline for a list of times (seconds before something): a line with a small tag for each time sitting where it
/// falls, the longest at the left. Click a tag to pick it, drag it along the line to move it (a tag never lands on
/// another's time); "+ Time" adds one and "Remove" takes the picked one away. The page keeps the data: it sets
/// <see cref="SetTimes"/> and answers <see cref="Moved"/>, <see cref="AddRequested"/> and <see cref="RemoveRequested"/>.
/// Setting the same times again changes nothing on screen, so a drag is not interrupted when the page refreshes.
/// </summary>
public sealed class TimelineEditor : Grid
{
    private const double TagHeight = 22;
    private const double Pad = 20;
    private const int MaxLanes = 3;

    private readonly int _min;
    private readonly int _max;
    private readonly Func<int, string> _name;
    private readonly string _leftText;
    private readonly string _rightText;
    private readonly Canvas _canvas = new() { Margin = new Thickness(0, 2, 0, 0) };
    private readonly Button _add = new() { Content = "+ Time", Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _remove = new() { Content = "Remove", Padding = new Thickness(10, 2, 10, 3), ToolTip = "Remove the picked time" };
    private StackPanel? _buttons;
    private List<int> _times = [];
    private int? _selected;
    private int? _dragging;

    /// <param name="min">The latest time on the line (the right end), in the same unit as the times.</param>
    /// <param name="max">The earliest (the left end).</param>
    /// <param name="name">The text of a tag, for example "5s".</param>
    /// <param name="leftText">Under the left end.</param>
    /// <param name="rightText">Under the right end.</param>
    public TimelineEditor(int min, int max, Func<int, string> name, string leftText, string rightText)
    {
        _min = min;
        _max = max;
        _name = name;
        _leftText = leftText;
        _rightText = rightText;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(_canvas);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        buttons.Children.Add(_add);
        buttons.Children.Add(_remove);
        SetRow(buttons, 1);
        _buttons = buttons;
        Children.Add(buttons);

        _add.Click += (_, _) => AddRequested?.Invoke();
        _remove.Click += (_, _) =>
        {
            if (_selected is { } picked)
            {
                RemoveRequested?.Invoke(picked);
            }
        };
        _canvas.SizeChanged += (_, _) => Draw();
        _canvas.MouseLeftButtonDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseLeftButtonUp += OnUp;
        _canvas.LostMouseCapture += (_, _) => _dragging = null;
        Draw();
    }

    /// <summary>A tag was dragged: from this time to that one.</summary>
    public event Action<int, int>? Moved;

    public event Action? AddRequested;

    public event Action<int>? RemoveRequested;

    /// <summary>Whether "+ Time" is on (the list is full when it is not).</summary>
    public bool CanAdd
    {
        get => _add.IsEnabled;
        set => _add.IsEnabled = value;
    }

    /// <summary>"+ Time" and "Remove"; off for a line that only shows.</summary>
    public bool ShowButtons
    {
        set => _buttons!.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Which times may be removed (the last one stays on some pages).</summary>
    public Func<int, bool> CanRemove { get; set; } = _ => true;

    /// <summary>Times that cannot be dragged (the end of something), still picked and removed.</summary>
    public Func<int, bool> IsFixed { get; set; } = _ => false;

    /// <summary>The earliest-to-latest limit of a drag at the late end (the line itself may run further, as an end marker).</summary>
    public int DragMin { get; set; } = int.MinValue;

    public int? Selected => _selected;

    public IReadOnlyList<int> Times => _times;

    /// <summary>Shows these times. The same set as before changes nothing but the buttons.</summary>
    public void SetTimes(IEnumerable<int> times)
    {
        var next = times.Where(t => t >= _min && t <= _max).Distinct().OrderByDescending(t => t).ToList();
        if (!next.SequenceEqual(_times))
        {
            _times = next;
            if (_selected is { } picked && !_times.Contains(picked))
            {
                _selected = null;
            }
            Draw();
        }
        UpdateButtons();
    }

    /// <summary>Picks this time (it is picked by clicking; a page picks the one it has just added).</summary>
    public void Select(int? time)
    {
        _selected = time is { } t && _times.Contains(t) ? t : null;
        Draw();
        UpdateButtons();
    }

    private void UpdateButtons() => _remove.IsEnabled = _selected is { } picked && CanRemove(picked);

    private double TrackLeft => Pad;

    private double TrackRight => Math.Max(Pad + 1, _canvas.ActualWidth - Pad);

    private double XOf(int time) => TrackLeft + (_max - time) / (double)(_max - _min) * (TrackRight - TrackLeft);

    private int TimeAt(double x) =>
        Math.Clamp((int)Math.Round(_max - (x - TrackLeft) / (TrackRight - TrackLeft) * (_max - _min)), _min, _max);

    private void Draw()
    {
        _canvas.Children.Clear();
        if (_canvas.ActualWidth <= 2 * Pad)
        {
            _canvas.Height = TagHeight + 40;
            return;
        }
        var width = _canvas.ActualWidth;

        // The tags, left to right, each in the first row it fits in so close times do not cover one another.
        var tags = new List<(int Time, Border Tag, double Left, int Lane)>();
        var laneEnd = new double[MaxLanes];
        foreach (var time in _times)
        {
            var tag = MakeTag(time);
            tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var tagWidth = tag.DesiredSize.Width;
            var left = Math.Clamp(XOf(time) - tagWidth / 2, 0, Math.Max(0, width - tagWidth));
            var lane = Array.FindIndex(laneEnd, end => left >= end + 2);
            if (lane < 0)
            {
                lane = MaxLanes - 1;
            }
            laneEnd[lane] = left + tagWidth;
            tags.Add((time, tag, left, lane));
        }
        var lanes = tags.Count == 0 ? 1 : tags.Max(t => t.Lane) + 1;
        var trackY = lanes * TagHeight + 8;

        var line = new Rectangle { Width = TrackRight - TrackLeft, Height = 2, RadiusX = 1, RadiusY = 1 };
        line.SetResourceReference(Shape.FillProperty, "Theme.Control");
        Canvas.SetLeft(line, TrackLeft);
        Canvas.SetTop(line, trackY - 1);
        _canvas.Children.Add(line);

        AddLabel(_leftText, TrackLeft, trackY + 8, HorizontalAlignment.Left);
        AddLabel(_rightText, TrackRight, trackY + 8, HorizontalAlignment.Right);
        if (_min < 0 && _max > 0)
        {
            AddLabel("0", XOf(0), trackY + 8, HorizontalAlignment.Center);
        }

        foreach (var (time, tag, left, lane) in tags)
        {
            var x = XOf(time);
            var picked = time == _selected;
            var top = lane * TagHeight;
            var stem = new Rectangle { Width = 1, Height = Math.Max(1, trackY - top - 18) };
            stem.SetResourceReference(Shape.FillProperty, picked ? "Theme.Accent" : "Theme.Control");
            Canvas.SetLeft(stem, x);
            Canvas.SetTop(stem, top + 18);
            _canvas.Children.Add(stem);

            var dot = new Ellipse { Width = 8, Height = 8 };
            dot.SetResourceReference(Shape.FillProperty, picked ? "Theme.Accent" : "Theme.Muted");
            Canvas.SetLeft(dot, x - 4);
            Canvas.SetTop(dot, trackY - 4);
            _canvas.Children.Add(dot);

            Canvas.SetLeft(tag, left);
            Canvas.SetTop(tag, top);
            Panel.SetZIndex(tag, picked ? 2 : 1);
            _canvas.Children.Add(tag);
        }
        _canvas.Height = trackY + 26;
    }

    private void AddLabel(string text, double x, double y, HorizontalAlignment align)
    {
        var label = new TextBlock { Text = text, FontSize = 11 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = label.DesiredSize.Width;
        Canvas.SetLeft(label, align switch
        {
            HorizontalAlignment.Left => x - 4,
            HorizontalAlignment.Right => x - w + 4,
            _ => x - w / 2,
        });
        Canvas.SetTop(label, y);
        _canvas.Children.Add(label);
    }

    private Border MakeTag(int time)
    {
        var picked = time == _selected;
        var text = new TextBlock { Text = _name(time), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, picked ? "Theme.AccentText" : "Theme.Text");
        var tag = new Border
        {
            Child = text, Height = 18, Padding = new Thickness(7, 0, 7, 0), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
            Tag = time, Cursor = IsFixed(time) ? Cursors.Hand : Cursors.SizeWE,
            ToolTip = IsFixed(time) ? "Pick this time" : "Drag to move this time",
        };
        tag.SetResourceReference(Border.BackgroundProperty, picked ? "Theme.Accent" : "Theme.Hover");
        tag.SetResourceReference(Border.BorderBrushProperty, picked ? "Theme.Accent" : "Theme.Control");
        return tag;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null && !ReferenceEquals(node, _canvas); node = VisualTreeHelper.GetParent(node))
        {
            if (node is Border { Tag: int time })
            {
                _selected = time;
                _dragging = IsFixed(time) ? null : time;
                Draw();
                UpdateButtons();
                if (_dragging is not null)
                {
                    _canvas.CaptureMouse();
                }
                e.Handled = true;
                return;
            }
        }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_dragging is not { } from || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }
        var to = Math.Max(TimeAt(e.GetPosition(_canvas).X), DragMin);
        // Dragging past another tag leaves this one where it was, so two never merge into one.
        if (to == from || _times.Contains(to))
        {
            return;
        }
        _dragging = Move(from, to) ? to : from;
    }

    /// <summary>Moves a time (a drag does this at each step). False if <paramref name="to"/> is taken or out of range.</summary>
    public bool Move(int from, int to)
    {
        if (to == from || to < _min || to > _max || !_times.Contains(from) || _times.Contains(to))
        {
            return false;
        }
        _times = [.. _times.Select(t => t == from ? to : t).OrderByDescending(t => t)];
        _selected = to;
        Draw();
        UpdateButtons();
        Moved?.Invoke(from, to);
        return true;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = null;
        _canvas.ReleaseMouseCapture();
    }
}
