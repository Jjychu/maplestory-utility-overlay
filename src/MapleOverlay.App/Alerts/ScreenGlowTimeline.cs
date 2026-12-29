using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MapleOverlay.Core.Alerts;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using FlowDirection = System.Windows.FlowDirection;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The screen effect editor: a lane for each layer, with the layer's strength drawn over time from the same curve the
/// glow itself is drawn with. The parts of the drawing are dragged to change the layer: its ends, its fades, its height,
/// its ramp or cycle, and the marks under it for how fast the pattern moves. A drag shows at once and is written to the
/// layer when the button is let go (each step would rewrite the settings file).
/// While the glow is showing (a Test, say), a line runs along the lanes in real time.
/// </summary>
internal sealed class ScreenGlowTimeline : FrameworkElement
{
    /// <summary>What part of a lane the pointer is on or drags.</summary>
    internal enum Handle
    {
        None,
        Start,
        End,
        FadeIn,
        FadeOut,
        Strength,
        Ramp,
        Cycle,
        Pace,
        Loop,
    }

    internal const int Lanes = 3;
    internal const double Gap = 4;
    private const double OnHeight = 62;
    private const double OffHeight = 24;
    private const double PlotTop = 8;
    private const double PlotBottom = 48;
    private const double Ruler = 18;
    private const double DotReach = 8;
    private const double EdgeReach = 6;

    /// <summary>How far a press may move and still be a click.</summary>
    private const double ClickSlack = 3;

    // Seconds the axis can span after "ready", so a clip has room to be dragged longer.
    private static readonly double[] Spans = [2, 4, 6, 10, 15, 20, 30];
    private static readonly double[] TickSteps = [0.5, 1, 2, 5, 10];

