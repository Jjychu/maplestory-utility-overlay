using System.Windows;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What the stats and the recording show on the graph: the section of the fight that is looked at, and the moment the recording is at.</summary>
internal sealed partial class FightGraphView
{
    private readonly DrawingVisual _marks = new();
    private double? _playing;
    private Span? _selecting;
    private IReadOnlyList<Span> _sections = [];
    private IReadOnlyList<Span>? _counted;

    /// <summary>A section was dragged over, or a drag for one went nowhere (null).</summary>
    public event Action<Span?>? SectionPicked;

    /// <summary>The next drag over the chart picks a section, also with the left button.</summary>
    public bool Selecting { get; set; }

    /// <summary>The sections that are looked at alone, in the order of time, or none: the rest of the chart is dimmed.</summary>
    public IReadOnlyList<Span> Sections
    {
        get => _sections;
        set
        {
            (_sections, _counted) = (value, null);
            BringIntoView(value.Count > 0 ? new Span(value[0].From, value[^1].To) : null);
            DrawMarks();
        }
    }

    /// <summary>What the stats count, if that is less than all of <see cref="Sections"/>, or none of it: the rest is dimmed too. Null for all.</summary>
    public IReadOnlyList<Span>? Counted
    {
        get => _counted;
        set
        {
            _counted = value;
            DrawMarks();
        }
    }

    // From where the drag began to where the mouse is, as far as the chart and the fight go.
    private void Select(double startX, double x)
    {
        double At(double place) => Math.Clamp(SecondsAt(Math.Clamp(place, Left, Left + PlotWidth)), _graph!.Shown[0].From, _graph.Shown[^1].To);
        var (a, b) = (At(startX), At(x));
        _selecting = new Span(Math.Min(a, b), Math.Max(a, b));
        DrawMarks();
    }

    // A click or a hair's breadth is no section.
    private void PickSelected()
    {
        const double Shortest = 1;
        var picked = _selecting is { } s && s.Seconds >= Shortest ? s : (Span?)null;
        _selecting = null;
        DrawMarks();
        SectionPicked?.Invoke(picked);
    }

    /// <summary>A moment of the chart was clicked, without a drag.</summary>
    public event Action<double>? Clicked;

    /// <summary>A moment of the chart was double-clicked.</summary>
    public event Action<double>? Picked;

    private void BringIntoView(Span? stretch)
    {
        if (stretch is not { } time)
        {
            return;
        }
        var (from, to) = (Packed(time.From), Packed(time.To));
        if (from < _from || to > _from + _shown)
        {
            var seconds = Math.Max(_shown, (to - from) * 1.2);
            Look(((from + to) / 2) - (seconds / 2), seconds);
            Moved?.Invoke();
        }
    }

    /// <summary>The moment of the fight the recording is at, or null.</summary>
    public double? Playing
    {
        get => _playing;
        set
        {
            if (_playing != value)
            {
                _playing = value;
                DrawMarks();
            }
        }
    }

    /// <summary>The moment of the fight at a point of the chart, or null beside it.</summary>
    internal double? MomentAt(Point at) =>
        _graph is { } graph && at.X >= Left && at.X <= Left + PlotWidth && at.Y >= Top && at.Y <= _frame.TimeTop && SecondsAt(at.X) is var seconds && seconds <= graph.Shown[^1].To ? seconds : null;

    private void DrawMarks()
    {
        using var dc = _marks.RenderOpen();
        if (_graph is not { } graph)
        {
            return;
        }
        var accent = Resource("Theme.Accent", Brushes.Orange);
        IReadOnlyList<Span> alone = _selecting is { } dragged ? [dragged] : _counted ?? _sections;
        if (alone.Count > 0 || (_selecting is null && _counted is not null))
        {
            var dim = Resource("Theme.Bg", Brushes.Black).Clone();
            dim.Opacity = 0.6;
            var height = _frame.TimeTop - Top;
            var dimmed = Left;
            foreach (var section in alone)
            {
                var (from, to) = (Math.Clamp(XOf(section.From), Left, Left + PlotWidth), Math.Clamp(XOf(section.To), Left, Left + PlotWidth));
                dc.DrawRectangle(dim, null, new Rect(dimmed, Top, Math.Max(0, from - dimmed), height));
                dimmed = Math.Max(dimmed, to);
            }
            dc.DrawRectangle(dim, null, new Rect(dimmed, Top, Left + PlotWidth - dimmed, height));
            foreach (var section in _selecting is { } now ? [now] : _sections)
            {
                foreach (var end in new[] { section.From, section.To })
                {
                    var edge = Math.Clamp(XOf(end), Left, Left + PlotWidth);
                    dc.DrawLine(new Pen(GraphColors.For(_options, Ink, Character, _graph?.OriginSkill).Section, 2), new Point(edge, Top), new Point(edge, _frame.TimeTop));
                }
            }
        }
        if (_playing is { } playing && graph.IsShown(playing) && XOf(playing) is var at && at >= Left && at <= Left + PlotWidth)
        {
            dc.DrawLine(new Pen(accent, 2), new Point(at, Top), new Point(at, _frame.Bottom));
            dc.DrawGeometry(accent, null, Geometry.Parse(FormattableString.Invariant($"M{at - 5},{Top - 6} H{at + 5} L{at},{Top + 2} Z")));
        }
    }
}
