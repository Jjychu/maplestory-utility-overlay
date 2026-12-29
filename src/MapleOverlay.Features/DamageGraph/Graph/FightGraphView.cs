using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// Draws a fight: the damage and the boss's HP over time, the burst windows behind them, the skill uses on the damage line
/// and the bars under it. About two minutes fit in its width; <see cref="From"/> moves along a longer fight. Pointing at it
/// reads that moment.
/// </summary>
internal sealed class FightGraphView : FrameworkElement
{
    /// <summary>The most seconds shown at once.</summary>
    public const double MaxShown = 120;

    private const double MinShown = 30;
    private const double Left = 122, Right = 52, Top = 22, PlotHeight = 330, HpHeight = 130, HpSpace = 14, TimeHeight = 24, RowHeight = 22;
    private const double MarkerSize = 22;

    /// <summary>Follows the theme, so that a change of it draws the graph again.</summary>
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        "Ink", typeof(Brush), typeof(FightGraphView), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DrawingVisual _pointer = new();
    private readonly ISkillLooks _looks;
    private FightGraph? _graph;
    private GraphOptions _options = new();
    private double _from;
    private Point? _pointed;
    private (double X, double From)? _drag;

    public FightGraphView(ISkillLooks looks)
    {
        _looks = looks;
        AddVisualChild(_pointer);
        SetResourceReference(InkProperty, "Theme.Text");
        ClipToBounds = true;
        Focusable = false;
    }

    /// <summary><see cref="From"/> was changed by dragging the graph.</summary>
    public event Action? Moved;

    /// <summary>The first second shown.</summary>
    public double From
    {
        get => _from;
        set
        {
            var from = Math.Clamp(value, 0, MaxFrom);
            if (from != _from)
            {
                _from = from;
                InvalidateVisual();
            }
        }
    }

    /// <summary>How many seconds are shown.</summary>
    public double Shown => Math.Clamp(_graph?.Fight.Seconds ?? MaxShown, MinShown, MaxShown);

    public double MaxFrom => Math.Max(0, (_graph?.Fight.Seconds ?? 0) - Shown);

    protected override int VisualChildrenCount => 1;

    private Brush Ink => (Brush)GetValue(InkProperty);

    private bool HasHp => _graph is { Hp.IsEmpty: false };

    private bool Separate => _options.SeparateBossHp && HasHp;

    private Rect DamagePlot => new(Left, Top, Math.Max(1, ActualWidth - Left - Right), PlotHeight);

    private Rect HpPlot => Separate ? new(Left, Top + PlotHeight + HpSpace, DamagePlot.Width, HpHeight) : DamagePlot;