    /// <summary>Where the running line is, in seconds from the left edge; below 0 there is none.</summary>
    internal static readonly DependencyProperty PlayheadProperty = DependencyProperty.Register(
        nameof(Playhead), typeof(double), typeof(ScreenGlowTimeline), new FrameworkPropertyMetadata(-1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private IScreenGlowChoice?[] _layers = [null, null, null];
    private string[] _offTexts = ["", "", ""];
    private bool _hasLead;
    private int _picked;
    private (double Before, double After) _axis = (0, 2);
    private (int Lane, Handle Handle) _hover = (-1, Handle.None);
    private Drag? _drag;

    private sealed record Drag(int Lane, Handle Handle, IScreenGlowChoice Layer, ScreenGlowOptions Draft, Point From, Vector Grab, double FromSeconds)
    {
        public bool Moved { get; set; }
    }

    /// <summary>A lane was pressed: 0 and 1 for the layers, 2 for the plain glow.</summary>
    public event Action<int>? Picked;

    /// <summary>A drag has changed a layer.</summary>
    public event Action? Edited;

    /// <param name="offTexts">What each lane says while it has no layer.</param>
    public void Show(IReadOnlyList<IScreenGlowChoice?> layers, bool hasLead, int picked = 0, IReadOnlyList<string>? offTexts = null)
    {
        _layers = [.. layers];
        (_hasLead, _picked) = (hasLead, picked);
        _offTexts = offTexts is null ? ["", "", ""] : [.. offTexts];
        if (_drag is { } drag && !ReferenceEquals(_layers[drag.Lane], drag.Layer))
        {
            CancelDrag();
        }
        if (_drag is null)
        {
            _axis = AxisFor(_layers, hasLead);
        }
        InvalidateMeasure();
        InvalidateVisual();
    }

    internal double Playhead => (double)GetValue(PlayheadProperty);

    /// <summary>Seconds before "ready", and after it, that the lanes span: more than the layers take, so they can be made longer.</summary>
    internal (double Before, double After) Axis => _axis;

    internal static double LaneHeight(bool on) => on ? OnHeight : OffHeight;

    private static (double Before, double After) AxisFor(IReadOnlyList<IScreenGlowChoice?> layers, bool hasLead)
    {
        var after = 1.5 * layers.Max(l => (l?.Milliseconds ?? 0) / 1000.0);
        var before = 1.5 * layers.Max(l => l?.LeadSeconds ?? 0);
        return (hasLead ? Room(before) : 0, Room(after));

        static double Room(double wanted) => Spans.FirstOrDefault(s => s >= wanted, Spans[^1]);
    }

    /// <summary>Runs the line to the end, starting at a layer that begins <paramref name="leadSeconds"/> before "ready".</summary>
    public void Play(int leadSeconds)
    {
        var from = Math.Max(0, _axis.Before - leadSeconds);
        var after = _layers.Max(l => (l?.Milliseconds ?? 0) / 1000.0);
        var to = _axis.Before + after;
        if (after <= 0 || to <= from)
        {
            return;
        }
        var run = new DoubleAnimation(from, to, TimeSpan.FromSeconds(to - from)) { FillBehavior = FillBehavior.Stop };
        Timeline.SetDesiredFrameRate(run, 30);
        BeginAnimation(PlayheadProperty, run);
    }

    /// <summary>The strength of one layer over time, as the glow is drawn: seconds from its start, and 0 to 1.</summary>
    internal static IReadOnlyList<(double At, double Level)> Curve(IScreenGlowChoice layer, int leadSeconds)
    {
        var length = TimeSpan.FromSeconds(leadSeconds) + TimeSpan.FromMilliseconds(layer.Milliseconds);
        var curve = ScreenBorder.Animation(layer.Intensity, length, ScreenGlowLimits.LookOf(layer), new Random(1));
        return [.. curve.KeyFrames.Cast<DoubleKeyFrame>().Select(k => (k.KeyTime.TimeSpan.TotalSeconds, k.Value))];
    }

    // ---- Where things are ----

    private double LaneTop(int lane) => Enumerable.Range(0, lane).Sum(i => LaneHeight(_layers[i] is not null) + Gap);

    private double LanesBottom => LaneTop(Lanes) - Gap;

    private int LaneAt(double y)
    {
        for (var lane = 0; lane < Lanes - 1; lane++)
        {
            if (y < LaneTop(lane + 1) - Gap / 2)
            {
                return lane;
            }
        }
        return Lanes - 1;
    }

    private double Total => _axis.Before + _axis.After;

    /// <summary>The place across the lanes of a time, in seconds after "ready".</summary>
    internal double XOf(double seconds) => (seconds + _axis.Before) / Total * ActualWidth;

    private double SecondsAt(double x) => x / Math.Max(1, ActualWidth) * Total - _axis.Before;

    private static double YOf(double level) => PlotBottom - level * (PlotBottom - PlotTop);

    private int LeadOf(IScreenGlowChoice layer) => _hasLead ? layer.LeadSeconds : 0;

    private double LengthOf(IScreenGlowChoice layer) => LeadOf(layer) + layer.Milliseconds / 1000.0;

    // As the glow itself limits them: a quarter of its length to come up, three quarters to go.
    private double FadeInOf(IScreenGlowChoice layer) => Math.Min(layer.FadeInMilliseconds / 1000.0, LengthOf(layer) / 4);

    private double FadeOutOf(IScreenGlowChoice layer) => Math.Min(layer.FadeMilliseconds / 1000.0, LengthOf(layer) * 3 / 4);

    // The other repeating motions start from their own low point.
    private static bool HasFadeIn(ScreenGlowMotion motion) => !ScreenGlowMotions.Repeats(motion) || motion == ScreenGlowMotion.Pulse;

    /// <summary>How long one round of a repeating motion takes at normal speed, in seconds.</summary>
    private static double PeriodOf(ScreenGlowMotion motion) => motion switch
    {
        ScreenGlowMotion.Pulse => ScreenBorder.PulsePeriod.TotalSeconds,
        ScreenGlowMotion.Heartbeat => ScreenBorder.HeartbeatPeriod.TotalSeconds,
        ScreenGlowMotion.Swell => ScreenBorder.SwellPeriod.TotalSeconds,
        _ => 2 * Math.PI / 1.3, // the wander's slow drift
    };

    // The cycle handle sits after enough rounds to be clear of the start, and one still inside the clip where it can be.
    private (double From, double Rounds) CycleOf(IScreenGlowChoice layer)
    {
        var period = PeriodOf(layer.Motion) / (layer.MotionSpeed / 100.0);
        var from = layer.Motion == ScreenGlowMotion.Pulse ? FadeInOf(layer) : 0;
        var clear = 40 * Total / Math.Max(1, ActualWidth);
        var fits = Math.Max(1, Math.Floor((LengthOf(layer) - from) / period));
        return (from, Math.Min(Math.Ceiling(clear / period), fits));
    }

    /// <summary>Where a lane's handle is, in this element's own coordinates; null when the layer has no such handle.</summary>
    internal Point? PlaceOf(int lane, Handle handle)
    {
        if (LayerIn(lane) is not { } layer)
        {
            return null;
        }
        var top = LaneTop(lane);
        var start = -LeadOf(layer);
        var end = layer.Milliseconds / 1000.0;
        var level = layer.Intensity;
        var low = level * ScreenBorder.RampLow;
        Point At(double seconds, double y) => new(XOf(seconds), top + y);
        switch (handle)
        {
            case Handle.Start:
                return _hasLead ? At(start, PlotBottom - 8) : null;
            case Handle.End:
                return At(end, PlotBottom - 8);
            case Handle.FadeIn:
                return HasFadeIn(layer.Motion) ? At(start + FadeInOf(layer), YOf(layer.Motion == ScreenGlowMotion.Ramp ? low : level)) : null;
            case Handle.FadeOut:
                return At(end - FadeOutOf(layer), YOf(layer.Motion == ScreenGlowMotion.RampDown ? low : level));
            case Handle.Strength:
                return At((start + FadeInOf(layer) + end - FadeOutOf(layer)) / 2, YOf(level));
            case Handle.Ramp:
                var rampEnd = Math.Min(start + FadeInOf(layer) + layer.RampMilliseconds / 1000.0, end - FadeOutOf(layer));
                return ScreenGlowMotions.IsRamp(layer.Motion) ? At(rampEnd, PlotBottom) : null;
            case Handle.Cycle when ScreenGlowMotions.Repeats(layer.Motion):
                // While it is dragged it stays on the round that was taken hold of.
                var (from, rounds) = CycleOf(_drag is { } drag && drag.Lane == lane ? drag.Layer : layer);
                return At(Math.Min(start + from + rounds * PeriodOf(layer.Motion) / (layer.MotionSpeed / 100.0), end), PlotBottom);
            case Handle.Pace:
                return ScreenGlowLimits.Moves(layer.Pattern) ? At((start + end) / 2, (PlotBottom + OnHeight) / 2) : null;
            case Handle.Loop:
                return ScreenGlowLimits.CanRepeat(layer.Pattern) ? At(end, (PlotBottom + OnHeight) / 2) - new Vector(9, 0) : null;
            default:
                return null;
        }
    }

    private IScreenGlowChoice? LayerIn(int lane) => _drag is { } drag && drag.Lane == lane ? drag.Draft : _layers[lane];

    /// <summary>What is under the pointer.</summary>
    internal (int Lane, Handle Handle) HitTest(Point at)
    {
        var lane = LaneAt(at.Y);
        if (_layers[lane] is not { } layer)
        {
            return (lane, Handle.None);
        }
        var dot = new[] { Handle.FadeOut, Handle.FadeIn, Handle.Ramp, Handle.Cycle }
            .Select(h => (Handle: h, Away: PlaceOf(lane, h) is { } place ? (place - at).Length : double.MaxValue))
            .MinBy(h => h.Away);
        if (dot.Away <= DotReach)
        {
            return (lane, dot.Handle);
        }
        var y = at.Y - LaneTop(lane);
        var (start, end) = (XOf(-LeadOf(layer)), XOf(layer.Milliseconds / 1000.0));
        if (y > PlotBottom && PlaceOf(lane, Handle.Loop) is { } loop && Math.Abs(loop.X - at.X) <= 8)
        {
            return (lane, Handle.Loop);
        }
        if (Math.Abs(at.X - end) <= EdgeReach)
        {
            return (lane, Handle.End);
        }
        if (_hasLead && Math.Abs(at.X - start) <= EdgeReach)
        {
            return (lane, Handle.Start);
        }
        if (at.X < start || at.X > end)
        {
            return (lane, Handle.None);
        }
        if (y > PlotBottom)
        {
            return (lane, ScreenGlowLimits.Moves(layer.Pattern) ? Handle.Pace : Handle.None);
        }
        return (lane, Math.Abs(y - YOf(layer.Intensity)) <= EdgeReach ? Handle.Strength : Handle.None);
    }

    // ---- Dragging ----

    /// <summary>A press: picks the lane, and takes hold of what is under the pointer. True if there is something to drag.</summary>
    internal bool Press(Point at)
    {
        var (lane, handle) = HitTest(at);
        Picked?.Invoke(lane);
        if (handle == Handle.None || _layers[lane] is not { } layer)
        {
            return false;
        }
        var draft = new ScreenGlowOptions();
        ScreenGlowLimits.CopyLayer(layer, draft);
        var grab = handle is Handle.Pace or Handle.Loop || PlaceOf(lane, handle) is not { } place ? default : at - place;
        // The marks under a clip stretch from its start; right at the start there would be nothing to stretch.
        var from = Math.Max(SecondsAt(at.X) + LeadOf(layer), 10 * Total / Math.Max(1, ActualWidth));
        _drag = new Drag(lane, handle, layer, draft, at, grab, from);
        InvalidateVisual();
        return true;
    }

    internal void DragTo(Point at)
    {
        if (_drag is not { } drag || drag.Handle == Handle.Loop || (!drag.Moved && (at - drag.From).Length < ClickSlack))
        {
            return;
        }
        drag.Moved = true;
        var draft = drag.Draft;
        var place = at - drag.Grab;
        var seconds = SecondsAt(Math.Clamp(place.X, 0, ActualWidth));
        var start = -LeadOf(draft);
        switch (drag.Handle)
        {
            case Handle.Start:
                draft.LeadSeconds = (int)Math.Round(Math.Max(0, -seconds));
                break;
            case Handle.End:
                draft.Milliseconds = Snap(seconds * 1000, 100);
                break;
            case Handle.FadeIn:
                draft.FadeInMilliseconds = Snap(Math.Clamp(seconds - start, 0, LengthOf(draft) / 4) * 1000, 50);
                break;
            case Handle.FadeOut:
                draft.FadeMilliseconds = Snap(Math.Clamp(draft.Milliseconds / 1000.0 - seconds, 0, LengthOf(draft) * 3 / 4) * 1000, 50);
                break;
            case Handle.Strength:
                draft.Intensity = Snap((PlotBottom - (place.Y - LaneTop(drag.Lane))) / (PlotBottom - PlotTop) * 100, 5) / 100.0;
                break;
            case Handle.Ramp:
                draft.RampMilliseconds = Snap((seconds - start - FadeInOf(draft)) * 1000, 100);
                break;
            case Handle.Cycle:
                // The round that was taken hold of follows the pointer, past the clip's end too.
                var (from, rounds) = CycleOf(drag.Layer);
                var took = SecondsAt(place.X) - start - from;
                draft.MotionSpeed = Speed(rounds * PeriodOf(draft.Motion), took, 100, ScreenGlowLimits.MaxMotionSpeed);
                break;
            case Handle.Pace:
                draft.PatternSpeed = Speed(drag.FromSeconds, SecondsAt(place.X) - start, drag.Layer.PatternSpeed, ScreenGlowLimits.MaxPatternSpeed);
                break;
        }
        InvalidateVisual();
    }

    /// <summary>Lets go: writes what was dragged to the layer. A press on the loop mark switches it.</summary>
    internal void Release()
    {
        if (_drag is not { } drag)
        {
            return;
        }
        _drag = null;
        var (layer, draft) = (drag.Layer, drag.Draft);
        if (drag.Handle == Handle.Loop)
        {
            layer.Repeat = !layer.Repeat;
        }
        else if (drag.Moved)
        {
            switch (drag.Handle)
            {
                case Handle.Start: layer.LeadSeconds = draft.LeadSeconds; break;
                case Handle.End: layer.Milliseconds = draft.Milliseconds; break;
                case Handle.FadeIn: layer.FadeInMilliseconds = draft.FadeInMilliseconds; break;
                case Handle.FadeOut: layer.FadeMilliseconds = draft.FadeMilliseconds; break;
                case Handle.Strength: layer.Intensity = draft.Intensity; break;
                case Handle.Ramp: layer.RampMilliseconds = draft.RampMilliseconds; break;
                case Handle.Cycle: layer.MotionSpeed = draft.MotionSpeed; break;
                case Handle.Pace: layer.PatternSpeed = draft.PatternSpeed; break;
            }
        }
        _axis = AxisFor(_layers, _hasLead);
        InvalidateVisual();
        Edited?.Invoke();
    }

    private void CancelDrag()
    {
        if (_drag is not null)
        {
            _drag = null;
            InvalidateVisual();
        }
    }

    private static int Snap(double value, int step) => (int)Math.Round(value / step) * step;

    // Something that took "was" seconds at "speed" percent now takes "now": closer together is faster.
    private static int Speed(double was, double now, int speed, int most) => now <= 0 ? most : Snap(Math.Min(speed * was / now, most), 5);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Press(e.GetPosition(this)))
        {
            CaptureMouse();
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = e.GetPosition(this);
        if (_drag is not null)
        {
            DragTo(at);
            return;
        }
        Hover(at);
    }

    internal void Hover(Point at)
    {
        var over = HitTest(at);
        if (over != _hover)
        {
            _hover = over;
            Cursor = CursorFor(over.Handle);
            InvalidateVisual();
        }
    }

    private static Cursor CursorFor(Handle handle) => handle switch
    {
        Handle.None or Handle.Loop => Cursors.Hand,
        Handle.Strength => Cursors.SizeNS,
        _ => Cursors.SizeWE,
    };

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = (-1, Handle.None);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Release();
        ReleaseMouseCapture();
    }

