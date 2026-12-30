using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>
/// How often each skill was used in each burst, a column for each. Where they don't all fit beside each other they go on in
/// another block below, the mini bursts in blocks of their own, so that nothing has to be scrolled sideways.
/// </summary>
/// <param name="names">Makes the skills' names, for each block anew.</param>
internal sealed class BurstBlocks(IReadOnlyList<BurstBlocks.Column> columns, Func<IReadOnlyList<FrameworkElement>> names, Brush color) : StackPanel
{
    private const double Narrowest = 27, WidestCell = 56, Line = 24, AfterName = 8;

    private double _nameWidth, _cell;
    private int _fit;

    /// <summary>A burst.</summary>
    /// <param name="Apart">It doesn't share a block with the others, unless there is just one.</param>
    /// <param name="Uses">Of each skill.</param>
    internal sealed record Column(string Head, string Tip, Brush Color, bool Apart, IReadOnlyList<int> Uses);

    /// <summary>Which columns stand beside each other.</summary>
    internal static IReadOnlyList<IReadOnlyList<Column>> Split(IReadOnlyList<Column> columns, int fit) => columns.Count <= fit ? [columns]
        : [.. columns.GroupBy(c => c.Apart).OrderBy(g => g.Key).SelectMany(g => g.Chunk(Math.Max(1, fit)))];

    // How many fit is known only now.
    protected override Size MeasureOverride(Size constraint)
    {
        if (_nameWidth <= 0)
        {
            foreach (var name in names())
            {
                Children.Add(name);
                name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                _nameWidth = Math.Max(_nameWidth, name.DesiredSize.Width);
            }
            _nameWidth += AfterName;
        }
        var room = double.IsInfinity(constraint.Width) ? _nameWidth + (columns.Count * WidestCell) : constraint.Width;
        var fit = Math.Max(1, (int)((room - _nameWidth) / Narrowest));
        var blocks = Split(columns, fit);
        var cell = Math.Clamp(Math.Floor((room - _nameWidth) / blocks.Max(b => b.Count)), Narrowest, WidestCell);
        if (fit != _fit || cell != _cell)
        {
            (_fit, _cell) = (fit, cell);
            Children.Clear();
            foreach (var block in blocks)
            {
                Children.Add(Block(block));
            }
        }
        return base.MeasureOverride(constraint);
    }

    private Grid Block(IReadOnlyList<Column> shown)
    {
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, Children.Count > 0 ? 10 : 0, 0, 0) };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(_nameWidth) });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var skills = names();
        for (var row = 0; row < skills.Count; row++)
        {
            grid.RowDefinitions.Add(new() { Height = new GridLength(Line) });
            Put(skills[row], row + 1, 0);
        }
        foreach (var column in shown)
        {
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(_cell) });
            var at = grid.ColumnDefinitions.Count - 1;
            var head = Strong(column.Head, 12);
            (head.Foreground, head.ToolTip, head.HorizontalAlignment, head.Margin) = (column.Color, column.Tip, HorizontalAlignment.Center, new Thickness(0, 0, 0, 4));
            AutomationProperties.SetName(head, column.Tip);
            Put(head, 0, at);
            for (var row = 0; row < skills.Count; row++)
            {
                var uses = column.Uses[row];
                var number = Text(uses > 0 ? $"{uses}" : StatsText.Unknown, uses > 0 ? "Theme.Text" : "Theme.Muted");
                number.HorizontalAlignment = HorizontalAlignment.Center;
                Put(new Border { Background = Shade(uses, columns.Max(c => c.Uses[row])), Child = number, Margin = new Thickness(0, 0, 0, 1) }, row + 1, at);
            }
        }
        return grid;

        void Put(UIElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
    }

    // Against the most of the same skill: one that can be used often doesn't make the others pale.
    private Brush? Shade(int uses, int most)
    {
        if (uses == 0)
        {
            return null;
        }
        var shade = color.Clone();
        shade.Opacity = 0.08 + (0.47 * uses / most);
        shade.Freeze();
        return shade;
    }
}