    public void Show(FightGraph graph, GraphOptions options)
    {
        var other = !ReferenceEquals(graph, _graph);
        (_graph, _options) = (graph, options);
        _from = other ? 0 : Math.Clamp(_from, 0, MaxFrom);
        if (other)
        {
            _pointed = null;
        }
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>Reads a moment as if it were pointed at.</summary>
    internal void PointAt(double seconds)
    {
        _pointed = new Point(XOf(seconds), DamagePlot.Top + (DamagePlot.Height * 0.55));
        DrawPointer();
    }

    protected override Visual GetVisualChild(int index) => _pointer;

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width,
        HpPlot.Bottom + TimeHeight + ((_graph?.Bars.Count ?? 0) * RowHeight) + 4);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var at = e.GetPosition(this);
        if (_drag is { } drag && e.LeftButton == MouseButtonState.Pressed)
        {
            From = drag.From - ((at.X - drag.X) * Shown / DamagePlot.Width);
            Moved?.Invoke();
        }
        _pointed = at;
        DrawPointer();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _pointed = null;
        DrawPointer();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (MaxFrom > 0 && CaptureMouse())
        {
            _drag = (e.GetPosition(this).X, From);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnLostMouseCapture(MouseEventArgs e) => _drag = null;

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // so that the mouse is seen everywhere
        if (_graph is not { } graph)
        {
            return;
        }
        var colors = GraphColors.For(Ink);
        var muted = Resource("Theme.Muted", Brushes.Gray);
        var grid = new Pen(Resource("Theme.Line", Brushes.DimGray), 1);
        var damage = DamageScale(graph);
        var hp = HpScale(graph);
        var plots = Separate ? new[] { DamagePlot, HpPlot } : [DamagePlot];

        // The burst windows, over the whole height.
        foreach (var burst in graph.Bursts)
        {
            if (Visible(burst.Time) is not { } x)
            {
                continue;
            }
            dc.DrawRectangle(colors.Burst(burst.Kind), null, new Rect(x.From, DamagePlot.Top, x.To - x.From, plots[^1].Bottom - DamagePlot.Top));
            var name = Text(GraphText.Name(burst.Kind), 12, Ink, FontWeights.SemiBold);
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            if (x.To - x.From >= 24)
            {
                name.MaxTextWidth = x.To - x.From;
                dc.DrawText(name, new Point(x.From + 2, DamagePlot.Top - 19));
            }
        }

        Grid(dc, DamagePlot, grid, muted, damage, left: true);
        if (HasHp)
        {
            Grid(dc, HpPlot, Separate ? grid : null, muted, hp, left: false);
        }
        TimeScale(dc, plots, grid, muted);

        Gaps(dc, graph, colors, muted);

        // Where each phase begins.
        for (var i = 1; i < graph.Hp.Phases.Count; i++)
        {
            var x = XOf(graph.Hp.Phases[i].First.Seconds);
            if (x < DamagePlot.Left || x > DamagePlot.Right)
            {
                continue;
            }
            dc.DrawLine(new Pen(muted, 1.5), new Point(x, DamagePlot.Top), new Point(x, plots[^1].Bottom));
            dc.DrawText(Text($"Phase {i + 1}", 12, Ink, FontWeights.SemiBold), new Point(x + 5, plots[^1].Bottom - 20));
        }

        var line = new Pen(colors.Damage, 2) { LineJoin = PenLineJoin.Round };
        dc.PushClip(new RectangleGeometry(Rect.Inflate(DamagePlot, 0, 2)));
        foreach (var run in _options.TotalDamage ? graph.Total.Runs : graph.PerSecond)
        {
            Line(dc, line, colors.Damage, run.Select(p => new Point(XOf(p.Seconds), damage.Y(p.Value))));
        }
        dc.Pop();

        // On top of the damage, so that its dashes still show where the two lie on each other.
        if (HasHp)
        {
            var pen = new Pen(colors.Hp, 2) { DashStyle = new DashStyle([4, 2.5], 0), DashCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round };
            dc.PushClip(new RectangleGeometry(Rect.Inflate(HpPlot, 0, 2)));
            for (var i = 0; i < graph.Hp.Phases.Count; i++)
            {
                var added = graph.Hp.Added(i, _options.JoinPhases);
                foreach (var run in graph.Hp.Phases[i].Runs)
                {
                    Line(dc, pen, colors.Hp, run.Select(p => new Point(XOf(p.Seconds), hp.Y(p.Value + added))));
                }
            }
            dc.Pop();
        }

        if (graph.Total.IsEmpty)
        {
            var none = Text("No damage was read in this fight. Was Battle Analysis open and running?", 13, muted);
            dc.DrawText(none, new Point(DamagePlot.Left + ((DamagePlot.Width - none.Width) / 2), DamagePlot.Top + 40));
        }

        Uses(dc, graph, damage, muted);
        Bars(dc, graph, colors, grid);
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
        if (_options.TotalDamage)
        {
            var max = graph.TotalScale(_options.JoinPhases);
            return new Axis(DamagePlot, max, Scale.Step(max, 6), _options.FlipDamage, GraphText.Damage);
        }
        var peak = graph.PerSecond.SelectMany(l => l).Select(p => p.Value).DefaultIfEmpty(0).Max();
        var top = Scale.Top(peak, 6);
        return new Axis(DamagePlot, top, Scale.Step(peak * 1.15, 6), _options.FlipDamage, GraphText.Rate);
    }

