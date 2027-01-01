using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MapleOverlay.Features.Common;

/// <summary>
/// The alert times of a page on one row: a round dot per time holding its seconds (a check where the thing is ready or
/// ends), a banner icon above it and a sound icon below, each clicked to switch that one off or on. The last 10 s take most
/// of the width, dots that would overlap are nudged apart, and the countdown is a shaded stretch of the line.
/// Double-click the line to add a time, drag a dot to move it, double-click it to type the seconds, and remove it with its
/// x or Delete. A single click never adds or types. The page keeps the data: it sets <see cref="SetTimes"/> and answers
/// the events.
/// </summary>
public sealed class AlertTimeline : FrameworkElement
{
    internal const double DotSize = 22;
    private const double IconHeight = 13;
    private const double Spacing = DotSize + 2;
    private const double Pad = 14;
    private const double DotTop = IconHeight;
    private const double LineY = DotTop + (DotSize / 2);
    private const double SoundTop = DotTop + DotSize;
    private const double LabelHeight = 13;

    // The end labels sit beside the line where the line keeps at least this much width, under the icons where it doesn't.
    private const double NarrowestBesideLabels = 300;

    private const double DragThreshold = 3;
    private const int Soon = 10;

    private const string BannerGlyph = "\uE8BD";
    private const string SoundGlyph = "\uE767";
    private const string CheckGlyph = "\uE73E";

    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // No box: only a faint highlight under the pointer.
    private static readonly ControlTemplate Bare = (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
        "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
        "<Border x:Name='Back' Background='Transparent' CornerRadius='4'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>" +
        "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'>" +
        "<Setter TargetName='Back' Property='Background' Value='#22808080'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

    private readonly int _min;
    private readonly int _max;
    private readonly string _leftText;
    private readonly string _rightText;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private List<int> _times = [];
    private int? _selected;
    private int? _pressed;
    private Point _pressPoint;
    private bool _dragging;
    private bool _pressedFixed; // the press was on the fixed time, which can't be dragged
    private bool _typeOnRelease;
    private TextBox? _editor;
    private string _drawn = "";

    /// <summary>No banner and sound icons: the times are only when something plays.</summary>
    public bool DotsOnly { get; init; }

    // Without the icons everything moves up by the banner icon's room.
    private double Lift => DotsOnly ? IconHeight : 0;

    private double _leftPad = Pad;
    private double _rightPad = Pad;
    private bool _labelsBeside;

    // The height of the line with its dots and icons, without the labels.
    private double Strip => DotsOnly ? DotSize + 2 : SoundTop + IconHeight;

    private double CanvasHeight => _labelsBeside ? Strip : Strip + LabelHeight - (DotsOnly ? 0 : 1);

    // Times after the end have "0" under the line, so their labels stay there too.
    private void Fit(double width)
    {
        var left = TextWidth(_leftText);
        var right = TextWidth(_rightText);
        _labelsBeside = _min >= 0 && width - left - right - (2 * (Pad + 4)) >= NarrowestBesideLabels;
        _leftPad = _labelsBeside ? left + Pad + 4 : Pad;
        _rightPad = _labelsBeside ? right + Pad + 4 : Pad;
    }

    private static double TextWidth(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 11 };
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return block.DesiredSize.Width;
    }

    /// <param name="min">The latest time (the right end); below 0 for times after the end.</param>
    /// <param name="max">The earliest (the left end).</param>
    public AlertTimeline(int min, int max, string leftText, string rightText)
    {
        _min = min;
        _max = max;
        _leftText = leftText;
        _rightText = rightText;
        Focusable = true;
        Margin = new Thickness(0, 2, 0, 2);
        AddVisualChild(_canvas);
        AddLogicalChild(_canvas);
        _canvas.MouseLeftButtonDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseLeftButtonUp += OnUp;
        _canvas.LostMouseCapture += (_, _) => (_pressed, _dragging) = (null, false);
        _canvas.SizeChanged += (_, _) => Draw();
        AutomationProperties.SetName(this, "Alert Times");
        Draw();
    }

    public event Action<int>? AddRequested;

    public event Action<int>? RemoveRequested;

    /// <summary>A dot was dragged, typed or nudged: from this time to that one.</summary>
    public event Action<int, int>? Moved;

    public event Action<int>? BannerToggled;

