using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The table under the graph: each burst, the rest and the whole fight.</summary>
internal sealed class FightTableView : Grid
{
    private static readonly string[] Heads = ["", "Time", "Damage", "Share of the fight", "While bound", "Boss HP lost", "Damage not read"];

    public FightTableView()
    {
        for (var i = 0; i < Heads.Length; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(i == 0 ? 1.4 : 1, GridUnitType.Star) });
        }
    }

    public void Show(FightGraph graph, GraphColors colors)
    {
        Children.Clear();
        RowDefinitions.Clear();
        AddRow([.. Heads], null, head: true, strong: false);
        foreach (var row in graph.Rows)
        {
            AddRow(
                [
                    row.Kind switch { RowKind.Burst => GraphText.WithOrigin(GraphText.Name(row.Burst), graph.Origins.Contains(row.Time!.Value)) + (graph.UnseenEnds.Contains(row.Time.Value) ? $" ({GraphText.EndNotSeen})" : ""), RowKind.Rest => "The rest", _ => "Whole fight" },
                    row.Time is { } time ? $"{GraphText.Time(graph.Clock(time.From))} – {GraphText.Time(graph.Clock(time.To))}" : "",
                    GraphText.Of(row.Damage, GraphText.Damage),
                    GraphText.Of(row.Share, s => GraphText.Percent(s * 100)),
                    row.Bound is { Value: 0, Certainty: Certainty.Exact } ? "–" : GraphText.Of(row.Bound, GraphText.Damage),
                    GraphText.Of(row.HpLost, GraphText.Percent),
                    row.NotRead > 0 ? GraphText.Time(row.NotRead) : "",
                ],
                row.Kind == RowKind.Burst ? colors.Brush(graph.KeyOf(row.Burst!.Value, row.Time!.Value)) : null, head: false, strong: row.Kind == RowKind.Whole);
        }
    }

    private void AddRow(string[] cells, Brush? mark, bool head, bool strong)
    {
        var row = RowDefinitions.Count;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var rule = new Border { BorderThickness = new Thickness(0, 0, 0, 1) };
        rule.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        SetRow(rule, row);
        SetColumnSpan(rule, Heads.Length);
        Children.Add(rule);
        for (var i = 0; i < cells.Length; i++)
        {
            var text = new TextBlock
            {
                Text = cells[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(i == 0 ? 22 : 8, 4, 8, 4),
                TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, head || i == 6 ? "Theme.Muted" : "Theme.Text");
            Put(text, row, i);
        }
        if (mark is not null)
        {
            Put(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = mark, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) }, row, 0);
        }
    }

    private void Put(FrameworkElement element, int row, int column)
    {
        SetRow(element, row);
        SetColumn(element, column);
        Children.Add(element);
    }
}
