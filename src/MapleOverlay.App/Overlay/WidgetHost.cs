using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Frames one module's widget on the overlay. In edit-layout mode it shows the module's name and an outline
/// and can be dragged; a module without a widget gets a placeholder that only shows in edit-layout mode.
/// </summary>
internal sealed class WidgetHost : Border
{
    private static readonly Brush EditOutline = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00)));
    private static readonly Brush LabelBackground = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x20, 0x20, 0x20)));

    private readonly TextBlock _label;
    private readonly ContentControl _content;

    public WidgetHost(string moduleId, string displayName, UIElement? widget)
    {
        ModuleId = moduleId;
        HasWidget = widget is not null;
        _label = new TextBlock
        {
            Text = HasWidget ? displayName : $"{displayName} (no widget)",
            Foreground = Brushes.White,
            Background = LabelBackground,
            Padding = new Thickness(4, 1, 4, 1),
            Visibility = Visibility.Collapsed,
        };
        _content = new ContentControl { Content = widget, Focusable = false, IsTabStop = false };
        var panel = new StackPanel();
        panel.Children.Add(_label);
        panel.Children.Add(_content);
        Child = panel;
        Focusable = false;
        BorderThickness = new Thickness(1);
        Background = Brushes.Transparent;
        SetEditMode(false);
    }

    public string ModuleId { get; }

    public bool HasWidget { get; }

    /// <summary>Physical pixels from the top-left of the game's client area.</summary>
    public PixelPoint Position { get; set; }

    public bool IsEditing { get; private set; }

    public void SetEditMode(bool editing)
    {
        IsEditing = editing;
        BorderBrush = editing ? EditOutline : Brushes.Transparent;
        _label.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        Visibility = HasWidget || editing ? Visibility.Visible : Visibility.Collapsed;
        IsHitTestVisible = editing;
        Cursor = editing ? Cursors.SizeAll : null;
    }

    /// <summary>Lets go of the module's widget so it can be hosted again later.</summary>
    public void DetachWidget() => _content.Content = null;

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
