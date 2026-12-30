using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>The "REC" label over the game while a fight is recorded. It doesn't blink, which would cost CPU all through the fight.</summary>
internal sealed class RecordingLabel : Border
{
    public const double LabelWidth = 56, LabelHeight = 22;

    public RecordingLabel()
    {
        (Width, Height, IsHitTestVisible, Visibility) = (LabelWidth, LabelHeight, false, Visibility.Collapsed);
        AutomationProperties.SetName(this, "Recording");
        Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
        CornerRadius = new CornerRadius(LabelHeight / 2);
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x45)), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = "REC", Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 1) },
            },
        };
    }

    public void Show(bool on) => Visibility = on ? Visibility.Visible : Visibility.Collapsed;
}
