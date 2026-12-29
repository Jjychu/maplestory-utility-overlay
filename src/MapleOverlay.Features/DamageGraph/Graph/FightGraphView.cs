using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// Draws a fight: the damage and the boss's HP over time with the bursts shaded, and rows with the skill uses and the bars of
/// the bind and the buffs, which the player can move (<see cref="GraphRows"/>). The chart takes all the height the rows
/// leave. It opens on the whole fight; the mouse wheel zooms in on the moment pointed at and dragging moves along. Pointing
/// at it reads that moment.
/// </summary>
internal sealed partial class FightGraphView : FrameworkElement
{
    /// <summary>The fewest seconds shown at once.</summary>
    public const double MinShown = 10;

    /// <summary>The room beside the chart, for the scales, and the pictures and names of the rows.</summary>
    public const double Left = 74, Right = 92;

    private const double Top = 22, HpSpace = 12, RowSpace = 6, TimeHeight = 22, MinPlot = 160;
    private const double ZoomStep = 1.25;

    /// <summary>Follows the theme, so that a change of it draws the graph again.</summary>
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        "Ink", typeof(Brush), typeof(FightGraphView), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DrawingVisual _pointer = new();
    private readonly ISkillLooks _looks;
    private FightGraph? _graph;
    private GraphOptions _options = new();
    private string? _highlighted;
    private double _from;
    private double _shown = MinShown;
    private Point? _pointed;
    private Frame _frame = new(default, [], 0, 0);

    public FightGraphView(ISkillLooks looks)
    {
        _looks = looks;
        AddVisualChild(_pointer);
        SetResourceReference(InkProperty, "Theme.Text");
        ClipToBounds = true;
        Focusable = false;
    }

    /// <summary>The part shown was changed with the mouse.</summary>
    public event Action? Moved;

    /// <summary>The first second shown.</summary>
    public double From
    {
        get => _from;
        set => Look(value, _shown);
    }

    /// <summary>How many seconds are shown.</summary>
    public double Shown => _shown;

    public double MaxFrom => Math.Max(0, Length - _shown);

    /// <summary>The skill whose uses stand out while the others fade, or null.</summary>
    public string? Highlighted
    {
        get => _highlighted;
        set
        {
            if (_highlighted != value)
            {
                _highlighted = value;
                InvalidateVisual();
            }
        }
    }

    protected override int VisualChildrenCount => 1;

    private double Length => Math.Max(1, _graph?.Fight.Seconds ?? 1);

    private Brush Ink => (Brush)GetValue(InkProperty);

    private bool HasHp => _graph is { Hp.IsEmpty: false } && _options.IsShown(GraphKeys.BossHp);

    private bool Separate => _options.SeparateBossHp && HasHp && (ShowsDamage || ShowsTotal);

    private bool ShowsDamage => _options.IsShown(GraphKeys.Damage);

    private bool ShowsTotal => _options.IsShown(GraphKeys.Total);

    private double PlotWidth => Math.Max(1, ActualWidth - Left - Right);

    private Rect DamagePlot => _frame.Plot with { Height = Separate ? Math.Round((_frame.Plot.Height - HpSpace) * 0.72) : _frame.Plot.Height };

    private Rect HpPlot => Separate
        ? new(Left, DamagePlot.Bottom + HpSpace, _frame.Plot.Width, _frame.Plot.Bottom - DamagePlot.Bottom - HpSpace) : _frame.Plot;

    public void Show(FightGraph graph, GraphOptions options, GraphRows rows)
    {
        EndDrag();
        if (!ReferenceEquals(graph, _graph))
        {
            _pointed = null;
            (_from, _shown) = (0, Math.Max(1, graph.Fight.Seconds));
        }
        (_graph, _options, _rows) = (graph, options, rows);
        InvalidateMeasure();
        LayAgain();
    }

    /// <summary>Shows a part of the fight, as much of it as there is.</summary>
    public void Look(double from, double seconds)
    {
        seconds = Math.Clamp(seconds, Math.Min(MinShown, Length), Length);
        from = Math.Clamp(from, 0, Length - seconds);
        if (from != _from || seconds != _shown)
        {
            (_from, _shown) = (from, seconds);
            InvalidateVisual();
        }
    }

