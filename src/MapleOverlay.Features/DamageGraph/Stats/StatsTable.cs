using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>
/// A table as wide as its content needs and a little airier where there is room; stretched, its names take the rest. Without
/// room for all columns, some of them give way to a line under each row, so nothing is cut off and nothing scrolls sideways.
/// </summary>
/// <param name="folding">The columns that give way.</param>
internal sealed class StatsTable(params int[] folding) : Panel
{
    private const double Above = 3, MostExtra = 34, BeforeNote = 5;

    private readonly List<Row> _rows = [];
    private double[] _widths = [];

    private sealed record Row(FrameworkElement[] Cells, FrameworkElement? Under, FrameworkElement? Note, FrameworkElement? Below, bool IsHead, Border Rule);

    /// <summary>Some columns have given way.</summary>
    public bool Folded { get; private set; }

    /// <summary>The room between two columns.</summary>
    public double Between { get; init; } = 14;

    /// <summary>The names are never cut off shorter than this.</summary>
    public double NarrowestName { get; init; } = 60;

    /// <summary>The heads go too when columns give way: what is left needs none.</summary>
    public bool FoldsHeads { get; init; }

    public void AddHeads(params string[] heads) => Add(StatsParts.Heads(heads), isHead: true);

    /// <param name="under">What stands under the row instead of the columns that gave way.</param>
    /// <param name="note">Something short about the row: after its name, or after <paramref name="under"/> while that is there.</param>
    /// <param name="below">What the row can open to, as wide as the table.</param>
    public void Add(FrameworkElement[] cells, FrameworkElement? under = null, FrameworkElement? note = null, FrameworkElement? below = null, bool isHead = false)
    {
        var rule = new Border { Height = 1 };
        rule.SetResourceReference(Border.BackgroundProperty, "Theme.Line");
        _rows.Add(new Row(cells, under, note, below, isHead, rule));
        foreach (var element in cells.Append(rule).Concat(new[] { under, note, below }.OfType<FrameworkElement>()))
        {
            Children.Add(element);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_rows.Count == 0)
        {
            return default;
        }
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
        var count = _rows.Max(r => r.Cells.Length);
        _widths = [.. Enumerable.Range(0, count).Select(c => _rows.Where(r => c < r.Cells.Length).Max(r => r.Cells[c].DesiredSize.Width + (c == 0 ? NoteWidth(r) : 0)))];
        Folded = folding.Length > 0 && Total() > availableSize.Width;
        if (Folded)
        {
            _widths[0] = _rows.Max(r => r.Cells[0].DesiredSize.Width); // the notes are in the line under it
            foreach (var column in folding)
            {
                _widths[column] = 0;
            }
        }
        var spare = availableSize.Width - Total();
        if (spare < 0)
        {
            _widths[0] = Math.Max(NarrowestName, _widths[0] + spare);
            _rows.ForEach(r => r.Cells[0].Measure(new Size(_widths[0], double.PositiveInfinity)));
        }
        else
        {
            var extra = Math.Min(MostExtra, spare / _widths.Count(w => w > 0));
            _widths = [.. _widths.Select(w => w > 0 ? w + extra : 0)];
            if (HorizontalAlignment == HorizontalAlignment.Stretch && !double.IsInfinity(availableSize.Width))
            {
                _widths[0] += Math.Max(0, availableSize.Width - Total());
            }
        }
        var total = Total();
        foreach (var row in _rows)
        {
            row.Below?.Measure(new Size(total, double.PositiveInfinity));
            if (Folded)
            {
                row.Under?.Measure(new Size(total, double.PositiveInfinity));
            }
        }
        return new Size(total, _rows.Sum(HeightOf));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = 0d;
        foreach (var row in _rows)
        {
            var (left, tall, there) = (0d, CellsHeight(row.Cells), !IsGone(row));
            for (var i = 0; i < row.Cells.Length; i++)
            {
                row.Cells[i].Arrange(there && _widths[i] > 0 ? new Rect(left, top + Above, i == 0 && !Folded ? _widths[i] - NoteWidth(row) : _widths[i], tall) : default);
                left += _widths[i] > 0 ? _widths[i] + Between : 0;
            }
            var under = row.Under?.DesiredSize ?? default;
            row.Under?.Arrange(Folded ? new Rect(0, top + Above + tall, Total(), under.Height) : default);
            if (row.Note is { DesiredSize: var note })
            {
                row.Note.Arrange(!Folded ? new Rect(row.Cells[0].DesiredSize.Width + BeforeNote, top + Above, note.Width, tall)
                    : IsNoteBeside(row) ? new Rect(under.Width + BeforeNote, top + Above + tall, note.Width, under.Height - row.Under!.Margin.Bottom)
                    : new Rect(row.Under?.Margin.Left ?? 0, top + Above + tall + under.Height, note.Width, note.Height));
            }
            top += HeightOf(row);
            row.Below?.Arrange(new Rect(0, top - 1 - row.Below.DesiredSize.Height, Total(), row.Below.DesiredSize.Height));
            row.Rule.Arrange(new Rect(0, top - 1, Total(), 1));
        }
        return finalSize;
    }

    private static double NoteWidth(Row row) => row.Note is { } note ? note.DesiredSize.Width + BeforeNote : 0;

    private bool IsNoteBeside(Row row) => (row.Under?.DesiredSize.Width ?? 0) + NoteWidth(row) <= Total();

    private bool IsGone(Row row) => row.IsHead && Folded && FoldsHeads;

    private double Total() => _widths.Sum() + (Between * Math.Max(0, _widths.Count(w => w > 0) - 1));

    private static double CellsHeight(FrameworkElement[] cells) => cells.Max(c => c.DesiredSize.Height);

    private double HeightOf(Row row) => IsGone(row) ? 1
        : CellsHeight(row.Cells) + (2 * Above) + 1 + (row.Below?.DesiredSize.Height ?? 0)
            + (Folded ? (row.Under?.DesiredSize.Height ?? 0) + (row.Note is { } note && !IsNoteBeside(row) ? note.DesiredSize.Height : 0) : 0);
}