    public event Action<int>? SoundToggled;

    public Func<int, bool> BannerOn { get; set; } = _ => true;

    public Func<int, bool> SoundOn { get; set; } = _ => true;

    /// <summary>The tab's Banner switch: off fades every banner icon and keeps each time's own choice.</summary>
    public bool BannerEnabled { get; set; } = true;

    public bool SoundEnabled { get; set; } = true;

    /// <summary>The countdown's length in seconds (0: none): a shaded stretch before 0.</summary>
    public int Countdown { get; set; }

    /// <summary>A mark for each second of the countdown: its sound is on.</summary>
    public bool CountdownSound { get; set; }

    public bool CanAdd { get; set; } = true;

    /// <summary>The times are those of several things that differ: dashed dots, with nothing to click. Disable it too.</summary>
    public bool Differs { get; set; }

    /// <summary>The time shown as a check, which never moves and is never typed (ready, or the end).</summary>
    public int? Fixed { get; set; }

    public Func<int, bool> CanRemove { get; set; } = _ => true;

    /// <summary>The earliest-to-latest limit of a move at the late end. A free <see cref="Fixed"/> time can still be taken.</summary>
    public int DragMin { get; set; } = int.MinValue;

    // How late the time at "from" can go: onto the fixed time too while no other dot holds it.
    private int Latest(int from) =>
        Fixed is { } end && (from == end || !_times.Contains(end)) ? Math.Min(end, DragMin) : DragMin;

    public int? Selected => _selected;

