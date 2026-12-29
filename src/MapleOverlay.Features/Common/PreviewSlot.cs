using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Holds a glow preview at the end of a settings column, as the last child of a <see cref="DockPanel"/> whose rows are
/// docked to the top: the sample icon's left edge lines up with the column's heading, and it sits in the middle of
/// whatever height is left below the rows.
/// </summary>
public sealed class PreviewSlot : Decorator
{
    /// <summary>
    /// The preview is 120x90 with its 40px icon in the middle. The sides pull the ring round the icon to the column's
    /// edge; top and bottom take back the empty rim, leaning down by half the space above the buttons below.
    /// </summary>
    private static readonly Thickness Trim = new(-36, -5, 0, -15);

    public PreviewSlot()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        Margin = Trim;
    }
}
