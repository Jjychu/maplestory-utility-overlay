using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MapleOverlay.Core.Alerts;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FlowDirection = System.Windows.FlowDirection;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// When each layer of a screen glow is up, as a row of flat blocks each: the darker a block, the stronger the glow then.
/// The strengths come from the same curve the glow itself is drawn with. Clicking a row picks its layer.
/// While the glow is showing (a Test, say), a line runs along the rows in real time.
/// </summary>
internal sealed class ScreenGlowTimeline : FrameworkElement
{
    internal const double Row = 16;
    private const double Bar = 10; // drawn in the middle of its row
    private const int Rows = 3;
    internal const double Gap = 2;
    private const double Caption = 14;
    private const int Shades = 5;
    private const int MostBlocks = 64;
    private const double ShortestBlock = 0.25;

    /// <summary>Where the running line is, in seconds from the left edge; below 0 there is none.</summary>
    internal static readonly DependencyProperty PlayheadProperty = DependencyProperty.Register(
        nameof(Playhead), typeof(double), typeof(ScreenGlowTimeline), new FrameworkPropertyMetadata(-1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private IReadOnlyList<IScreenGlowChoice?> _layers = [null, null, null];
    private bool _hasLead;

    public ScreenGlowTimeline()
    {
        Cursor = System.Windows.Input.Cursors.Hand;
    }

    /// <summary>A row was clicked: 0 and 1 for the layers, 2 for the plain glow.</summary>
    public event Action<int>? Picked;

    public void Show(IReadOnlyList<IScreenGlowChoice?> layers, bool hasLead)
    {
        (_layers, _hasLead) = (layers, hasLead);
        InvalidateVisual();
    }

    internal double Playhead => (double)GetValue(PlayheadProperty);

    /// <summary>Seconds before "ready", and after it, that the rows span.</summary>
    internal (double Before, double After) Span => (
        _hasLead ? _layers.Max(l => l?.LeadSeconds ?? 0) : 0,
        _layers.Max(l => (l?.Milliseconds ?? 0) / 1000.0));

    /// <summary>Runs the line to the end, starting at a layer that begins <paramref name="leadSeconds"/> before "ready".</summary>
    public void Play(double leadSeconds)
    {
        var (before, after) = Span;
        var from = Math.Max(0, before - leadSeconds);
        var to = before + after;
        if (to <= from)
        {
            return;
        }
        var run = new DoubleAnimation(from, to, TimeSpan.FromSeconds(to - from)) { FillBehavior = FillBehavior.Stop };
        Timeline.SetDesiredFrameRate(run, 30);
        BeginAnimation(PlayheadProperty, run);
    }

    /// <summary>The strength of each block of one layer, from its start: 0 to 1, in steps of a fifth.</summary>
    internal static double[] Blocks(IScreenGlowChoice layer, double leadSeconds, double blockSeconds)
    {
        var length = TimeSpan.FromSeconds(leadSeconds) + TimeSpan.FromMilliseconds(layer.Milliseconds);
        var look = ScreenGlowLimits.LookOf(layer);
        var curve = ScreenBorder.Animation(layer.Intensity, length, look, new Random(1));
        var frames = curve.KeyFrames.Cast<DoubleKeyFrame>().Select(k => (At: k.KeyTime.TimeSpan.TotalSeconds, k.Value)).ToList();
        var blocks = new double[Math.Max(1, (int)Math.Round(length.TotalSeconds / blockSeconds))];
        for (var i = 0; i < blocks.Length; i++)
        {
            var t = (i + 0.5) * length.TotalSeconds / blocks.Length;
            var next = frames.FindIndex(f => f.At >= t);
            var value = next <= 0 ? frames[^1].Value
                : frames[next - 1].Value + (frames[next].Value - frames[next - 1].Value) * (t - frames[next - 1].At) / Math.Max(1e-9, frames[next].At - frames[next - 1].At);
            blocks[i] = Math.Ceiling(Math.Clamp(value, 0, 1) * Shades - 1e-9) / Shades;
        }
        return blocks;
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, Rows * (Row + Gap) - Gap + Caption);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Picked?.Invoke(Math.Clamp((int)((e.GetPosition(this).Y + Gap / 2) / (Row + Gap)), 0, Rows - 1));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        if (width <= 0)
        {
            return;
        }
        var text = TryFindResource("Theme.Text") as Brush ?? Brushes.Gray;
        var muted = TryFindResource("Theme.Muted") as Brush ?? Brushes.Gray;
        var track = text.Clone();
        track.Opacity = 0.07;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); // clickable all over

        var layers = _layers;
        var (before, after) = Span;
        var total = before + after;
        var block = Math.Max(ShortestBlock, total / MostBlocks);
        for (var row = 0; row < Rows; row++)
        {
            var y = row * (Row + Gap);
            dc.DrawRectangle(track, null, new Rect(0, y + (Row - Bar) / 2, width, Bar));
            if (layers[row] is not { } layer || total <= 0)
            {
                continue;
            }
            var lead = _hasLead ? layer.LeadSeconds : 0;
            var blocks = Blocks(layer, lead, block);
            var x = (before - lead) / total * width;
            var step = (lead + layer.Milliseconds / 1000.0) / total * width / blocks.Length;
            var colour = ColourOf(layer);
            for (var i = 0; i < blocks.Length; i++)
            {
                if (blocks[i] > 0)
                {
                    var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(blocks[i] * 255), colour.R, colour.G, colour.B));
                    dc.DrawRectangle(brush, null, new Rect(x + i * step, y + (Row - Bar) / 2, Math.Max(1, step - 1), Bar));
                }
            }
        }

        var bottom = Rows * (Row + Gap) - Gap;
        var ready = (total > 0 ? before / total * width : 0);
        if (before > 0)
        {
            dc.DrawLine(new Pen(text, 1) { DashStyle = DashStyles.Dash }, new Point(ready, 0), new Point(ready, bottom));
            dc.DrawText(Words($"{before} s before", muted, 11), new Point(0, bottom));
        }
        if (Playhead >= 0 && total > 0)
        {
            var at = Math.Min(1, Playhead / total) * width;
            dc.DrawLine(new Pen(text, 2), new Point(at, 0), new Point(at, bottom));
        }
        var end = Words($"{after.ToString("0.#", CultureInfo.CurrentCulture)} s", muted, 11);
        dc.DrawText(end, new Point(ActualWidth - end.Width, bottom));
        if (_hasLead)
        {
            var name = Words("ready", muted, 11);
            var x = Math.Clamp(ready - name.Width / 2, 0, ActualWidth - name.Width - end.Width - 8);
            if (before == 0 || x > 64)
            {
                dc.DrawText(name, new Point(x, bottom));
            }
        }
    }

    private static Color ColourOf(IScreenGlowChoice layer)
    {
        var colour = AlertColor.ParseOr(layer.GlowColor, AlertColor.DefaultGlow);
        return Color.FromRgb(colour.R, colour.G, colour.B);
    }

    private FormattedText Words(string words, Brush brush, double size) => new(
        words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
