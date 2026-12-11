using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Frames one module's widget on the overlay. In edit-layout mode it shows the module's name and an outline
/// and can be dragged and resized with a corner grip; a module without a widget gets a placeholder that only shows in edit-layout mode.
/// <para>
/// The size is a scale on the widget (a layout transform on the host's content, drawn nearest-neighbor so
/// pixel art stays crisp), so modules don't need to know. The label stays at its normal size.
/// </para>
/// </summary>
internal sealed class WidgetHost : Border
{
    private static readonly Brush EditOutline = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00)));
    private static readonly Brush LabelBackground = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x20, 0x20, 0x20)));

    private static readonly Brush GripFill = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0xFF, 0xA5, 0x00)));
    private static readonly Brush GripActiveFill = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));

    /// <summary>Side of the square resize grip, in WPF units.</summary>
    public const double GripSize = 14;

    private readonly string _displayName;
    private readonly TextBlock _label;
    private readonly Border _grip;
    private double _scale = 1;
    private readonly ContentControl _content;

    public WidgetHost(string moduleId, string displayName, UIElement? widget)
    {
        ModuleId = moduleId;
        HasWidget = widget is not null;
        _displayName = HasWidget ? displayName : $"{displayName} (no widget)";
        _label = new TextBlock
        {
            Text = _displayName,
            Foreground = Brushes.White,
            Background = LabelBackground,
            Padding = new Thickness(4, 1, 4, 1),
            Visibility = Visibility.Collapsed,
        };
        _content = new ContentControl
        {
            Content = widget,
            Focusable = false,
            IsTabStop = false,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        RenderOptions.SetBitmapScalingMode(_content, BitmapScalingMode.NearestNeighbor);
        var panel = new StackPanel();
        panel.Children.Add(_label);
        panel.Children.Add(_content);
        _grip = new Border
        {
            Width = GripSize,
            Height = GripSize,
            Background = GripFill,
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = Cursors.SizeNWSE,
            ToolTip = "Drag to resize",
            Visibility = Visibility.Collapsed,
        };
        var grid = new Grid();
        grid.Children.Add(panel);
        grid.Children.Add(_grip);
        Child = grid;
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

    /// <summary>The resize grip (bottom-right corner); only visible while editing a module that has a widget.</summary>
    public FrameworkElement Grip => _grip;

    /// <summary>The widget's scale factor, 1 = the size the module draws it at. Clamped to the allowed range.</summary>
    public double Scale
    {
        get => _scale;
        set
        {
            _scale = WidgetLayout.ClampScale(value);
            _content.LayoutTransform = _scale == 1 ? Transform.Identity : new ScaleTransform(_scale, _scale);
        }
    }

    /// <summary>The widget's own (unscaled) width in WPF units, or 0 if it has none or isn't laid out yet.</summary>
    public double BaseWidth => (_content.Content as FrameworkElement)?.ActualWidth ?? 0;

    /// <summary>The widget's own (unscaled) height in WPF units.</summary>
    public double BaseHeight => (_content.Content as FrameworkElement)?.ActualHeight ?? 0;

    /// <summary>True while the player is dragging the grip: the outline and grip highlight.</summary>
    public bool IsResizing { get; private set; }

    /// <summary>Highlights the host and shows <paramref name="readout"/> (e.g. the size) in its label; null ends it.</summary>
    public void SetResizing(string? readout)
    {
        IsResizing = readout is not null;
        _label.Text = readout is null ? _displayName : $"{_displayName}  {readout}";
        _grip.Background = IsResizing ? GripActiveFill : GripFill;
        BorderThickness = new Thickness(IsResizing ? 2 : 1);
    }

    public void SetEditMode(bool editing)
    {
        IsEditing = editing;
        BorderBrush = editing ? EditOutline : Brushes.Transparent;
        _label.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        _grip.Visibility = editing && HasWidget ? Visibility.Visible : Visibility.Collapsed;
        if (!editing)
        {
            SetResizing(null);
        }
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
