using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Frames one module's widget on the overlay. In edit-layout mode it draws an outline around the widget's own
/// (scaled) bounds, a small tag with the module's name above it and a resize grip at the bottom-right; the
/// player can drag and resize it. A module without a widget gets a placeholder box that only shows in edit-layout mode.
/// <para>
/// The size is a scale on the widget (a layout transform on the host's content, drawn nearest-neighbor so
/// pixel art stays crisp), so modules don't need to know. The host's layout is the widget's scaled size and
/// nothing else: the outline, tag and grip are overlays that take no layout space, so the widget sits at
/// exactly the same place (the saved x/y is its top-left) in edit-layout and normal mode.
/// </para>
/// </summary>
internal sealed class WidgetHost : Border
{
    private static readonly Brush EditOutline = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x00)));
    private static readonly Brush SelectedOutline = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0xD8, 0xFF)));
    private static readonly Brush LabelBackground = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x20, 0x20, 0x20)));

    private static readonly Brush GripFill = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0xFF, 0xA5, 0x00)));
    private static readonly Brush GripActiveFill = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));

    /// <summary>Side of the square resize grip, in WPF units.</summary>
    public const double GripSize = 14;

    /// <summary>Size of the placeholder box shown for a module without a widget, in WPF units.</summary>
    public const double PlaceholderWidth = 96;

    public const double PlaceholderHeight = 32;

    private readonly string _displayName;
    private readonly TextBlock _label;
    private readonly Canvas _labelLayer;
    private readonly Border _outline;
    private readonly Border _grip;
    private readonly double _labelHeight;
    private double _scale = 1;
    private double _sizeFactor = 1;
    private readonly ContentControl _content;

    public WidgetHost(string moduleId, string displayName, UIElement? widget, bool resizable = true)
    {
        ModuleId = moduleId;
        HasWidget = widget is not null;
        Resizable = resizable;
        _displayName = HasWidget ? displayName : $"{displayName} (no widget)";
        _label = new TextBlock
        {
            Text = _displayName,
            Foreground = Brushes.White,
            Background = LabelBackground,
            Padding = new Thickness(4, 1, 4, 1),
            FontSize = 11,
            IsHitTestVisible = false,
        };
        // A Canvas takes no layout space, so the tag never changes the host's size or the widget's place.
        _labelLayer = new Canvas { IsHitTestVisible = false, Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Left };
        _labelLayer.Children.Add(_label);
        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _labelHeight = _label.DesiredSize.Height; // measured before SetEditMode collapses it, which would make it 0
        SetLabelAbove(true);
        _content = new ContentControl
        {
            Content = widget,
            Focusable = false,
            IsTabStop = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        RenderOptions.SetBitmapScalingMode(_content, BitmapScalingMode.NearestNeighbor);
        _outline = new Border
        {
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(-1), // outside the widget's bounds, so it never covers or moves content
            IsHitTestVisible = false,
        };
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
        grid.Children.Add(_content);
        grid.Children.Add(_outline);
        grid.Children.Add(_labelLayer);
        grid.Children.Add(_grip);
        Child = grid;
        Focusable = false;
        Background = Brushes.Transparent;
        SetEditMode(false);
    }

    public string ModuleId { get; }

    public bool HasWidget { get; }

    /// <summary>False for edit-layout items (e.g. the banner placeholder): no grip, the size isn't the player's to change.</summary>
    public bool Resizable { get; }

    /// <summary>Physical pixels from the top-left of the game's client area.</summary>
    public PixelPoint Position { get; set; }

    public bool IsEditing { get; private set; }

    /// <summary>The resize grip (bottom-right corner); only visible while editing a module that has a widget.</summary>
    public FrameworkElement Grip => _grip;

    /// <summary>The player's scale factor, 1 = the size the module draws it at. Clamped to the allowed range.</summary>
    public double Scale
    {
        get => _scale;
        set
        {
            _scale = WidgetLayout.ClampScale(value);
            ApplyScale();
        }
    }

    /// <summary>False for edit-layout items: they are already built for the game window's size.</summary>
    public bool FollowsGameSize { get; init; } = true;

    /// <summary>What the game's client size multiplies the player's scale by (not clamped, never saved).</summary>
    public double SizeFactor
    {
        get => _sizeFactor;
        set
        {
            _sizeFactor = double.IsFinite(value) && value > 0 ? value : 1;
            ApplyScale();
        }
    }

    /// <summary>The scale the widget is drawn at: <see cref="Scale"/> times <see cref="SizeFactor"/>.</summary>
    public double DrawnScale => _scale * _sizeFactor;

    private void ApplyScale() =>
        _content.LayoutTransform = DrawnScale == 1 ? Transform.Identity : new ScaleTransform(DrawnScale, DrawnScale);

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
        UpdateOutline();
    }

    /// <summary>A banner: it can be put on one spot with others.</summary>
    public bool Combinable { get; set; }

    /// <summary>The combined items it stands for, itself first; empty when it is on its own.</summary>
    public IReadOnlyList<EditItemName> Members { get; set; } = [];

    /// <summary>It stands for several combined ones.</summary>
    public bool Combined => Members.Count > 1;

    /// <summary>The name on its tag.</summary>
    public string DisplayName => _displayName;

    /// <summary>True while it is one of the items the player selected; a drag of any of them moves them all.</summary>
    public bool IsSelected { get; private set; }

    public void SetSelected(bool selected)
    {
        IsSelected = selected;
        UpdateOutline();
    }

    private void UpdateOutline()
    {
        _outline.BorderBrush = !IsEditing ? Brushes.Transparent : IsSelected ? SelectedOutline : EditOutline;
        var t = IsResizing || IsSelected ? 2 : 1;
        _outline.BorderThickness = new Thickness(t);
        _outline.Margin = new Thickness(-t);
    }

    /// <summary>Height of the name tag, in WPF units (the room needed above the widget to show it).</summary>
    public double LabelHeight => _labelHeight;

    /// <summary>The name tag sits just above the widget; near the top of the overlay it moves just below instead so it isn't cut off.</summary>
    public void SetLabelAbove(bool above)
    {
        Canvas.SetTop(_label, above ? -_labelHeight - 2 : 2);
        _labelLayer.VerticalAlignment = above ? VerticalAlignment.Top : VerticalAlignment.Bottom;
    }

    /// <summary>Where the name tag is, from the widget's top-left corner (for tests).</summary>
    internal Rect LabelBounds => _label.TransformToAncestor(this).TransformBounds(new Rect(_label.RenderSize));

    /// <summary>The element holding the widget (for tests).</summary>
    internal ContentControl ContentHost => _content;

    public void SetEditMode(bool editing)
    {
        IsEditing = editing;
        UpdateOutline();
        _content.MinWidth = HasWidget ? 0 : PlaceholderWidth;
        _content.MinHeight = HasWidget ? 0 : PlaceholderHeight;
        _label.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        _grip.Visibility = editing && HasWidget && Resizable ? Visibility.Visible : Visibility.Collapsed;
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
