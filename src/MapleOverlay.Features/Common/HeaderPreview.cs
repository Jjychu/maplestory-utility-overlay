using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MapleOverlay.Features.Common;

/// <summary>
/// The glow preview in an editor's header: laid over the card, it takes the height from the top of the
/// <see cref="Header"/> row (icon, name, Test) to the line under the <see cref="Rail"/> of tabs, and lines the sample
/// icon up with the right column below ("Timing and trigger"). It moves left only as far as it must to stay off the
/// header's buttons. Each child is a 120x90 preview, shrunk to that height (as a picture: its layout stays 120x90),
/// so nothing is drawn outside it. It takes no room of its own and no clicks.
/// </summary>
public sealed class HeaderPreview : Panel
{
    /// <summary>The space between the two columns of rows below.</summary>
    internal const double ColumnGap = 16;

    // In a 120x90 preview: the ring round the icon starts here, and the glow's visible part ends there.
    private const double RingLeft = 36, GlowRight = 90, PreviewWidth = 120, PreviewHeight = 90;

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header), typeof(FrameworkElement), typeof(HeaderPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty RailProperty = DependencyProperty.Register(
        nameof(Rail), typeof(FrameworkElement), typeof(HeaderPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsArrange));

    private Rect _placed;

    public HeaderPreview()
    {
        IsHitTestVisible = false;
        // What it is placed by can move without changing its own size.
        LayoutUpdated += (_, _) =>
        {
            if (Place(RenderSize) != _placed)
            {
                InvalidateArrange();
            }
        };
    }

    public FrameworkElement? Header
    {
        get => (FrameworkElement?)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public FrameworkElement? Rail
    {
        get => (FrameworkElement?)GetValue(RailProperty);
        set => SetValue(RailProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(PreviewWidth, PreviewHeight));
        }
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _placed = Place(finalSize);
        foreach (UIElement child in InternalChildren)
        {
            // A transform, not a smaller layout slot: measuring here again would keep the layout from ever settling.
            child.RenderTransform = new ScaleTransform(_placed.Height / PreviewHeight, _placed.Height / PreviewHeight);
            child.Arrange(new Rect(_placed.X, _placed.Y, PreviewWidth, PreviewHeight));
        }
        return finalSize;
    }

    /// <summary>Where the preview goes in a card of this size.</summary>
    private Rect Place(Size size)
    {
        if (Header is not { IsVisible: true } header || Rail is not { IsVisible: true } rail
            || !header.IsDescendantOf(Parent) || !rail.IsDescendantOf(Parent))
        {
            return default;
        }
        var top = header.TranslatePoint(default, this).Y;
        var bottom = rail.TranslatePoint(new Point(0, rail.ActualHeight), this).Y - 1; // the line under the tabs
        var height = Math.Max(0, bottom - top);
        var scale = height / PreviewHeight;
        var buttons = size.Width;
        if (header is Panel row)
        {
            foreach (var child in row.Children.OfType<FrameworkElement>())
            {
                if (child.IsVisible && DockPanel.GetDock(child) == Dock.Right)
                {
                    buttons = Math.Min(buttons, child.TranslatePoint(default, this).X);
                }
            }
        }
        var column = ((size.Width - ColumnGap) / 2) + ColumnGap;
        var left = Math.Min(column - (RingLeft * scale), buttons - 4 - (GlowRight * scale));
        return new Rect(Math.Max(0, left), top, PreviewWidth * scale, height);
    }
}
