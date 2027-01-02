using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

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

    /// <summary>The room right of the chart at first, for the pictures and names of the rows.</summary>
    public const double RightAtFirst = 150;

    /// <summary>The least room there: for one picture.</summary>
    public const double MinRight = 44;

    private const double MinLeft = 74;

    private const double Top = 22, HpSpace = 12, RowSpace = 6, TimeHeight = 22, MinPlot = 160;
    public const double ZoomStep = 1.25;

    /// <summary>Follows the theme, so that a change of it draws the graph again.</summary>
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        "Ink", typeof(Brush), typeof(FightGraphView), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// All but the marks and the pointer, kept as a picture: else every move of the mouse draws the whole chart under the
    /// pointer's box anew.
    /// </summary>
    private readonly DrawingVisual _chart = new() { CacheMode = new BitmapCache(1) { SnapsToDevicePixels = true } };

    private static readonly Brush VideoEdge = Frozen(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)));

    private static readonly TimeSpan PointerEvery = TimeSpan.FromMilliseconds(25);

    private DispatcherTimer? _pointerTimer;
    private bool _pointerWaits;
    private readonly DrawingVisual _pointer = new();
    private readonly ISkillLooks _looks;
    private FightGraph? _graph;
    private GraphOptions _options = new();
    private string? _highlighted;
    private double? _overVideo;
    private IReadOnlyList<Span>? _parts;
    private double _from;
    private double _shown = MinShown;
    private Point? _pointed;
    private double? _pointedInOther;
    private double _ownLeft = MinLeft, _leastLeft, _leastLength;
    private Frame _frame = new(default, [], 0, 0);

    public FightGraphView(ISkillLooks looks)
    {
        _looks = looks;
        AddVisualChild(_chart);
        AddVisualChild(_marks);
        AddVisualChild(_pointer);
        SetResourceReference(InkProperty, "Theme.Text");
        ClipToBounds = true;
        Focusable = false;
    }

    /// <summary>It was drawn, so its places may have changed.</summary>
    public event Action? Drawn;

    /// <summary>
    /// How solid the chart is over the video behind it, from 0 to 1; null without one. Lines, fill, shading and grid follow
    /// it; the numbers, the names of the bursts and the rows don't.
    /// </summary>
    public double? OverVideo
    {
        get => _overVideo;
        set
        {
            if (_overVideo != value)
            {
                _overVideo = value;
                InvalidateVisual();
            }
        }
    }

    /// <summary>The part shown was changed with the mouse.</summary>
    public event Action? Moved;

    /// <summary>The chart is pointed at, at this part of its width; null for no longer.</summary>
    public event Action<double?>? Pointed;

    /// <summary>The room left of the chart: as wide as the longest numbers beside it, here or in the graph beside or under it.</summary>
    public double Left => Math.Max(_ownLeft, _leastLeft);

    /// <summary>The room this graph's own numbers need left of the chart.</summary>
    public double OwnLeft => _ownLeft;

    /// <summary>Whose fight it is, by id; empty for none. Skills have the colours they were given on that character.</summary>
    public string Character { get; set; } = "";

    /// <summary>The seconds of the fight, of the phases that aren't left out.</summary>
    public double OwnLength => Math.Max(1, _graph?.Shown.Sum(s => s.Seconds) ?? 1);

    /// <summary>The room right of the chart, as wide as the player made it. The chart keeps the larger part.</summary>
    public double Right => Math.Clamp(double.IsNaN(_options.NamesWidth) ? RightAtFirst : _options.NamesWidth, MinRight, Math.Max(MinRight, (ActualWidth - Left) * 0.45));

    /// <summary>The first second shown, of the phases that aren't left out.</summary>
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

    protected override int VisualChildrenCount => 3;

    private double Length => Math.Max(OwnLength, _leastLength);

    private Brush Ink => (Brush)GetValue(InkProperty);

    private bool HasHp => _graph is { Hp.IsEmpty: false } && _options.IsShown(GraphKeys.BossHp);

    private bool Separate => _options.SeparateBossHp && HasHp && (ShowsDamage || ShowsTotal);

    private bool ShowsDamage => _options.IsShown(GraphKeys.Damage);

    private bool ShowsTotal => _options.IsShown(GraphKeys.Total);

    private double PlotWidth => Math.Max(1, ActualWidth - Left - Right);

    private Rect DamagePlot => _frame.Plot with { Height = Separate ? Math.Max(0, Math.Round((_frame.Plot.Height - HpSpace) * 0.72)) : _frame.Plot.Height };

    private Rect HpPlot => Separate
        ? new(Left, DamagePlot.Bottom + HpSpace, _frame.Plot.Width, Math.Max(0, _frame.Plot.Bottom - DamagePlot.Bottom - HpSpace)) : _frame.Plot;

    public void Show(FightGraph graph, GraphOptions options, GraphRows rows)
    {
        EndDrag();
        graph.Count(options.Dps, options.JoinPhases, options.FoldTransitions);
        var other = !ReferenceEquals(graph.Shown, _parts); // another fight or other phases
        (_graph, _options, _rows, _parts) = (graph, options, rows, graph.Shown);
        if (other)
        {
            (_pointed, _pointedInOther, _playing) = (null, null, null);
            (_from, _shown) = (0, Length);
        }
        var colors = GraphColors.For(options, Ink, Character, _graph?.OriginSkill);
        _ownLeft = Math.Ceiling(Math.Max(MinLeft, ScaleGroups(graph).SelectMany(g => ScaleTexts(g, colors)).Max(t => (double?)t.Width + 12) ?? 0));
        InvalidateMeasure();
        LayAgain();
    }

    /// <summary>Fits this graph to the other one in its window: at least so much time to look at, empty after the fight, and room for its numbers.</summary>
    public void Fit(double length, double left)
    {
        if (length == _leastLength && left == _leastLeft)
        {
            return;
        }
        var whole = _shown >= Length;
        (_leastLength, _leastLeft) = (length, left);
        if (whole)
        {
            (_from, _shown) = (0, Length);
        }
        Look(_from, _shown);
        LayAgain();
    }

    /// <summary>Reads the same place as the graph that is pointed at; null for none.</summary>
    public void PointAlso(double? part)
    {
        if (_pointedInOther != part)
        {
            _pointedInOther = part;
            if (part is null)
            {
                DrawPointer(); // gone at once
            }
            else
            {
                DrawPointerSoon();
            }
        }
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

    /// <summary>Zooms around the middle of what is shown.</summary>
    internal void ZoomMiddle(double steps) => Zoom(steps, Left + (PlotWidth / 2));

    protected override Visual GetVisualChild(int index) => index switch { 0 => _chart, 1 => _marks, _ => _pointer };

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? 560 : availableSize.Height);

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Zoom(e.Delta / 120d, e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e) => PointerMoved(e.GetPosition(this), (ByRight ? e.RightButton : e.LeftButton) == MouseButtonState.Pressed);

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        (_pointed, Highlighted) = (null, null);
        DrawPointer();
        Pointed?.Invoke(null);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (ByRight)
        {
            return;
        }
        if (e.ClickCount == 2 && ChartEdgeAt(e.GetPosition(this)) is { } edge)
        {
            ResetSize(edge);
        }
        else if (!Selecting && e.ClickCount == 2 && MomentAt(e.GetPosition(this)) is { } moment && Picked is not null)
        {
            Picked(moment);
        }
        else if (Press(e.GetPosition(this)))
        {
            CaptureMouse();
        }
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if (PressRight(e.GetPosition(this)))
        {
            CaptureMouse();
        }
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (ByRight)
        {
            Release();
            ReleaseMouseCapture();
        }
        e.Handled = _selectedByRight; // else the menu opens
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (ByRight)
        {
            return;
        }
        Release();
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => EndDrag();

    protected override void OnRender(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // so that the mouse is seen everywhere
        using (var dc = _chart.RenderOpen())
        {
            DrawChart(dc);
        }
        DrawMarks();
        DrawPointer();
        Drawn?.Invoke();
    }

    private void DrawChart(DrawingContext dc)
    {
        _burstLabels.Clear();
        if (_graph is not { } graph)
        {
            return;
        }
        _frame = Lay();
        _options.FindSharedLines(_rows.All);
        var colors = GraphColors.For(_options, Ink, Character, _graph?.OriginSkill);
        var muted = Resource("Theme.Muted", Brushes.Gray);
        var grid = new Pen(Resource("Theme.Line", Brushes.DimGray), 1);
        var (damage, total, hp) = (DamageScale(graph), TotalScale(graph), HpScale(graph));

        Shades(dc, graph, colors);
        foreach (var group in ScaleGroups(graph))
        {
            Grid(dc, group, grid, colors);
        }
        TimeScale(dc, muted);
        dc.PushOpacity(Solid);
        dc.DrawLine(grid, new Point(DamagePlot.Left, DamagePlot.Bottom + 0.5), new Point(DamagePlot.Right, DamagePlot.Bottom + 0.5));
        Gaps(dc, graph, muted);
        Phases(dc, graph, muted);
        dc.Pop();
        BacksOfRowsOver(dc);

        dc.PushOpacity(Solid);
        dc.PushClip(new RectangleGeometry(Rect.Inflate(DamagePlot, 0, 2)));
        if (ShowsTotal)
        {
            var pen = new Pen(colors.Drawn(GraphKeys.Total), 2) { DashStyle = new DashStyle([1, 1.6], 0), DashCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round };
            foreach (var run in graph.Totals)
            {
                Line(dc, pen, pen.Brush, run.Select(p => new Point(XOf(p.Seconds), total.Y(p.Value))));
            }
        }
        dc.Pop();
        if (HasHp)
        {
            var pen = new Pen(colors.Drawn(GraphKeys.BossHp), 1.5) { LineJoin = PenLineJoin.Round };
            dc.PushClip(new RectangleGeometry(Rect.Inflate(HpPlot, 0, 2)));
            for (var i = 0; i < graph.Hp.Phases.Count; i++)
            {
                if (graph.Hidden.Contains(i))
                {
                    continue;
                }
                var added = graph.Hp.Added(i, !graph.StartsOver, graph.Hidden);
                foreach (var run in graph.Hp.Phases[i].Runs)
                {
                    Line(dc, pen, pen.Brush, run.Select(p => new Point(XOf(p.Seconds), hp.Y(p.Value + added))));
                }
            }
            dc.Pop();
        }
        if (ShowsDamage)
        {
            var pen = new Pen(colors.Drawn(GraphKeys.Damage), 2) { LineJoin = PenLineJoin.Round };
            dc.PushClip(new RectangleGeometry(Rect.Inflate(DamagePlot, 0, 2)));
            var fill = colors.Brush(GraphKeys.Damage, 0.15 * _options.Opacity(GraphKeys.Damage));
            foreach (var run in graph.PerSecond)
            {
                if (_options.FillDamage)
                {
                    Fill(dc, fill, [.. run.Select(p => new Point(XOf(p.Seconds), damage.Y(p.Value)))], damage.Y(0));
                }
                Line(dc, pen, pen.Brush, run.Select(p => new Point(XOf(p.Seconds), damage.Y(p.Value))));
            }
            dc.Pop();
        }
        dc.Pop();
        if (graph.Total.IsEmpty && (ShowsDamage || ShowsTotal))
        {
            var none = Text("No damage was read in this fight. Was Battle Analysis open and running?", 13, muted);
            Trim(none, DamagePlot.Width);
            dc.DrawText(none, new Point(DamagePlot.Left + ((DamagePlot.Width - none.Width) / 2), DamagePlot.Top + 40));
        }

        foreach (var row in _frame.Rows)
        {
            Row(dc, graph, row, colors, grid, muted);
        }
    }

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    private double Solid => _overVideo ?? 1;

    /// <summary>A scale over the height of a plot.</summary>
    /// <param name="Parts">How many parts the grid lines divide it into: the same for all scales of a plot.</param>
    private readonly record struct Axis(string Key, string Heading, Rect Plot, double Max, int Parts, bool Flipped, Func<double, string> Write)
    {
        /// <summary>The number at a grid line, counted from the bottom.</summary>
        public string At(int line) => Write(Max * (Flipped ? Parts - line : line) / Parts);

        public double Y(double value)
        {
            var part = value / Max * Plot.Height;
            return Flipped ? Plot.Top + part : Plot.Bottom - part;
        }
    }

    /// <summary>Into how many parts the grid lines divide a plot: round numbers for the boss's HP where that shows.</summary>
    private int Parts(FightGraph graph, bool ofHpAlone = false)
    {
        var phases = HasHp ? Math.Max(1, (int)Math.Round(graph.Hp.Full(!graph.StartsOver, graph.Hidden) / 100)) : 1;
        var few = phases switch { 1 when ofHpAlone => 2, 1 or 2 => 4, _ => phases };
        return _options.Grid switch
        {
            GridLines.Many when !ofHpAlone => phases switch { 1 => 10, 2 => 8, 3 => 12, _ => 2 * phases },
            GridLines.Few or GridLines.None => few,
            _ => phases == 1 ? (ofHpAlone ? 4 : 5) : 2 * phases,
        };
    }

    private Axis DamageScale(FightGraph graph)
    {
        var peak = graph.PerSecond.SelectMany(l => l).Select(p => p.Value).DefaultIfEmpty(0).Max();
        var parts = Parts(graph);
        return new Axis(GraphKeys.Damage, "DPS", DamagePlot, parts * Scale.Step(peak * 1.05, parts), parts, _options.FlipDamage, GraphText.OnScale);
    }

    private Axis TotalScale(FightGraph graph) =>
        new(GraphKeys.Total, "Total", DamagePlot, graph.TotalScale(), Parts(graph), _options.FlipTotal, GraphText.OnScale);

    private Axis HpScale(FightGraph graph) => new(
        GraphKeys.BossHp, "HP", HpPlot, graph.Hp.Full(!graph.StartsOver, graph.Hidden), Parts(graph, Separate), _options.FlipBossHp, v => v.ToString("0", CultureInfo.InvariantCulture) + "%");

    /// <summary>The scales that are shown, those of one plot together.</summary>
    private List<Axis[]> ScaleGroups(FightGraph graph)
    {
        var damage = new List<Axis>();
        if (ShowsDamage)
        {
            damage.Add(DamageScale(graph));
        }
        if (ShowsTotal)
        {
            damage.Add(TotalScale(graph));
        }
        if (HasHp && !Separate)
        {
            damage.Add(HpScale(graph));
        }
        return [.. new[] { damage.ToArray(), Separate ? [HpScale(graph)] : [] }.Where(g => g.Length > 0)];
    }

    /// <summary>The numbers at each grid line of a plot from the bottom up, side by side in their lines' colours, and last the heading.</summary>
    private List<FormattedText> ScaleTexts(Axis[] scales, GraphColors colors)
    {
        return [.. Enumerable.Range(0, scales[0].Parts + 1).Select(i => Side(a => a.At(i), FontWeights.Normal)), Side(a => a.Heading, FontWeights.SemiBold)];

        FormattedText Side(Func<Axis, string> write, FontWeight weight)
        {
            const string Between = " / ";
            var parts = scales.Select(write).ToList();
            var text = Text(string.Join(Between, parts), 11, Resource("Theme.Muted", Brushes.Gray), weight);
            var at = 0;
            for (var i = 0; i < parts.Count; i++)
            {
                text.SetForegroundBrush(colors.Brush(scales[i].Key), at, parts[i].Length);
                at += parts[i].Length + Between.Length;
            }
            return text;
        }
    }

    private double XOf(double seconds) => Left + ((Packed(seconds) - _from) / _shown * PlotWidth);

    /// <summary>How many shown seconds of the fight come before a moment: phases that are left out take no room.</summary>
    internal double Packed(double seconds) =>
        _graph is { Shown.Count: > 0, IsCut: true } graph ? graph.Shown.Sum(s => Math.Clamp(seconds, s.From, s.To) - s.From) : seconds;

    /// <summary>The moment of the fight at a place of the chart.</summary>
    private double SecondsAt(double x)
    {
        var packed = _from + ((x - Left) / PlotWidth * _shown);
        if (_graph is not { IsCut: true } graph)
        {
            return packed;
        }
        foreach (var part in graph.Shown)
        {
            if (packed < part.Seconds)
            {
                return part.From + packed;
            }
            packed -= part.Seconds;
        }
        return graph.Shown[^1].To + packed;
    }

    /// <summary>The part of a stretch of time that is shown, in pixels, or null.</summary>
    private Span? Visible(Span time)
    {
        var (from, to) = (Math.Max(XOf(time.From), Left), Math.Min(XOf(time.To), Left + PlotWidth));
        return to > from ? new Span(from, to) : null;
    }

    /// <summary>The shaded times, from the first row above the chart to the chart's lower edge.</summary>
    private void Shades(DrawingContext dc, FightGraph graph, GraphColors colors)
    {
        void Shade(Span time, Brush fill)
        {
            if (Visible(time) is { } x)
            {
                dc.PushOpacity(Solid);
                dc.DrawRectangle(fill, null, new Rect(x.From, Top, x.Seconds, _frame.TimeTop - Top));
                dc.Pop();
            }
        }
        foreach (var bar in graph.Bars.Where(b => _options.IsShown(GraphKeys.Buff(b.Id))))
        {
            foreach (var time in bar.Bars)
            {
                Shade(time, colors.Drawn(GraphKeys.Buff(bar.Id)));
            }
        }
        var bursts = graph.Bursts.Zip(graph.Rows, graph.BurstNumbers).Where(b => graph.Shows(_options, graph.KeyOf(b.First.Kind, b.First.Time)) && Packed(b.First.Time.To) > Packed(b.First.Time.From)).ToList();
        for (var i = 0; i < bursts.Count; i++)
        {
            var (burst, row, number) = bursts[i];
            Shade(burst.Time, colors.Drawn(graph.KeyOf(burst.Kind, burst.Time)));
            if (Visible(burst.Time) is { } x)
            {
                dc.DrawRectangle(colors.Brush(graph.KeyOf(burst.Kind, burst.Time)), null, new Rect(x.From, Top - 3, x.Seconds, 3));
                if (graph.UnseenEnds.Contains(burst.Time))
                {
                    dc.PushOpacity(Solid);
                    UnseenEnd(dc, x, burst.Time.To, colors.Brush(graph.KeyOf(burst.Kind, burst.Time)));
                    dc.Pop();
                }
                var end = i + 1 < bursts.Count ? Math.Min(Left + PlotWidth, XOf(bursts[i + 1].First.Time.From) - 6) : Left + PlotWidth;
                BurstLabel(dc, burst, number, row, x, end);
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

    /// <summary>A dashed edge with a "?" where a burst is only thought to end.</summary>
    private void UnseenEnd(DrawingContext dc, Span x, double ends, Brush brush)
    {
        if (XOf(ends) > Left + PlotWidth + 1)
        {
            return; // out of view
        }
        dc.DrawLine(new Pen(brush, 2) { DashStyle = new DashStyle([3, 3], 0) }, new Point(x.To - 1, Top), new Point(x.To - 1, _frame.TimeTop));
        var mark = Text("?", 13, brush, FontWeights.Bold);
        if (x.Seconds > mark.Width + 8)
        {
            dc.DrawText(mark, new Point(x.To - mark.Width - 5, _frame.TimeTop - mark.Height - 2));
        }
    }

    /// <summary>
    /// A burst's name and number with its damage and share before <paramref name="end"/>. Without room for all of it the HP
    /// goes first, then the decimals, the share and the damage; the name stays.
    /// </summary>
    private void BurstLabel(DrawingContext dc, BurstWindow burst, int number, TableRow row, Span x, double end)
    {
        var origin = _graph!.Origins.Contains(burst.Time);
        var name = GraphText.Short(burst.Kind, number, origin);
        // One cut off by the chart's right edge, as at the end of a fight, begins further left if nothing is there.
        var (from, shortest) = (x.From, Math.Ceiling(Text(GraphText.Short(burst.Kind, number), 12, Ink, FontWeights.SemiBold).Width));
        if (end >= Left + PlotWidth && end - from < shortest && end - shortest >= (_burstLabels.Count > 0 ? _burstLabels[^1].Place.Right + 6 : Left))
        {
            from = end - shortest;
        }
        var room = end - from;
        if (room < Math.Min(MinText, shortest))
        {
            return;
        }
        var ignored = _graph.IsIgnored(burst);
        var labels = ignored ? [$"{name} ignored in Stats", $"{name} ignored", name] : GraphText.BurstLabels(burst.Kind, number, row.Damage, row.Share, origin, row.HpLost);
        if (!ignored && _graph.UnseenEnds.Contains(burst.Time))
        {
            labels = [$"{labels[0]}, {GraphText.EndNotSeen}", .. labels];
        }
        var texts = labels.Select(label =>
        {
            var made = Text(label, 12, ignored ? TryFindResource("Theme.Muted") as Brush ?? Ink : Ink);
            made.SetFontWeight(FontWeights.SemiBold, 0, Math.Min(name.Length, label.Length));
            return made;
        }).ToList();
        var text = texts.Find(t => t.Width <= room) ?? texts[^1];
        Trim(text, room);
        dc.DrawText(text, new Point(from, Top - 21));
        _burstLabels.Add((new Rect(from, Top - 24, Math.Max(MinText, Math.Min(room, text.Width)), 24), labels[0]));
    }

    // The labels over the bursts and what they say in full.
    private readonly List<(Rect Place, string Full)> _burstLabels = [];

    /// <summary>All that the label pointed at would say if there were room for it.</summary>
    internal string? FullLabelAt(Point at) => _burstLabels.Where(l => l.Place.Contains(at)).Select(l => l.Full).FirstOrDefault();

    /// <summary>The grid lines of a plot with the numbers of its scales beside them.</summary>
    private void Grid(DrawingContext dc, Axis[] scales, Pen grid, GraphColors colors)
    {
        var plot = scales[0].Plot;
        var texts = ScaleTexts(scales, colors);
        for (var i = 0; i < texts.Count - 1; i++)
        {
            var y = Math.Round(plot.Bottom - (plot.Height * i / scales[0].Parts)) + 0.5;
            if (i == 0 || _options.Grid != GridLines.None)
            {
                dc.PushOpacity(Solid);
                dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
                dc.Pop();
            }
            dc.DrawText(texts[i], new Point(Left - 8 - texts[i].Width, y - (texts[i].Height / 2)));
        }
        if (scales[0].Key != GraphKeys.BossHp || !Separate)
        {
            dc.DrawText(texts[^1], new Point(Left - 8 - texts[^1].Width, plot.Top - 8 - texts[^1].Height));
        }
    }

    private void TimeScale(DrawingContext dc, Brush ink)
    {
        double room = _options.Grid switch { GridLines.Many => 45, GridLines.Some => 60, _ => 110 };
        room = Math.Min(room, Math.Max(40, PlotWidth / 4));
        double[] steps = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600];
        var step = steps.FirstOrDefault(s => s / _shown * PlotWidth >= room, 1200);
        var (first, last, free) = (SecondsAt(Left), SecondsAt(Left + PlotWidth), double.MinValue);
        foreach (var part in _graph!.IsCut ? _graph.Shown : [new Span(first, last)])
        {
            var skipped = part.From - _graph.Clock(part.From); // the same in all of a part
            for (var at = (Math.Ceiling((Math.Max(part.From, first) - skipped) / step) * step) + skipped; at <= Math.Min(part.To, last) + 0.001; at += step)
            {
                var text = Text(GraphText.Time(at - skipped), 11, ink);
                var x = XOf(at) - (text.Width / 2);
                if (x >= free) // two parts may meet right after a number
                {
                    dc.DrawText(text, new Point(x, _frame.TimeTop + 6));
                    free = x + text.Width + 4;
                }
            }
        }
    }

    private void Phases(DrawingContext dc, FightGraph graph, Brush ink)
    {
        var line = new Pen(ink, 1.5);
        // The first phase is named only where others are left out.
        var shown = Enumerable.Range(0, graph.Hp.Phases.Count).Where(i => !graph.Hidden.Contains(i) && (i > 0 || graph.Hidden.Count > 0)).ToList();
        for (var n = 0; n < shown.Count; n++)
        {
            var x = XOf(graph.Phases[shown[n]].From);
            if (x < Left || x > Left + PlotWidth)
            {
                continue;
            }
            if (shown[n] > 0)
            {
                dc.DrawLine(line, new Point(x, _frame.Plot.Top), new Point(x, _frame.TimeTop));
            }
            var text = Text(graph.NameOfPhase(shown[n]) ?? $"Phase {shown[n] + 1}", 12, Ink, FontWeights.SemiBold);
            var next = n + 1 < shown.Count ? XOf(graph.Phases[shown[n + 1]].From) - 4 : double.MaxValue;
            if (next - x - 5 < MinText)
            {
                continue;
            }
            Trim(text, next - x - 5);
            var fits = x + 5 + text.Width <= Left + PlotWidth;
            dc.DrawText(text, new Point(fits ? x + 5 : x - 5 - text.Width, _frame.Plot.Top + 2));
        }
    }

    private void Gaps(DrawingContext dc, FightGraph graph, Brush ink)
    {
        var hp = HasHp ? graph.Hp.Gaps.Except(graph.Hp.Transitions).ToList() : [];
        var unread = ShowsDamage || ShowsTotal ? graph.Total.Gaps.ToList() : [];
        var veil = ink.Clone();
        veil.Opacity = 0.09;
        foreach (var transition in graph.Hp.Transitions)
        {
            if (Visible(transition) is { } x)
            {
                dc.DrawRectangle(veil, null, new Rect(x.From, _frame.Plot.Top, x.Seconds, _frame.TimeTop - _frame.Plot.Top));
            }
            var gap = unread.FindIndex(g => transition.Overlap(g) >= 0.7 * Math.Max(transition.Seconds, g.Seconds));
            var average = gap >= 0 && graph.AverageOver(unread[gap]) is > 0 and var rate ? $", average {GraphText.Rate(rate)}" : "";
            if (gap >= 0)
            {
                unread.RemoveAt(gap);
            }
            Gap(dc, DamagePlot, transition, "Transition" + average, ink, 0.5);
        }
        foreach (var gap in unread)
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
        if (upright && (x.Seconds < text.Height || plot.Height < 2 * MinText))
        {
            return; // no room: pointing at it tells
        }
        Trim(text, (upright ? plot.Height : x.Seconds) - 8);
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

    private static void Fill(DrawingContext dc, Brush fill, List<Point> line, double zero)
    {
        if (line.Count < 2)
        {
            return;
        }
        var area = new StreamGeometry();
        using (var to = area.Open())
        {
            to.BeginFigure(new Point(line[0].X, zero), true, true);
            to.PolyLineTo(line, false, false);
            to.LineTo(new Point(line[^1].X, zero), false, false);
        }
        area.Freeze();
        dc.DrawGeometry(fill, null, area);
    }

    private void Line(DrawingContext dc, Pen pen, Brush dot, IEnumerable<Point> points)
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
        if (_overVideo is not null)
        {
            // A dark edge: a line has to stand out from any picture.
            dc.DrawGeometry(null, new Pen(VideoEdge, pen.Thickness + 2) { LineJoin = PenLineJoin.Round }, line);
        }
        dc.DrawGeometry(null, pen, line);
    }

    /// <summary>The line at the moment pointed at and what was read then, in a drawing of its own so the graph isn't drawn again.</summary>
    /// <summary>
    /// For the mouse, which tells of itself up to 1000 times a second: draws at once, then again no sooner than after
    /// <see cref="PointerEvery"/>.
    /// </summary>
    private void DrawPointerSoon()
    {
        if (_pointerTimer is { IsEnabled: true })
        {
            _pointerWaits = true;
            return;
        }
        if (_pointerTimer is null)
        {
            _pointerTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = PointerEvery };
            _pointerTimer.Tick += (_, _) =>
            {
                if (_pointerWaits)
                {
                    DrawPointer();
                }
                else
                {
                    _pointerTimer.Stop();
                }
            };
        }
        DrawPointer();
        _pointerTimer.Start();
    }

    private void DrawPointer()
    {
        _pointerWaits = false;
        using var dc = _pointer.RenderOpen();
        if (_graph is not { } graph || (_pointed ?? InOther()) is not { } pointed)
        {
            return;
        }
        if (_pointed is { } over && !Dragging && FullLabelAt(over) is { } full)
        {
            var label = Text(full, 12, Ink);
            var box = new Rect(Math.Clamp(over.X + 12, 2, Math.Max(2, ActualWidth - label.Width - 16)), Top + 4, label.Width + 14, label.Height + 8);
            dc.DrawRoundedRectangle(Resource("Theme.Panel", Brushes.Black), new Pen(Resource("Theme.Control", Brushes.Gray), 1), box, 5, 5);
            dc.DrawText(label, new Point(box.X + 7, box.Y + 4));
            return;
        }
        if ((_pointed is not null && DrawHandles(dc, graph, pointed)) || pointed.X < Left || pointed.X > Left + PlotWidth)
        {
            return;
        }
        var seconds = SecondsAt(pointed.X);
        if (seconds > graph.Shown[^1].To)
        {
            return;
        }
        // Uses a few pixels away count as pointed at.
        var moment = graph.At(seconds, Math.Max(0.3, 6 / PlotWidth * _shown));
        dc.DrawLine(new Pen(Ink, 1), new Point(pointed.X, Top), new Point(pointed.X, _frame.Bottom));

        List<(string Text, string? Id)> lines =
        [
            (GraphText.Time(graph.Clock(seconds), tenths: true), null),
            .. graph.Hp.Transitions.Where(t => t.Contains(seconds)).Select(t => ($"Transition to {graph.NameOfPhase(graph.PhaseAt(t.To)) ?? $"phase {graph.PhaseAt(t.To) + 1}"}", (string?)null)),
            .. graph.Bursts.Where(b => b.Time.Contains(seconds)).SelectMany(b => new[] { (GraphText.Into(b, seconds, graph.Origins.Contains(b.Time)) + (graph.UnseenEnds.Contains(b.Time) ? $" ({GraphText.EndNotSeen})" : ""), (string?)null), (GraphText.Since(b, seconds, graph.Total), null) }),
            ($"DPS, {GraphText.Dps(graph.Dps, graph.StartsOver)}: " + (moment.PerSecond is { } rate ? GraphText.Rate(rate) : "not read"), null),
            ((graph.StartsOver ? $"Total in {graph.NameOfPhase(graph.PhaseAt(seconds)) ?? $"phase {graph.PhaseAt(seconds) + 1}"}: " : "Total so far: ")
                + (moment.Total is { } total ? (moment.AtLeast ? "at least " : "") + GraphText.Damage(total) : "not read"), null),
        ];
        if (!graph.Hp.IsEmpty)
        {
            lines.Add(("Boss HP: " + (moment.BossHp is { } read
                ? GraphText.Percent(read.Percent) + (graph.Hp.Phases.Count > 1 ? $" ({graph.NameOfPhase(read.Phase) ?? $"phase {read.Phase + 1}"})" : "") : "not read"), null));
        }
        var on = graph.Bars.Where(b => (_options.IsShown(GraphKeys.Bar(GraphKeys.Buff(b.Id))) || _options.IsShown(GraphKeys.Buff(b.Id))) && b.Bars.Any(t => t.Contains(seconds))).Select(b => _looks.Name(b.Id, graph.Fight) + (b.Bars.Any(t => t.Contains(seconds) && t.To >= graph.Fight.Seconds) ? $" ({GraphText.EndNotSeen})" : "")).ToList();
        if (on.Count > 0)
        {
            lines.Add(("On: " + string.Join(", ", on), null));
        }
        lines.AddRange(moment.Uses.Where(u => graph.Shows(_options, GraphKeys.Skill(u.Id))).GroupBy(u => u.Id)
            .Select(g => (_looks.Name(g.Key, graph.Fight) + (g.Count() > 1 ? $"  ×{g.Count()}" : ""), (string?)g.Key)));

        const double Height = 19;
        _options.FindSharedLines(_rows.All);
        var colors = GraphColors.For(_options, Ink, Character, _graph?.OriginSkill);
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
                if (_looks.Picture(id, graph.Fight) is { } picture)
                {
                    SkillPicture.Draw(dc, new Rect(left + 7, middle - 8, 16, 16), picture);
                }
                left += 28;
            }
            dc.DrawText(texts[i], new Point(left, middle - (texts[i].Height / 2)));
        }
    }

    private Point? InOther() => _pointedInOther is { } part ? new Point(Left + (part * PlotWidth), DamagePlot.Top + (DamagePlot.Height * 0.55)) : null;

    /// <summary>The least room for a text that is cut short.</summary>
    private const double MinText = 20;

    /// <summary>Ends a text with "…" where it is wider than the room for it.</summary>
    private static void Trim(FormattedText text, double room)
    {
        if (text.Width > room)
        {
            (text.MaxLineCount, text.Trimming, text.MaxTextWidth) = (1, TextTrimming.CharacterEllipsis, Math.Max(1, room));
        }
    }

    private Brush Resource(string key, Brush otherwise) => TryFindResource(key) as Brush ?? otherwise;

    private FormattedText Text(string text, double size, Brush ink, FontWeight? weight = null) => new(
        text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal), size, ink,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