    private Axis HpScale(FightGraph graph)
    {
        var full = graph.Hp.Full(_options.JoinPhases);
        return new Axis(HpPlot, full, Scale.Step(full, Separate ? 4 : 6), _options.FlipBossHp, v => v.ToString("0", CultureInfo.InvariantCulture) + "%");
    }

    private double XOf(double seconds) => DamagePlot.Left + ((seconds - _from) / Shown * DamagePlot.Width);

    /// <summary>The part of a stretch of time that is shown, in pixels, or null.</summary>
    private Span? Visible(Span time)
    {
        var (from, to) = (Math.Max(XOf(time.From), DamagePlot.Left), Math.Min(XOf(time.To), DamagePlot.Right));
        return to > from ? new Span(from, to) : null;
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
            dc.DrawText(text, new Point(left ? plot.Left - 6 - text.Width : plot.Right + 6, y - (text.Height / 2)));
        }
    }

    private void TimeScale(DrawingContext dc, Rect[] plots, Pen grid, Brush ink)
    {
        var step = Shown > 60 ? 15 : 5;
        for (var at = Math.Ceiling(_from / step) * step; at <= _from + Shown + 0.001; at += step)
        {
            var x = Math.Round(XOf(at)) + 0.5;
            foreach (var plot in plots)
            {
                dc.DrawLine(grid, new Point(x, plot.Bottom), new Point(x, plot.Bottom + 4));
            }
            var text = Text(GraphText.Time(at), 11, ink);
            dc.DrawText(text, new Point(x - (text.Width / 2), plots[^1].Bottom + 6));
        }
    }

    private void Gaps(DrawingContext dc, FightGraph graph, GraphColors colors, Brush ink)
    {
        var hp = graph.Hp.Gaps.ToList();
        foreach (var gap in graph.Total.Gaps)
        {
            // Overlaid, one that both numbers have is drawn once.
            var both = Separate ? -1 : hp.FindIndex(h => h.Overlap(gap) >= 0.7 * Math.Max(h.Seconds, gap.Seconds));
            if (both >= 0)
            {
                hp.RemoveAt(both);
            }
            var average = !_options.TotalDamage && graph.AverageOver(gap) is { } rate ? $", average {GraphText.Rate(rate)}" : "";
            Gap(dc, DamagePlot, gap, colors.Hatch, (both >= 0 || Separate ? "Not read" : "Damage not read") + average, ink, 0.5);
        }
        foreach (var gap in hp)
        {
            Gap(dc, HpPlot, gap, Separate ? colors.Hatch : null, Separate ? "Not read" : "Boss HP not read", ink, Separate ? 0.5 : 0.8);
        }
    }

    private void Gap(DrawingContext dc, Rect plot, Span gap, Brush? hatch, string label, Brush ink, double height)
    {
        if (Visible(gap) is not { } x)
        {
            return;
        }
        var width = x.To - x.From;
        dc.DrawRectangle(hatch, null, new Rect(x.From, plot.Top, width, plot.Height));
        var text = Text(label, 12, ink);
        var center = new Point(x.From + (width / 2), plot.Top + (plot.Height * height));
        var upright = width < text.Width + 8;
        if (upright && (width < text.Height || plot.Height < text.Width))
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

    private void Uses(DrawingContext dc, FightGraph graph, Axis damage, Brush stem)
    {
        var uses = graph.Uses.Where(u => !_options.HiddenSkills.Contains(u.Id)).ToList();
        // Where the damage wasn't read there is no line to sit on: they stay at the bottom.
        var line = uses.Select(u => (X: XOf(u.Seconds), Y:
            (_options.TotalDamage ? graph.Total.At(u.Seconds) : DamagePerSecond.At(graph.Total, u.Seconds)) is { } value ? damage.Y(value) : DamagePlot.Bottom)).ToList();
        var middle = MarkerStack.Place(line, MarkerSize, DamagePlot.Top, DamagePlot.Bottom);
        var shown = Enumerable.Range(0, uses.Count).Where(i => line[i].X >= DamagePlot.Left - 1 && line[i].X <= DamagePlot.Right + 1).ToList();
        var stems = new Pen(stem, 1);
        foreach (var i in shown.Where(i => Math.Abs(middle[i] - line[i].Y) > MarkerSize / 2))
        {
            dc.DrawLine(stems, new Point(line[i].X, line[i].Y), new Point(line[i].X, middle[i]));
        }
        var ring = new Pen(Resource("Theme.Card", Brushes.Black), 1.5);
        foreach (var i in shown)
        {
            SkillBadge.Draw(dc, new Point(line[i].X, middle[i]), MarkerSize, _looks.Picture(uses[i].Id), NumberOf(graph, uses[i].Id), ring, PixelsPerDip);
        }
    }

    private void Bars(DrawingContext dc, FightGraph graph, GraphColors colors, Pen grid)
    {
        var top = HpPlot.Bottom + TimeHeight;
        for (var i = 0; i < graph.Bars.Count; i++)
        {
            var row = graph.Bars[i];
            var middle = top + ((i + 0.5) * RowHeight);
            var x = 4d;
            if (_looks.Picture(row.Id) is { } picture)
            {
                SkillBadge.Draw(dc, new Point(12, middle), 16, picture, 1, null, PixelsPerDip);
                x = 24;
            }
            var name = Text(_looks.Name(row.Id, graph.Fight), 12, Ink);
            name.MaxTextWidth = Left - 6 - x;
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(name, new Point(x, middle - (name.Height / 2)));
            dc.DrawLine(grid, new Point(Left, Math.Round(middle) + 0.5), new Point(DamagePlot.Right, Math.Round(middle) + 0.5));
            foreach (var bar in row.Bars)
            {
                if (Visible(bar) is { } shown)
                {
                    dc.DrawRoundedRectangle(row.Id is null ? colors.Bind : colors.Bar, null,
                        new Rect(shown.From, middle - 5, Math.Max(2, shown.To - shown.From), 10), 3, 3);
                }
            }
        }
    }

    /// <summary>The line at the moment pointed at and what was read then, in a drawing of its own so the graph isn't drawn again.</summary>
    private void DrawPointer()
    {
        using var dc = _pointer.RenderOpen();
        if (_graph is not { } graph || _pointed is not { } pointed || pointed.X < DamagePlot.Left || pointed.X > DamagePlot.Right)
        {
            return;
        }
        var seconds = _from + ((pointed.X - DamagePlot.Left) / DamagePlot.Width * Shown);
        if (seconds > graph.Fight.Seconds)
        {
            return;
        }
        // As near as half a picture's width.
        var moment = graph.At(seconds, Math.Max(0.3, MarkerSize / 2 / DamagePlot.Width * Shown));
        var bottom = HpPlot.Bottom + TimeHeight + (graph.Bars.Count * RowHeight);
        dc.DrawLine(new Pen(Ink, 1), new Point(pointed.X, DamagePlot.Top), new Point(pointed.X, bottom));

        var hp = moment.BossHp is { } read
            ? GraphText.Percent(read.Percent) + (graph.Hp.Phases.Count > 1 ? $" (phase {read.Phase + 1})" : "") : "not read";
        var lines = new List<(string Text, string? Id)>
        {
            (GraphText.Time(seconds, tenths: true), null),
            ("Damage per second: " + (moment.PerSecond is { } rate ? GraphText.Rate(rate) : "not read"), null),
            ("Total so far: " + (moment.Total is { } total ? GraphText.Damage(total) : "not read"), null),
        };
        if (HasHp)
        {
            lines.Add(("Boss HP: " + hp, null));
        }
        lines.AddRange(moment.Uses.Where(u => !_options.HiddenSkills.Contains(u.Id)).Select(u => (_looks.Name(u.Id, graph.Fight), (string?)u.Id)));

        const double Height = 19;
        var texts = lines.Select((l, i) => Text(l.Text, 12, Ink, i == 0 ? FontWeights.SemiBold : FontWeights.Normal)).ToList();
        var size = new Size(texts.Select((t, i) => t.Width + (lines[i].Id is null ? 0 : 22)).Max() + 18, (lines.Count * Height) + 12);
        var x = pointed.X + 14 + size.Width > ActualWidth ? pointed.X - 14 - size.Width : pointed.X + 14;
        var y = Math.Clamp(pointed.Y - (size.Height / 2), 2, Math.Max(2, ActualHeight - size.Height - 2));
        dc.DrawRoundedRectangle(Resource("Theme.Panel", Brushes.Black), new Pen(Resource("Theme.Control", Brushes.Gray), 1), new Rect(new Point(x, y), size), 6, 6);
        for (var i = 0; i < lines.Count; i++)
        {
            var left = x + 9;
            var middle = y + 6 + ((i + 0.5) * Height);
            if (lines[i].Id is { } id)
            {
                SkillBadge.Draw(dc, new Point(left + 8, middle), 16, _looks.Picture(id), NumberOf(graph, id), null, PixelsPerDip);
                left += 22;
            }
            dc.DrawText(texts[i], new Point(left, middle - (texts[i].Height / 2)));
        }
    }

    internal static int NumberOf(FightGraph graph, string id) => graph.SkillIds.ToList().IndexOf(id) + 1;

    private double PixelsPerDip => VisualTreeHelper.GetDpi(this).PixelsPerDip;

    private Brush Resource(string key, Brush otherwise) => TryFindResource(key) as Brush ?? otherwise;

    private FormattedText Text(string text, double size, Brush ink, FontWeight? weight = null) => new(
        text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal), size, ink, PixelsPerDip);
}

