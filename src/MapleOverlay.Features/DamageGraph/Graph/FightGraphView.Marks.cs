using System.Windows;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What other windows show on the graph: the stretch a statistic is about, and the moment the recording is at.</summary>
internal sealed partial class FightGraphView
{
    private readonly DrawingVisual _marks = new();
    private Span? _marked;
    private double? _playing;

    /// <summary>A moment of the chart was double-clicked.</summary>
    public event Action<double>? Picked;

    /// <summary>The stretch that is marked, or null. It is brought into view.</summary>
    public Span? Marked
    {
        get => _marked;
        set
        {
            _marked = value;
            if (value is { } time)
            {
                var (from, to) = (Packed(time.From), Packed(time.To));
                if (from < _from || to > _from + _shown)
                {
                    var seconds = Math.Max(_shown, (to - from) * 1.2);
                    Look(((from + to) / 2) - (seconds / 2), seconds);
                    Moved?.Invoke();
                }
            }
            DrawMarks();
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
        if (_marked is { } time && Visible(time) is { } x)
        {
            var veil = accent.Clone();
            veil.Opacity = 0.14;
            dc.DrawRectangle(veil, new Pen(accent, 1.5), new Rect(x.From, Top, x.Seconds, _frame.TimeTop - Top));
        }
        if (_playing is { } now && graph.IsShown(now) && XOf(now) is var at && at >= Left && at <= Left + PlotWidth)
        {
            dc.DrawLine(new Pen(accent, 2), new Point(at, Top), new Point(at, _frame.Bottom));
            dc.DrawGeometry(accent, null, Geometry.Parse(FormattableString.Invariant($"M{at - 5},{Top - 6} H{at + 5} L{at},{Top + 2} Z")));
        }
    }
}
