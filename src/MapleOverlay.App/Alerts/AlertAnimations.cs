using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Looping glow animations (the pulses, the orbit comets, the rain) never end by themselves, and WPF keeps ticking an
/// animation clock until it is removed from what it animates: closing the window it was in does not remove it. Each
/// closed glow therefore left its clocks running, and the UI thread kept ticking all of them while nothing showed.
/// </summary>
internal static class AlertAnimations
{
    /// <summary>The most often a looping glow animation is redrawn: the glow is a soft wash, so 30 a second looks the same as 60 and costs half.</summary>
    public const int FrameRate = 30;

    /// <summary>Removes every animation from <paramref name="root"/> and everything under it, so their clocks stop.</summary>
    public static void Stop(DependencyObject? root)
    {
        if (root is null)
        {
            return;
        }
        if (root is UIElement element)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.BeginAnimation(Canvas.LeftProperty, null);
            element.BeginAnimation(Canvas.TopProperty, null);
            StopTransform(element.RenderTransform);
        }
        if (root is SketchElement sketch)
        {
            sketch.BeginAnimation(SketchElement.TimeProperty, null);
        }
        if (root is Shape shape)
        {
            shape.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            Stop(child as DependencyObject);
        }
    }

    private static void StopTransform(Transform? transform)
    {
        switch (transform)
        {
            case ScaleTransform scale:
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                break;
            case TranslateTransform move:
                move.BeginAnimation(TranslateTransform.XProperty, null);
                move.BeginAnimation(TranslateTransform.YProperty, null);
                break;
            case RotateTransform turn:
                turn.BeginAnimation(RotateTransform.AngleProperty, null);
                break;
            case TransformGroup group:
                foreach (var each in group.Children)
                {
                    StopTransform(each);
                }
                break;
        }
    }

    /// <summary>True when <paramref name="root"/> or anything under it still has an animation (for tests).</summary>
    internal static bool AnyAnimated(DependencyObject? root)
    {
        if (root is null)
        {
            return false;
        }
        if (root is IAnimatable { HasAnimatedProperties: true })
        {
            return true;
        }
        if (root is UIElement { RenderTransform: { } transform } && TransformAnimated(transform))
        {
            return true;
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (AnyAnimated(child as DependencyObject))
            {
                return true;
            }
        }
        return false;
    }

    private static bool TransformAnimated(Transform transform) =>
        transform is TransformGroup group ? group.Children.Any(TransformAnimated) : transform.HasAnimatedProperties;
}