    public IReadOnlyList<int> Times => _times;

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) => _canvas;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width;
        Fit(width);
        _canvas.Height = CanvasHeight;
        _canvas.Measure(new Size(width, CanvasHeight));
        return new Size(0, CanvasHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _canvas.Width = finalSize.Width;
        _canvas.Arrange(new Rect(finalSize));
        return finalSize;
    }

    /// <summary>Shows these times, redrawing only if something shown has changed, so a drag is not interrupted.</summary>
    public void SetTimes(IEnumerable<int> times)
    {
        _times = [.. times.Where(t => t >= _min && t <= _max).Distinct().OrderDescending()];
        if (_selected is { } picked && !_times.Contains(picked))
        {
            _selected = null;
        }
        if (Signature() != _drawn)
        {
            Draw();
        }
    }

    public void Select(int? time)
    {
        _selected = time is { } t && _times.Contains(t) ? t : null;
        Draw();
    }

    /// <summary>Moves a time. False if <paramref name="to"/> is taken or out of range.</summary>
    public bool Move(int from, int to)
    {
        if (to == from || (from == Fixed && !_dragging) || to < _min || to > _max || !_times.Contains(from) || _times.Contains(to))
        {
            return false;
        }
        _times = [.. _times.Select(t => t == from ? to : t).OrderDescending()];
        _selected = to;
        Moved?.Invoke(from, to);
        Draw();
        return true;
    }

    /// <summary>A double click on the empty line: a time at <paramref name="seconds"/>, if there is room for one.</summary>
    internal void Add(int seconds)
    {
        seconds = Math.Clamp(seconds, _min, _max);
        // The end can be put back even with every other place taken.
        if (!_times.Contains(seconds) && (CanAdd || seconds == Fixed))
        {
            AddRequested?.Invoke(seconds);
            Select(seconds);
        }
    }

    internal void Remove(int time)
    {
        if (_times.Contains(time) && CanRemove(time))
        {
            RemoveRequested?.Invoke(time);
        }
    }

    private string Signature() => string.Join(';',
        _times.Select(t => $"{t},{BannerOn(t)},{SoundOn(t)},{CanRemove(t)}"))
        + $"|{BannerEnabled},{SoundEnabled},{Countdown},{CountdownSound},{CanAdd},{Differs},{_selected}";

    // The line in three stretches, each with its share of the width: up to 10 s before, the last 10 s, and after the end.
    private (double From, double To, double Share)[] Stretches()
    {
        var after = _min < 0 ? 0.25 : 0;
        return
        [
            (_max, Soon, 0.4 * (1 - after)),
            (Soon, 0, 0.6 * (1 - after)),
            (0, _min, after),
        ];
    }

    private double Track => Math.Max(1, _canvas.ActualWidth - _leftPad - _rightPad);

    internal double XOf(double time)
    {
        var x = _leftPad;
        foreach (var (from, to, share) in Stretches())
        {
            if (share <= 0)
            {
                continue;
            }
            if (time >= to)
            {
                return x + ((from - time) / (from - to) * share * Track);
            }
            x += share * Track;
        }
        return x;
    }

    internal int TimeAt(double x)
    {
        var start = _leftPad;
        foreach (var (from, to, share) in Stretches())
        {
            var width = share * Track;
            if (share > 0 && x <= start + width)
            {
                return Math.Clamp((int)Math.Round(from - ((x - start) / width * (from - to))), _min, _max);
            }
            start += width;
        }
        return _min;
    }

    // Where each dot sits: at its time, pushed apart where two would overlap, never past either end.
    internal IReadOnlyDictionary<int, double> Places()
    {
        var x = _times.Select(t => XOf(t)).ToArray();
        if (Differs && _times.Count * Spacing > Track)
        {
            return _times.Zip(x).ToDictionary(p => p.First, p => p.Second); // more than fit side by side
        }
        for (var i = 1; i < x.Length; i++)
        {
            x[i] = Math.Max(x[i], x[i - 1] + Spacing);
        }
        for (var i = x.Length - 1; i >= 0; i--)
        {
            var most = i == x.Length - 1 ? _leftPad + Track : x[i + 1] - Spacing;
            x[i] = Math.Min(x[i], most);
        }
        return _times.Zip(x).ToDictionary(p => p.First, p => p.Second);
    }

    private void Draw()
    {
        _drawn = Signature();
        _editor = null;
        _canvas.Children.Clear();
        if (_canvas.ActualWidth <= 2 * Pad)
        {
            return;
        }
        Fit(_canvas.ActualWidth);
        Line(_leftPad, _leftPad + Track, 2, "Theme.Control");
        if (Countdown > 0)
        {
            var from = XOf(Math.Min(Countdown, _max));
            var shade = Line(from, XOf(0), 10, "Theme.AccentSoft");
            shade.ToolTip = $"Countdown: the last {Countdown} s";
            shade.Name = "CountdownShade";
            if (CountdownSound && SoundEnabled)
            {
                for (var second = 1; second <= Math.Min(Countdown, _max); second++)
                {
                    var mark = new Rectangle { Width = 1, Height = 6, IsHitTestVisible = false };
                    mark.SetResourceReference(Shape.FillProperty, "Theme.Accent");
                    Place(mark, XOf(second) - 0.5, LineY - Lift - 3);
                }
            }
        }
        if (_labelsBeside)
        {
            Label(_leftText, 4, HorizontalAlignment.Left, LineY - Lift - 8);
            Label(_rightText, _canvas.ActualWidth - 4, HorizontalAlignment.Right, LineY - Lift - 8);
        }
        else
        {
            Label(_leftText, _leftPad, HorizontalAlignment.Left, Strip - 1);
            Label(_rightText, _leftPad + Track, HorizontalAlignment.Right, Strip - 1);
        }
        if (_min < 0)
        {
            Label("0", XOf(0), HorizontalAlignment.Center, Strip - 1);
        }
        foreach (var (time, x) in Places())
        {
            Dot(time, x);
        }
    }

    private Rectangle Line(double from, double to, double height, string brush)
    {
        var line = new Rectangle { Width = Math.Max(0, to - from), Height = height, RadiusX = 1, RadiusY = 1 };
        line.SetResourceReference(Shape.FillProperty, brush);
        Place(line, from, LineY - Lift - (height / 2));
        return line;
    }

    private void Place(UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        _canvas.Children.Add(element);
    }

    private void Label(string text, double x, HorizontalAlignment align, double top)
    {
        var label = new TextBlock { Text = text, FontSize = 11, IsHitTestVisible = false };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = label.DesiredSize.Width;
        Place(label, align switch
        {
            HorizontalAlignment.Left => x - 4,
            HorizontalAlignment.Right => x - width + 4,
            _ => x - (width / 2),
        }, top);
    }

    private string TimeName(int time) => time == Fixed ? "the end" : $"{time.ToString(CultureInfo.InvariantCulture)} s";

    private void Dot(int time, double x)
    {
        var picked = time == _selected;
        var check = time == Fixed;
        var text = new TextBlock
        {
            Text = check ? CheckGlyph : time.ToString(CultureInfo.InvariantCulture), FontSize = check ? 12 : 11,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        if (check)
        {
            text.FontFamily = Icons;
        }
        text.SetResourceReference(TextBlock.ForegroundProperty, picked ? "Theme.AccentText" : "Theme.Text");
        var dot = new Border
        {
            Child = text, Width = DotSize, Height = DotSize, CornerRadius = new CornerRadius(DotSize / 2),
            BorderThickness = new Thickness(1), Tag = time, Cursor = check ? Cursors.Hand : Cursors.SizeWE,
            ToolTip = check ? "Click to pick" : "Drag to move, double-click to type the seconds",
        };
        dot.SetResourceReference(Border.BackgroundProperty, picked ? "Theme.Accent" : "Theme.Hover");
        dot.SetResourceReference(Border.BorderBrushProperty, picked ? "Theme.Accent" : "Theme.Control");

        if (Differs)
        {
            dot.BorderThickness = new Thickness(0);
            var dashes = new Ellipse { Width = DotSize, Height = DotSize, StrokeThickness = 1, StrokeDashArray = [3, 2], IsHitTestVisible = false };
            dashes.SetResourceReference(Shape.StrokeProperty, "Theme.Muted");
            Place(dot, x - (DotSize / 2), DotTop - Lift);
            Place(dashes, x - (DotSize / 2), DotTop - Lift);
            return;
        }

        var counted = !check && time >= 1 && time <= Countdown && BannerEnabled;
        var banner = Icon(
            "Banner" + time, BannerGlyph, BannerEnabled && BannerOn(time),
            counted && BannerOn(time) ? "The countdown shows instead of this banner"
                : BannerOn(time) ? $"Turn off the banner at {TimeName(time)}" : $"Turn on the banner at {TimeName(time)}",
            () => BannerToggled?.Invoke(time));
        if (counted && BannerOn(time))
        {
            banner.Background = Brushes.Transparent;
            ((TextBlock)banner.Content).SetResourceReference(TextBlock.ForegroundProperty, "Theme.Accent");
            ((TextBlock)banner.Content).Opacity = 0.7;
        }
        var sound = Icon(
            "Sound" + time, SoundGlyph, SoundEnabled && SoundOn(time),
            SoundOn(time) ? $"Turn off the sound at {TimeName(time)}" : $"Turn on the sound at {TimeName(time)}",
            () => SoundToggled?.Invoke(time));

        var group = new Canvas { Width = DotSize, Height = SoundTop + IconHeight };
        Canvas.SetTop(dot, DotTop);
        Canvas.SetTop(sound, SoundTop);
        group.Children.Add(dot);
        if (!DotsOnly)
        {
            group.Children.Add(banner);
            group.Children.Add(sound);
        }
        if (CanRemove(time))
        {
            var cross = new Button
            {
                Name = "Remove", Template = Bare, Width = 12, Height = 12, Focusable = false, Cursor = Cursors.Hand,
                Content = new TextBlock { Text = "\uE711", FontFamily = Icons, FontSize = 8 },
                ToolTip = $"Remove {TimeName(time)}", Visibility = picked ? Visibility.Visible : Visibility.Hidden,
            };
            cross.SetResourceReference(Control.ForegroundProperty, "Theme.Text");
            AutomationProperties.SetName(cross, $"Remove {TimeName(time)}");
            cross.Click += (_, _) => Remove(time);
            Canvas.SetLeft(cross, DotSize - 6);
            Canvas.SetTop(cross, DotTop - 7);
            group.Children.Add(cross);
            group.MouseEnter += (_, _) => cross.Visibility = Visibility.Visible;
            group.MouseLeave += (_, _) => cross.Visibility = picked ? Visibility.Visible : Visibility.Hidden;
        }
        Panel.SetZIndex(group, picked ? 2 : 1);
        Place(group, x - (DotSize / 2), -Lift);
    }

    private static Button Icon(string name, string glyph, bool on, string tip, Action toggle)
    {
        var picture = new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 11, Opacity = on ? 1 : 0.3 };
        picture.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text");
        var button = new Button
        {
            Template = Bare, Content = picture, Width = DotSize, Height = IconHeight, Focusable = false, Cursor = Cursors.Hand,
            ToolTip = tip, Tag = name,
        };
        AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => toggle();
        return button;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        e.Handled = true;
        for (var node = e.OriginalSource as DependencyObject; node is not null && !ReferenceEquals(node, _canvas); node = VisualTreeHelper.GetParent(node))
        {
            if (node is Border { Tag: int time })
            {
                Grab(time);
                _pressPoint = e.GetPosition(_canvas);
                _typeOnRelease = e.ClickCount == 2 && time != Fixed;
                Draw();
                _canvas.CaptureMouse();
                return;
            }
        }
        if (e.ClickCount == 2)
        {
            Add(TimeAt(e.GetPosition(_canvas).X));
        }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } from || e.LeftButton != MouseButtonState.Pressed || _pressedFixed)
        {
            return;
        }
        var at = e.GetPosition(_canvas).X;
        if (!_dragging && Math.Abs(at - _pressPoint.X) < DragThreshold)
        {
            return;
        }
        _dragging = true;
        DragTo(TimeAt(at));
    }

    /// <summary>The pressed dot follows the pointer, also off the fixed time again before it is let go.</summary>
    internal void DragTo(int time)
    {
        if (_pressed is not { } from)
        {
            return;
        }
        _dragging = true;
        var to = Math.Max(time, Latest(from));
        // Dragging past another dot leaves this one where it was, so two never merge into one.
        if (Move(from, to))
        {
            _pressed = to;
        }
    }

    /// <summary>A press on a dot (the mouse or a test).</summary>
    internal void Grab(int time)
    {
        _selected = time;
        _pressed = time;
        _pressedFixed = time == Fixed;
        _dragging = false;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        var type = _typeOnRelease && !_dragging ? _pressed : null;
        _pressed = null;
        _dragging = false;
        _canvas.ReleaseMouseCapture();
        if (type is { } time)
        {
            StartTyping(time);
        }
    }

    internal TextBox? Editor => _editor;

    internal void StartTyping(int time)
    {
        if (time == Fixed || !_times.Contains(time) || _canvas.ActualWidth <= 2 * Pad)
        {
            return;
        }
        var editor = new TextBox
        {
            Text = time.ToString(CultureInfo.InvariantCulture), Width = 34, Height = DotSize, MaxLength = 3,
            Padding = new Thickness(0), TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(editor, "Seconds");
        Panel.SetZIndex(editor, 3);
        Place(editor, Places()[time] - (editor.Width / 2), DotTop - Lift);
        _editor = editor;
        void End(bool apply)
        {
            if (_editor != editor)
            {
                return;
            }
            _editor = null;
            if (apply && int.TryParse(editor.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var typed))
            {
                Move(time, Math.Max(Math.Clamp(typed, _min, _max), Latest(time)));
            }
            Draw();
        }
        editor.LostKeyboardFocus += (_, _) => End(apply: true);
        editor.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Escape)
            {
                e.Handled = true;
                End(e.Key == Key.Enter);
                Focus();
            }
        };
        editor.UpdateLayout();
        editor.Focus();
        editor.SelectAll();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (ReferenceEquals(e.NewFocus, this) && _selected is null && _times.Count > 0 && Mouse.LeftButton != MouseButtonState.Pressed)
        {
            Select(_times[0]);
        }
    }

    // Left and right nudge the picked dot by a second, up and down pick the next one, B and S switch its banner and sound.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_editor is not null || _selected is not { } picked)
        {
            return;
        }
        var index = _times.IndexOf(picked);
        switch (e.Key)
        {
            case Key.Left or Key.Right:
                Nudge(e.Key == Key.Left ? 1 : -1);
                break;
            case Key.Up or Key.Down:
                Select(_times[Math.Clamp(index + (e.Key == Key.Down ? 1 : -1), 0, _times.Count - 1)]);
                break;
            case Key.Delete:
                Remove(picked);
                break;
            case Key.Enter:
                StartTyping(picked);
                break;
            case Key.B:
                BannerToggled?.Invoke(picked);
                break;
            case Key.S:
                SoundToggled?.Invoke(picked);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    internal void Nudge(int seconds)
    {
        if (_selected is { } picked && picked + seconds >= Latest(picked))
        {
            Move(picked, picked + seconds);
        }
    }
}
