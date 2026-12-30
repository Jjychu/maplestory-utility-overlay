using System.Windows;
using System.Windows.Input;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>The stats panel in a window of its own, so that the graph has all of its window.</summary>
internal sealed class StatsWindow : Window
{
    public StatsWindow(StatsPanel panel)
    {
        Title = "Stats";
        (Width, Height, MinWidth, MinHeight) = (960, 820, 420, 320);
        ShowInTaskbar = false;
        Content = panel;
        PreviewMouseDown += (_, e) => panel.Card.Pressed(e);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && panel.Card.About is not null)
            {
                panel.CloseSettings();
                e.Handled = true;
            }
        };
    }
}