    /// <summary>Reads a moment as if it were pointed at.</summary>
    internal void PointAt(double seconds)
    {
        _pointed = new Point(XOf(seconds), DamagePlot.Top + (DamagePlot.Height * 0.55));
        DrawPointer();
    }

    /// <summary>Zooms in (above 0) or out by steps of the wheel, keeping the moment at <paramref name="x"/> where it is.</summary>
    internal void Zoom(double steps, double x)
    {
        var part = Math.Clamp((x - Left) / PlotWidth, 0, 1);
        var at = _from + (part * _shown);
        var seconds = Math.Clamp(_shown * Math.Pow(ZoomStep, -steps), Math.Min(MinShown, Length), Length);
        Look(at - (part * seconds), seconds);
        Moved?.Invoke();
    }

    protected override Visual GetVisualChild(int index) => _pointer;

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? 560 : availableSize.Height);

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Zoom(e.Delta / 120d, e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e) => PointerMoved(e.GetPosition(this), e.LeftButton == MouseButtonState.Pressed);

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _pointed = null;
        DrawPointer();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Press(e.GetPosition(this)))
        {
            CaptureMouse();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        Release();
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => EndDrag();

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // so that the mouse is seen everywhere
        if (_graph is not { } graph)
        {
            return;
        }
        _frame = Lay();
        var colors = GraphColors.For(_options, Ink);
        var muted = Resource("Theme.Muted", Brushes.Gray);
        var grid = new Pen(Resource("Theme.Line", Brushes.DimGray), 1);
        var (damage, total, hp) = (DamageScale(graph), TotalScale(graph), HpScale(graph));

        Shades(dc, graph, colors);
        if (ShowsDamage || ShowsTotal)
        {
            Grid(dc, DamagePlot, grid, muted, ShowsDamage ? damage : total, left: true);
        }
        if (HasHp)
        {
            Grid(dc, HpPlot, Separate || !(ShowsDamage || ShowsTotal) ? grid : null, muted, hp, left: false);
        }
        dc.DrawLine(grid, new Point(DamagePlot.Left, DamagePlot.Bottom + 0.5), new Point(DamagePlot.Right, DamagePlot.Bottom + 0.5));
        TimeScale(dc, muted);
        Gaps(dc, graph, muted);
        Phases(dc, graph, muted);
        BacksOfRowsOver(dc);

        dc.PushClip(new RectangleGeometry(Rect.Inflate(DamagePlot, 0, 2)));
        if (ShowsTotal)
        {
            var pen = new Pen(colors.Drawn(GraphKeys.Total), 2) { DashStyle = new DashStyle([1, 1.6], 0), DashCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round };
            foreach (var run in graph.Total.Runs)
            {
                Line(dc, pen, pen.Brush, run.Select(p => new Point(XOf(p.Seconds), total.Y(p.Value))));
            }
        }
        dc.Pop();
        if (HasHp)
        {
            var pen = new Pen(colors.Drawn(GraphKeys.BossHp), 2) { DashStyle = new DashStyle([4, 2.5], 0), DashCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round };
            dc.PushClip(new RectangleGeometry(Rect.Inflate(HpPlot, 0, 2)));
            for (var i = 0; i < graph.Hp.Phases.Count; i++)
            {
                var added = graph.Hp.Added(i, _options.JoinPhases);
                foreach (var run in graph.Hp.Phases[i].Runs)
                {
                    Line(dc, pen, pen.Brush, run.Select(p => new Point(XOf(p.Seconds), hp.Y(p.Value + added))));
                }
            }
            dc.Pop();
        }
        if (ShowsDamage)
        {
            var pen = new Pen(colors.Drawn(GraphKeys.Damage), 2.2) { LineJoin = PenLineJoin.Round };
            dc.PushClip(new RectangleGeometry(Rect.Inflate(DamagePlot, 0, 2)));
            foreach (var run in graph.PerSecond)
            {
                Line(dc, pen, pen.Brush, run.Select(p => new Point(XOf(p.Seconds), damage.Y(p.Value))));
            }
            dc.Pop();
        }
        if (ShowsDamage && ShowsTotal && !graph.Total.IsEmpty && XOf(graph.Total.Last.Seconds) <= DamagePlot.Right + 1)
        {
            // The scale on the left is the other line's: the end of this one says what it comes to.
            var text = Text(GraphText.Damage(graph.Total.Last.Value) + " total", 12, Ink, FontWeights.SemiBold);
            var y = Math.Clamp(total.Y(graph.Total.Last.Value) + 6, DamagePlot.Top, DamagePlot.Bottom - text.Height);
            dc.DrawText(text, new Point(XOf(graph.Total.Last.Seconds) - text.Width - 4, y));
        }
        if (graph.Total.IsEmpty && (ShowsDamage || ShowsTotal))
        {
            var none = Text("No damage was read in this fight. Was Battle Analysis open and running?", 13, muted);
            dc.DrawText(none, new Point(DamagePlot.Left + ((DamagePlot.Width - none.Width) / 2), DamagePlot.Top + 40));
        }

        foreach (var row in _frame.Rows)
        {
            Row(dc, graph, row, colors, grid, muted);
        }
        DrawPointer();
    }

    /// <summary>A scale over the height of a plot.</summary>
    private readonly record struct Axis(Rect Plot, double Max, double Step, bool Flipped, Func<double, string> Write)
    {
        public double Y(double value)
        {
            var part = value / Max * Plot.Height;
            return Flipped ? Plot.Top + part : Plot.Bottom - part;
        }
    }

    private Axis DamageScale(FightGraph graph)
    {
        var peak = graph.PerSecond.SelectMany(l => l).Select(p => p.Value).DefaultIfEmpty(0).Max();
        return new Axis(DamagePlot, Scale.Top(peak, 6, 1.05), Scale.Step(peak * 1.05, 6), _options.FlipDamage, GraphText.Rate);
    }

    private Axis TotalScale(FightGraph graph)
    {
        var max = graph.TotalScale(_options.JoinPhases);
        return new Axis(DamagePlot, max, Scale.Step(max, 6), _options.FlipTotal, GraphText.Damage);
    }

    private Axis HpScale(FightGraph graph)
    {
        var full = graph.Hp.Full(_options.JoinPhases);
        return new Axis(HpPlot, full, Scale.Step(full, Separate ? 3 : 6), _options.FlipBossHp, v => v.ToString("0", CultureInfo.InvariantCulture) + "%");
    }

    private double XOf(double seconds) => Left + ((seconds - _from) / _shown * PlotWidth);

    /// <summary>The part of a stretch of time that is shown, in pixels, or null.</summary>
    private Span? Visible(Span time)
    {
        var (from, to) = (Math.Max(XOf(time.From), Left), Math.Min(XOf(time.To), Left + PlotWidth));
        return to > from ? new Span(from, to) : null;
    }

    /// <summary>The shaded times, from the first row above the chart down through the skills right under it.</summary>
    private void Shades(DrawingContext dc, FightGraph graph, GraphColors colors)
    {
        void Shade(Span time, Brush fill)
        {
            if (Visible(time) is { } x)
            {
                dc.DrawRectangle(fill, null, new Rect(x.From, Top, x.Seconds, _frame.TimeTop - Top));
            }
        }
        foreach (var bar in graph.Bars.Where(b => _options.IsShown(GraphKeys.Buff(b.Id))))
        {
            foreach (var time in bar.Bars)
            {
                Shade(time, colors.Drawn(GraphKeys.Buff(bar.Id)));
            }
        }
        foreach (var burst in graph.Bursts.Where(b => _options.IsShown(GraphKeys.Of(b.Kind))))
        {
            Shade(burst.Time, colors.Drawn(GraphKeys.Of(burst.Kind)));
            if (Visible(burst.Time) is { Seconds: >= 24 } x)
            {
                var name = Text(GraphText.Name(burst.Kind), 12, Ink, FontWeights.SemiBold);
                (name.MaxLineCount, name.Trimming, name.MaxTextWidth) = (1, TextTrimming.CharacterEllipsis, x.Seconds);
                dc.DrawText(name, new Point(x.From + 2, Top - 19));
            }
        }
        if (_options.IsShown(GraphKeys.NoDamage) && graph.NoDamage.Count > 0)
        {
            var stripes = colors.Stripes(GraphKeys.NoDamage);
            foreach (var time in graph.NoDamage)
            {
                Shade(time, stripes);
            }
        }
    }

    private void Grid(DrawingContext dc, Rect plot, Pen? grid, Brush ink, Axis axis, bool left)
    {
        for (var i = 0; i * axis.Step <= axis.Max * 1.0001; i++)
        {
            var value = i * axis.Step;
            var y = Math.Round(axis.Y(value)) + 0.5;
            if (grid is not null)
            {
                dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            }
            var text = Text(axis.Write(value), 11, ink);
            dc.DrawText(text, new Point(left ? plot.Left - 26 - text.Width : plot.Right + 6, y - (text.Height / 2)));
        }
    }

    private void TimeScale(DrawingContext dc, Brush ink)
    {
        const double Room = 60;
        double[] steps = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600];
        var step = steps.FirstOrDefault(s => s / _shown * PlotWidth >= Room, 1200);
        for (var at = Math.Ceiling(_from / step) * step; at <= _from + _shown + 0.001; at += step)
        {
            var text = Text(GraphText.Time(at), 11, ink);
            dc.DrawText(text, new Point(XOf(at) - (text.Width / 2), _frame.TimeTop + 4));
        }
    }

    private void Phases(DrawingContext dc, FightGraph graph, Brush ink)
    {
        var line = new Pen(ink, 1.5);
        for (var i = 1; i < graph.Hp.Phases.Count; i++)
        {
            var x = XOf(graph.Hp.Phases[i].First.Seconds);
            if (x < Left || x > Left + PlotWidth)
            {
                continue;
            }
            dc.DrawLine(line, new Point(x, _frame.Plot.Top), new Point(x, _frame.TimeTop));
            var text = Text($"Phase {i + 1}", 12, Ink, FontWeights.SemiBold);
            var fits = x + 5 + text.Width <= Left + PlotWidth;
            dc.DrawText(text, new Point(fits ? x + 5 : x - 5 - text.Width, _frame.Plot.Top + 2));
        }
    }

    private void Gaps(DrawingContext dc, FightGraph graph, Brush ink)
    {
        var hp = HasHp ? graph.Hp.Gaps.ToList() : [];
        foreach (var gap in ShowsDamage || ShowsTotal ? graph.Total.Gaps : [])
        {
            // Overlaid, one that both numbers have is named once.
            var both = Separate ? -1 : hp.FindIndex(h => h.Overlap(gap) >= 0.7 * Math.Max(h.Seconds, gap.Seconds));
            if (both >= 0)
            {
                hp.RemoveAt(both);
            }
            var average = graph.AverageOver(gap) is { } rate ? $", average {GraphText.Rate(rate)}" : "";
            Gap(dc, DamagePlot, gap, (both >= 0 || Separate ? "Not read" : "Damage not read") + average, ink, 0.5);
        }
        foreach (var gap in hp)
        {
            Gap(dc, HpPlot, gap, Separate ? "Not read" : "Boss HP not read", ink, Separate ? 0.5 : 0.8);
        }
    }

    private void Gap(DrawingContext dc, Rect plot, Span gap, string label, Brush ink, double height)
    {
        if (Visible(gap) is not { } x)
        {
            return;
        }
        var text = Text(label, 12, ink);
        var center = new Point(x.From + (x.Seconds / 2), plot.Top + (plot.Height * height));
        var upright = x.Seconds < text.Width + 8;
        if (upright && (x.Seconds < text.Height || plot.Height < text.Width))
        {
            return; // no room: pointing at it tells
        }
        if (upright)
        {
            dc.PushTransform(new RotateTransform(-90, center.X, center.Y));
        }
        var box = new Rect(center.X - (text.Width / 2) - 4, center.Y - (text.Height / 2), text.Width + 8, text.Height);
        dc.DrawRoundedRectangle(Resource("Theme.Card", Brushes.Black), null, box, 3, 3);
        dc.DrawText(text, new Point(box.X + 4, box.Y));
        if (upright)
        {
            dc.Pop();
        }
    }

    private static void Line(DrawingContext dc, Pen pen, Brush dot, IEnumerable<Point> points)
    {
        var list = points.ToList();
        if (list.Count == 1)
        {
            dc.DrawEllipse(dot, null, list[0], 2.5, 2.5);
            return;
        }
        var line = new StreamGeometry();
        using (var to = line.Open())
        {
            to.BeginFigure(list[0], false, false);
            to.PolyLineTo(list.GetRange(1, list.Count - 1), true, true);
        }
        line.Freeze();
        dc.DrawGeometry(null, pen, line);
    }

    /// <summary>The line at the moment pointed at and what was read then, in a drawing of its own so the graph isn't drawn again.</summary>
    private void DrawPointer()
    {
        using var dc = _pointer.RenderOpen();
        if (_graph is not { } graph || _pointed is not { } pointed)
        {
            return;
        }
        if (DrawHandles(dc, graph, pointed) || pointed.X < Left || pointed.X > Left + PlotWidth)
        {
            return;
        }
        var seconds = _from + ((pointed.X - Left) / PlotWidth * _shown);
        if (seconds > graph.Fight.Seconds)
        {
            return;
        }
        // Uses a few pixels away count as pointed at.
        var moment = graph.At(seconds, Math.Max(0.3, 6 / PlotWidth * _shown));
        dc.DrawLine(new Pen(Ink, 1), new Point(pointed.X, Top), new Point(pointed.X, _frame.Bottom));

        var lines = new List<(string Text, string? Id)>
        {
            (GraphText.Time(seconds, tenths: true), null),
            ("Damage per second: " + (moment.PerSecond is { } rate ? GraphText.Rate(rate) : "not read"), null),
            ("Total so far: " + (moment.Total is { } total ? GraphText.Damage(total) : "not read"), null),
        };
        if (!graph.Hp.IsEmpty)
        {
            lines.Add(("Boss HP: " + (moment.BossHp is { } read
                ? GraphText.Percent(read.Percent) + (graph.Hp.Phases.Count > 1 ? $" (phase {read.Phase + 1})" : "") : "not read"), null));
        }
        var on = graph.Bursts.Where(b => b.Time.Contains(seconds)).Select(b => GraphText.Name(b.Kind))
            .Concat(graph.Bars.Where(b => (_options.IsShown(GraphKeys.Bar(GraphKeys.Buff(b.Id))) || _options.IsShown(GraphKeys.Buff(b.Id))) && b.Bars.Any(t => t.Contains(seconds))).Select(b => _looks.Name(b.Id, graph.Fight))).ToList();
        if (on.Count > 0)
        {
            lines.Add(("On: " + string.Join(", ", on), null));
        }
        lines.AddRange(moment.Uses.Where(u => _options.IsShown(GraphKeys.Skill(u.Id))).GroupBy(u => u.Id)
            .Select(g => (_looks.Name(g.Key, graph.Fight) + (g.Count() > 1 ? $"  ×{g.Count()}" : ""), (string?)g.Key)));

        const double Height = 19;
        var colors = GraphColors.For(_options, Ink);
        var texts = lines.Select((l, i) => Text(l.Text, 12, Ink, i == 0 ? FontWeights.SemiBold : FontWeights.Normal)).ToList();
        var size = new Size(texts.Select((t, i) => t.Width + (lines[i].Id is null ? 0 : 28)).Max() + 18, (lines.Count * Height) + 12);
        var x = pointed.X + 14 + size.Width > ActualWidth ? pointed.X - 14 - size.Width : pointed.X + 14;
        var y = Math.Clamp(pointed.Y - (size.Height / 2), 2, Math.Max(2, ActualHeight - size.Height - 2));
        dc.DrawRoundedRectangle(Resource("Theme.Panel", Brushes.Black), new Pen(Resource("Theme.Control", Brushes.Gray), 1), new Rect(new Point(x, y), size), 6, 6);
        for (var i = 0; i < lines.Count; i++)
        {
            var left = x + 9;
            var middle = y + 6 + ((i + 0.5) * Height);
            if (lines[i].Id is { } id)
            {
                dc.DrawRectangle(colors.Brush(GraphKeys.Skill(id)), null, new Rect(left, middle - 7, 3, 14));
                if (_looks.Picture(id) is { } picture)
                {
                    SkillPicture.Draw(dc, new Rect(left + 7, middle - 8, 16, 16), picture);
                }
                left += 28;
            }
            dc.DrawText(texts[i], new Point(left, middle - (texts[i].Height / 2)));
        }
    }

    private Brush Resource(string key, Brush otherwise) => TryFindResource(key) as Brush ?? otherwise;

    private FormattedText Text(string text, double size, Brush ink, FontWeight? weight = null) => new(
        text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal), size, ink,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
