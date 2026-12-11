using System.Windows.Controls;

namespace MapleOverlay.Features.Fatal;

/// <summary>The Fatal overlay widget. Its DataContext is a <see cref="FatalWidgetViewModel"/>.</summary>
public partial class FatalWidget : UserControl
{
    public FatalWidget()
    {
        InitializeComponent();
    }
}