    // Taken away mid-drag (another window came up): what was dragged is dropped.
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        CancelDrag();
    }

    // ---- Drawing ----

    protected override Size MeasureOverride(Size availableSize) => new(0, LanesBottom + Ruler);

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        if (width <= 0)
        {
            return;
        }
        var text = Themed("Theme.Text", Brushes.Gray);
        var muted = Themed("Theme.Muted", Brushes.Gray);
        var accent = Themed("Theme.Accent", Brushes.Orange);
        var card = Themed("Theme.Card", Brushes.Black);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, ActualHeight)); // the pointer counts everywhere

        var grid = new Pen(Faded(text, 0.1), 1);
        var ticks = Ticks().ToList();
        for (var lane = 0; lane < Lanes; lane++)
        {
            var box = new Rect(0, LaneTop(lane), width, LaneHeight(_layers[lane] is not null));
            dc.DrawRoundedRectangle(Faded(text, lane == _picked ? 0.1 : 0.05), null, box, 4, 4);
            if (LayerIn(lane) is not { } layer)
            {
                var words = Words(_offTexts[lane], muted, 11);
                dc.DrawText(words, new Point(8, box.Top + (box.Height - words.Height) / 2));
                continue;
            }
            foreach (var tick in ticks)
            {
                dc.DrawLine(grid, new Point(XOf(tick), box.Top), new Point(XOf(tick), box.Bottom));
            }
            DrawLane(dc, lane, layer, text, muted);
        }

        var bottom = LanesBottom;
        if (_axis.Before > 0)
        {
            dc.DrawLine(new Pen(text, 1) { DashStyle = DashStyles.Dash }, new Point(XOf(0), 0), new Point(XOf(0), bottom));
        }
        foreach (var tick in ticks)
        {
            var name = Words(tick == 0 && _hasLead ? "ready" : $"{tick.ToString("0.#", CultureInfo.CurrentCulture)} s", muted, 11);
            dc.DrawText(name, new Point(Math.Clamp(XOf(tick) - name.Width / 2, 0, Math.Max(0, width - name.Width)), bottom + 2));
        }
        if (Playhead >= 0)
        {
            var at = Math.Min(1, Playhead / Total) * width;
            dc.DrawLine(new Pen(text, 2), new Point(at, 0), new Point(at, bottom));
        }

        // On top of everything: what is under the pointer or being dragged, and its value.
        var (over, handle) = _drag is { } drag ? (drag.Lane, drag.Handle) : _hover;
        if (over >= 0 && handle != Handle.None && LayerIn(over) is { } shown && PlaceOf(over, handle) is { } place)
        {
            DrawHandle(dc, handle, place, accent, card, 5.5);
            var words = Words(Describe(handle, shown), text, 11);
            var bubble = new Size(words.Width + 12, words.Height + 4);
            // Beside the handle, so it covers no more of the curve than it must.
            var x = place.X + 12 + bubble.Width <= width ? place.X + 12 : Math.Max(0, place.X - 12 - bubble.Width);
            var y = Math.Clamp(place.Y - bubble.Height / 2, 0, Math.Max(0, bottom - bubble.Height));
            dc.DrawRoundedRectangle(card, new Pen(accent, 1), new Rect(new Point(x, y), bubble), 4, 4);
            dc.DrawText(words, new Point(x + 6, y + 2));
        }
    }

    private void DrawLane(DrawingContext dc, int lane, IScreenGlowChoice layer, Brush text, Brush muted)
    {
        var top = LaneTop(lane);
        var lead = LeadOf(layer);
        var (left, right) = (XOf(-lead), XOf(layer.Milliseconds / 1000.0));
        var colour = ColourOf(layer);
        var solid = new SolidColorBrush(colour);
        dc.PushClip(new RectangleGeometry(new Rect(0, top, ActualWidth, OnHeight)));
        dc.DrawRoundedRectangle(Faded(solid, 0.14), new Pen(Faded(solid, 0.6), 1), new Rect(left, top + 1, Math.Max(1, right - left), OnHeight - 2), 3, 3);

        var shape = new StreamGeometry();
        using (var draw = shape.Open())
        {
            draw.BeginFigure(new Point(left, top + PlotBottom), isFilled: true, isClosed: false);
            foreach (var (at, level) in Curve(layer, lead))
            {
                draw.LineTo(new Point(XOf(at - lead), top + YOf(level)), isStroked: true, isSmoothJoin: true);
            }
        }
        dc.DrawGeometry(Faded(solid, 0.6), new Pen(solid, 1.5), shape);

        var peak = top + YOf(layer.Intensity);
        dc.DrawLine(new Pen(Faded(text, 0.6), 1) { DashStyle = new DashStyle([3, 3], 0) }, new Point(left, peak), new Point(right, peak));

        if (ScreenGlowLimits.Moves(layer.Pattern))
        {
            // Marks closer together: the pattern moves faster.
            var step = 0.4 / (layer.PatternSpeed / 100.0) / Total * ActualWidth;
            step *= Math.Max(1, Math.Ceiling(5 / (0.2 / Total * ActualWidth))); // never too close to tell apart at full speed
            var pen = new Pen(Faded(text, 0.65), 1.2);
            var until = ScreenGlowLimits.CanRepeat(layer.Pattern) ? right - 18 : right - 4;
            for (var x = left + step; x < until; x += step)
            {
                dc.DrawLine(pen, new Point(x - 2, top + PlotBottom + 4), new Point(x + 1, top + PlotBottom + 7));
                dc.DrawLine(pen, new Point(x + 1, top + PlotBottom + 7), new Point(x - 2, top + PlotBottom + 10));
            }
        }
        if (PlaceOf(lane, Handle.Loop) is { } loop)
        {
            DrawLoop(dc, loop, layer.Repeat ? text : Faded(muted, 0.6), layer.Repeat);
        }
        dc.Pop();

        var card = Themed("Theme.Card", Brushes.Black);
        foreach (var handle in new[] { Handle.Start, Handle.End, Handle.Ramp, Handle.Cycle, Handle.FadeIn, Handle.FadeOut })
        {
            if (PlaceOf(lane, handle) is { } place)
            {
                DrawHandle(dc, handle, place, lane == _picked ? text : muted, card, lane == _picked ? 4 : 3);
            }
        }
    }

    // A round dot on the curve, a diamond on the line under it, a bar at the ends.
    private static void DrawHandle(DrawingContext dc, Handle handle, Point at, Brush fill, Brush outline, double size)
    {
        var pen = new Pen(outline, 1);
        switch (handle)
        {
            case Handle.Start or Handle.End:
                dc.DrawRoundedRectangle(fill, pen, new Rect(at.X - size / 2, at.Y - 9, size, 14), 2, 2);
                break;
            case Handle.Ramp or Handle.Cycle:
                dc.PushTransform(new RotateTransform(45, at.X, at.Y));
                dc.DrawRectangle(fill, pen, new Rect(at.X - size * 0.9, at.Y - size * 0.9, size * 1.8, size * 1.8));
                dc.Pop();
                break;
            case Handle.FadeIn or Handle.FadeOut or Handle.Strength:
                dc.DrawEllipse(fill, pen, at, size, size);
                break;
        }
    }

    // An arrow going round, or one stopping at a line when the pattern stays once it is built up.
    private static void DrawLoop(DrawingContext dc, Point at, Brush brush, bool repeats)
    {
        var pen = new Pen(brush, 1.4);
        if (!repeats)
        {
            dc.DrawLine(pen, new Point(at.X - 5, at.Y), new Point(at.X + 3, at.Y));
            dc.DrawLine(pen, new Point(at.X + 4, at.Y - 4), new Point(at.X + 4, at.Y + 4));
            return;
        }
        var ring = new StreamGeometry();
        using (var draw = ring.Open())
        {
            draw.BeginFigure(new Point(at.X + 4, at.Y), isFilled: false, isClosed: false);
            draw.ArcTo(new Point(at.X, at.Y - 4), new Size(4, 4), 0, isLargeArc: true, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
            draw.LineTo(new Point(at.X - 2, at.Y - 6), isStroked: false, isSmoothJoin: false);
            draw.LineTo(new Point(at.X + 1, at.Y - 4), isStroked: true, isSmoothJoin: false);
            draw.LineTo(new Point(at.X - 2, at.Y - 2), isStroked: true, isSmoothJoin: false);
        }
        dc.DrawGeometry(null, pen, ring);
    }

    internal static string Describe(Handle handle, IScreenGlowChoice layer)
    {
        static string Seconds(int milliseconds) => $"{(milliseconds / 1000.0).ToString("0.0#", CultureInfo.CurrentCulture)} s";
        return handle switch
        {
            Handle.Start => layer.LeadSeconds == 0 ? "Starts when ready" : $"Starts {layer.LeadSeconds} s early",
            Handle.End => $"Stays {Seconds(layer.Milliseconds)}",
            Handle.FadeIn => $"Fade in {Seconds(layer.FadeInMilliseconds)}",
            Handle.FadeOut => $"Fade out {Seconds(layer.FadeMilliseconds)}",
            Handle.Strength => $"Strength {(int)Math.Round(layer.Intensity * 100)}%",
            Handle.Ramp => $"Ramp time {Seconds(layer.RampMilliseconds)}",
            Handle.Cycle => $"Cycle speed {layer.MotionSpeed}%",
            Handle.Pace => $"Pattern speed {layer.PatternSpeed}%",
            Handle.Loop => layer.Repeat ? "Loops" : "Builds up once and stays",
            _ => "",
        };
    }

    private IEnumerable<double> Ticks()
    {
        var step = TickSteps.FirstOrDefault(s => s / Total * ActualWidth >= 44, TickSteps[^1]);
        for (var i = -(int)Math.Floor(_axis.Before / step); i * step <= _axis.After + 1e-9; i++)
        {
            yield return i * step;
        }
    }

    private Brush Themed(string key, Brush otherwise) => TryFindResource(key) as Brush ?? otherwise;

    private static Brush Faded(Brush brush, double opacity)
    {
        var faded = brush.Clone();
        faded.Opacity = opacity;
        return faded;
    }

    private static Color ColourOf(IScreenGlowChoice layer)
    {
        var colour = AlertColor.ParseOr(layer.GlowColor, AlertColor.DefaultGlow);
        return Color.FromRgb(colour.R, colour.G, colour.B);
    }

    private FormattedText Words(string words, Brush brush, double size) => new(
        words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
