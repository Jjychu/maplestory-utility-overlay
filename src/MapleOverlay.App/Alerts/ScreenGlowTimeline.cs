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
/// When each layer of a screen glow is up, as two rows of flat blocks: the darker a block, the stronger the glow then.
/// The strengths come from the same curve the glow itself is drawn with. Clicking a row picks its layer.
/// </summary>
internal sealed class ScreenGlowTimeline : FrameworkElement
{
    private const double Names = 56;
    private const double Row = 22;
    private const double Gap = 6;
    private const double Caption = 16;
    private const int Shades = 5;
    private const int MostBlocks = 64;
    private const double ShortestBlock = 0.25;

    private IScreenGlowChoice? _frame;
    private IScreenGlowChoice? _effect;
    private bool _hasLead;
    private bool _frames;

    public ScreenGlowTimeline()
    {
        Cursor = System.Windows.Input.Cursors.Hand;
    }

    /// <summary>A row was clicked: true for the frame's.</summary>
    public event Action<bool>? Picked;

    public void Show(IScreenGlowChoice? frame, IScreenGlowChoice? effect, bool hasLead, bool frames)
    {
        (_frame, _effect, _hasLead, _frames) = (frame, effect, hasLead, frames);
        InvalidateVisual();
    }

    /// <summary>The strength of each block of one layer, from its start: 0 to 1, in steps of a fifth.</summary>
    internal static double[] Blocks(IScreenGlowChoice layer, int leadSeconds, double blockSeconds)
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

    protected override Size MeasureOverride(Size availableSize) => new(0, 2 * Row + Gap + Caption);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Picked?.Invoke(e.GetPosition(this).Y < Row + Gap / 2);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth - Names;
        if (width <= 0)
        {
            return;
        }
        var text = TryFindResource("Theme.Text") as Brush ?? Brushes.Gray;
        var muted = TryFindResource("Theme.Muted") as Brush ?? Brushes.Gray;
        var track = text.Clone();
        track.Opacity = 0.07;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); // clickable all over

        var layers = new[] { _frame, _effect };
        var before = _hasLead ? layers.Max(l => l?.LeadSeconds ?? 0) : 0;
        var after = layers.Max(l => (l?.Milliseconds ?? 0) / 1000.0);
        var total = before + after;
        var block = Math.Max(ShortestBlock, total / MostBlocks);
        for (var row = 0; row < 2; row++)
        {
            var y = row * (Row + Gap);
            var picked = (row == 0) == _frames;
            dc.DrawText(Words(row == 0 ? "Frame" : "Effect", picked ? text : muted, 12), new Point(0, y + 3));
            dc.DrawRectangle(track, null, new Rect(Names, y, width, Row));
            if (layers[row] is not { } layer || total <= 0)
            {
                continue;
            }
            var lead = _hasLead ? layer.LeadSeconds : 0;
            var blocks = Blocks(layer, lead, block);
            var x = Names + (before - lead) / total * width;
            var step = (lead + layer.Milliseconds / 1000.0) / total * width / blocks.Length;
            var colour = ColourOf(layer);
            for (var i = 0; i < blocks.Length; i++)
            {
                if (blocks[i] > 0)
                {
                    var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(blocks[i] * 255), colour.R, colour.G, colour.B));
                    dc.DrawRectangle(brush, null, new Rect(x + i * step, y, Math.Max(1, step - 1), Row));
                }
            }
        }

        var bottom = 2 * Row + Gap;
        var ready = Names + (total > 0 ? before / total * width : 0);
        if (before > 0)
        {
            dc.DrawLine(new Pen(text, 1) { DashStyle = DashStyles.Dash }, new Point(ready, 0), new Point(ready, bottom));
            dc.DrawText(Words($"{before} s before", muted, 11), new Point(Names, bottom));
        }
        var end = Words($"{after.ToString("0.#", CultureInfo.CurrentCulture)} s", muted, 11);
        dc.DrawText(end, new Point(ActualWidth - end.Width, bottom));
        if (_hasLead)
        {
            var name = Words("ready", muted, 11);
            var x = Math.Clamp(ready - name.Width / 2, Names, ActualWidth - name.Width - end.Width - 8);
            if (before == 0 || x > Names + 64)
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
