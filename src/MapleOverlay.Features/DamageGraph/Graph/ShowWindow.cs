using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>"Show and colours" in a window of its own, so that nothing covers the chart. Its colour cards open in it.</summary>
internal sealed class ShowWindow : Window
{
    public ShowWindow(ShowPanel panel)
    {
        Title = "Show and colours";
        Width = 360;
        Height = 620;
        MinWidth = 330;
        MinHeight = 260;
        ShowInTaskbar = false;
        Content = new Grid { Children = { panel, Card } };
        PreviewMouseDown += (_, e) => Card.Pressed(e);
        SizeChanged += (_, _) => Card.Place();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Card.About is not null)
            {
                Card.Close();
                e.Handled = true;
            }
        };
    }

    public FloatingCard Card { get; } = new();
}