/// <summary>The graph's own colours, one set for dark themes and one for the light one. Checked to be told apart by colour-blind readers.</summary>
internal sealed record GraphColors(Brush Damage, Brush Hp, Brush Bar, Brush Bind, Brush Hatch, Brush BurstFill, Brush MiniFill, Brush UnknownFill)
{
    private static readonly GraphColors Dark = new(
        Fill(0xFF4B9BF0), Fill(0xFFD9742B), Fill(0xFF199E70), Fill(0xFFD55181), Stripes(0x30A2A8B5), Fill(0x38F2C53C), Fill(0x409085E9), Fill(0x38A2A8B5));

    private static readonly GraphColors Light = new(
        Fill(0xFF1F6FD0), Fill(0xFFC85A08), Fill(0xFF1B8F66), Fill(0xFFC43E70), Stripes(0x3062626B), Fill(0x50F2C53C), Fill(0x409085E9), Fill(0x3062626B));

    /// <param name="ink">The theme's text colour: light text means a dark theme.</param>
    public static GraphColors For(Brush ink) =>
        ink is SolidColorBrush { Color: var c } && (0.3 * c.R) + (0.59 * c.G) + (0.11 * c.B) < 128 ? Light : Dark;

    public Brush Burst(BurstKind kind) => kind switch
    {
        BurstKind.Burst => BurstFill,
        BurstKind.MiniBurst => MiniFill,
        _ => UnknownFill,
    };

    private static SolidColorBrush Fill(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
    }

    private static DrawingBrush Stripes(uint argb)
    {
        var brush = new DrawingBrush(new GeometryDrawing(null, new Pen(Fill(argb), 2), new LineGeometry(new Point(0, 4), new Point(8, 4))))
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 8, 8), ViewboxUnits = BrushMappingMode.Absolute, Transform = new RotateTransform(-45),
        };
        brush.Freeze();
        return brush;
    }
}
