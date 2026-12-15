using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>The screen border flash: colour coming in from all four edges, like the game's own skip effect.</summary>
internal static class ScreenBorder
{
    /// <summary>How far the colour reaches in, as a share of the screen's height (top and bottom) or width (sides).</summary>
    public const double TopShare = 0.18;
    public const double SideShare = 0.13;

    /// <summary>A wash over the whole edge is redrawn every frame of the fade, so it is drawn no more often than this.</summary>
    public const int FrameRate = 30;

    public static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(60);

    /// <summary>The look at full strength, without its fade. The four washes overlap, so the corners are strongest.</summary>
    public static Grid Build(AlertColor color)
    {
        var full = Color.FromRgb(color.R, color.G, color.B);
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TopShare, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - 2 * TopShare, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TopShare, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideShare, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - 2 * SideShare, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideShare, GridUnitType.Star) });
        Add(row: 0, column: 0, rows: 1, columns: 3, from: new Point(0, 0), to: new Point(0, 1));
        Add(row: 2, column: 0, rows: 1, columns: 3, from: new Point(0, 1), to: new Point(0, 0));
        Add(row: 0, column: 0, rows: 3, columns: 1, from: new Point(0, 0), to: new Point(1, 0));
        Add(row: 0, column: 2, rows: 3, columns: 1, from: new Point(1, 0), to: new Point(0, 0));
        return root;

        void Add(int row, int column, int rows, int columns, Point from, Point to)
        {
            var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
            brush.GradientStops.Add(new GradientStop(full, 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(70, color.R, color.G, color.B), 0.4));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            var wash = new Rectangle { Fill = brush };
            Grid.SetRow(wash, row);
            Grid.SetColumn(wash, column);
            Grid.SetRowSpan(wash, rows);
            Grid.SetColumnSpan(wash, columns);
            root.Children.Add(wash);
        }
    }

    /// <summary>In almost at once, a short hold, then out for the rest of <paramref name="length"/>.</summary>
    public static DoubleAnimationUsingKeyFrames Animation(double intensity, TimeSpan length)
    {
        var fadeIn = TimeSpan.FromTicks(Math.Min(FadeIn.Ticks, length.Ticks / 4));
        var animation = new DoubleAnimationUsingKeyFrames { Duration = length };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(intensity, KeyTime.FromTimeSpan(fadeIn)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(intensity, KeyTime.FromTimeSpan(length * 0.3)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(length)));
        Timeline.SetDesiredFrameRate(animation, FrameRate);
        return animation;
    }
}
