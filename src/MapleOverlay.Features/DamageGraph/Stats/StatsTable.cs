using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>
/// A table as wide as its content needs and a little airier where there is room. Without room for all columns, some of
/// them give way to a line under each row, so nothing is cut off and nothing scrolls sideways.
/// </summary>
/// <param name="folding">The columns that give way.</param>
internal sealed class StatsTable(params int[] folding) : Panel
{
    private const double Between = 14, Above = 3, MostExtra = 34, NarrowestName = 60;

    private readonly List<(FrameworkElement[] Cells, FrameworkElement? Under, Border Rule)> _rows = [];
    private double[] _widths = [];

    /// <summary>Some columns have given way.</summary>
    public bool Folded { get; private set; }

    /// <param name="under">What stands under the row instead of the columns that gave way.</param>
    public void Add(FrameworkElement[] cells, FrameworkElement? under = null)
    {
        var rule = new Border { Height = 1 };
        rule.SetResourceReference(Border.BackgroundProperty, "Theme.Line");
        _rows.Add((cells, under, rule));
        foreach (var element in cells.Append(rule).Concat(under is null ? [] : [under]))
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
        _widths = [.. Enumerable.Range(0, count).Select(c => _rows.Where(r => c < r.Cells.Length).Max(r => r.Cells[c].DesiredSize.Width))];
        Folded = folding.Length > 0 && Total() > availableSize.Width;
        if (Folded)
        {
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
        }
        var total = Total();
        if (Folded)
        {
            _rows.ForEach(r => r.Under?.Measure(new Size(total, double.PositiveInfinity)));
        }
        return new Size(total, _rows.Sum(HeightOf));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = 0d;
        foreach (var row in _rows)
        {
            var (left, tall) = (0d, CellsHeight(row.Cells));
            for (var i = 0; i < row.Cells.Length; i++)
            {
                row.Cells[i].Arrange(_widths[i] > 0 ? new Rect(left, top + Above, _widths[i], tall) : default);
                left += _widths[i] > 0 ? _widths[i] + Between : 0;
            }
            row.Under?.Arrange(Folded ? new Rect(0, top + Above + tall, Total(), row.Under.DesiredSize.Height) : default);
            top += HeightOf(row);
            row.Rule.Arrange(new Rect(0, top - 1, Total(), 1));
        }
        return finalSize;
    }

    private double Total() => _widths.Sum() + (Between * Math.Max(0, _widths.Count(w => w > 0) - 1));

    private static double CellsHeight(FrameworkElement[] cells) => cells.Max(c => c.DesiredSize.Height);

    private double HeightOf((FrameworkElement[] Cells, FrameworkElement? Under, Border Rule) row) =>
        CellsHeight(row.Cells) + (2 * Above) + 1 + (Folded ? row.Under?.DesiredSize.Height ?? 0 : 0);
}
