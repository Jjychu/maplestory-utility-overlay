using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace MapleOverlay.Features.Common;

/// <summary>
/// A small box showing a number. One click (or a press and drag) opens a bar over it, centred on the box and filled to the
/// value, while the number stays where it was: a click beside the fill edge steps, a drag changes the value from where it
/// was, and a double click on the number types one. Beside a slider (<see cref="HasSlider"/>) one click types. It takes a slider's place, so <see cref="RangeBase.Value"/>, the range,
/// <see cref="RangeBase.SmallChange"/> (the step) and <see cref="RangeBase.ValueChanged"/> work as a slider's do.
/// </summary>
public partial class NumberBox : RangeBase
{
    /// <summary>The bar's width, in box widths.</summary>
    public const double BarWidthInBoxes = 3.5;

    private const double DragThreshold = 3;
    private const int DoubleClickMilliseconds = 500;

    public static readonly DependencyProperty UnitProperty = Register(nameof(Unit), "");

    public static readonly DependencyProperty NumberFormatProperty = Register(nameof(NumberFormat), "0.##");

    public static readonly DependencyProperty DisplayScaleProperty = Register(nameof(DisplayScale), 1d);

    public static readonly DependencyProperty DisplayOffsetProperty = Register(nameof(DisplayOffset), 0d);

    public static readonly DependencyProperty OffAtZeroProperty = Register(nameof(OffAtZero), false);

    public static readonly DependencyProperty IsDirectionReversedProperty = Register(nameof(IsDirectionReversed), false);

    public static readonly DependencyProperty LabelProperty = Register(nameof(Label), "");

    public static readonly DependencyProperty IconProperty = Register<object?>(nameof(Icon), null);

    public static readonly DependencyProperty HasSliderProperty = Register(nameof(HasSlider), false);

    public static readonly DependencyProperty IsMixedProperty = Register(nameof(IsMixed), false);

    private static readonly ControlTemplate BoxTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <Border x:Name="PART_Box" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                    BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="6" Padding="7,1,7,2" SnapsToDevicePixels="True">
                <StackPanel Orientation="Horizontal" HorizontalAlignment="Center" VerticalAlignment="Center">
                    <ContentPresenter x:Name="PART_Icon" VerticalAlignment="Center" />
                    <Grid x:Name="PART_Texts">
                        <TextBlock x:Name="PART_Widest" Visibility="Hidden" />
                        <TextBlock x:Name="PART_Longest" Visibility="Hidden" />
                        <TextBlock x:Name="PART_Text" HorizontalAlignment="Center" />
                    </Grid>
                </StackPanel>
            </Border>
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="PART_Box" Property="BorderBrush" Value="{DynamicResource Theme.Muted}" />
                </Trigger>
                <Trigger Property="IsEnabled" Value="False">
                    <Setter TargetName="PART_Box" Property="Opacity" Value="0.5" />
                </Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    private Func<double, string>? _describe;
    private Bar? _bar;
    private Window? _window;

    // The press being followed: where it began and at what value, and what a release without a drag does.
    private UIElement? _pressed;
    private Point _pressPoint;
    private double _pressValue;
    private bool _dragging;
    private bool _clickSteps;
    private bool _clickTypes;
    private int? _numberPressedAt;

    static NumberBox()
    {
        FocusableProperty.OverrideMetadata(typeof(NumberBox), new FrameworkPropertyMetadata(true));
        MaximumProperty.OverrideMetadata(typeof(NumberBox), new FrameworkPropertyMetadata(10d));
    }

    public NumberBox()
    {
        Template = BoxTemplate;
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "Theme.Bg");
        SetResourceReference(BorderBrushProperty, "Theme.Control");
        SmallChange = 1;
        MinWidth = 40;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        Cursor = Cursors.Hand;
        Unloaded += (_, _) => Close();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                Close();
            }
        };
        MouseMove += OnPointerMove;
        MouseLeftButtonUp += OnPointerUp;
    }

    /// <summary>Written after the number: " s", "%", " ms".</summary>
    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    /// <summary>How the shown number is written.</summary>
    public string NumberFormat
    {
        get => (string)GetValue(NumberFormatProperty);
        set => SetValue(NumberFormatProperty, value);
    }

    /// <summary>The shown number is the value times this: 100 for a 0 to 1 value shown as a percentage.</summary>
    public double DisplayScale
    {
        get => (double)GetValue(DisplayScaleProperty);
        set => SetValue(DisplayScaleProperty, value);
    }

    /// <summary>Added to the shown number: 1 for a position counted from 0 and shown from 1.</summary>
    public double DisplayOffset
    {
        get => (double)GetValue(DisplayOffsetProperty);
        set => SetValue(DisplayOffsetProperty, value);
    }

    /// <summary>Zero shows as "Off", and "off" can be typed.</summary>
    public bool OffAtZero
    {
        get => (bool)GetValue(OffAtZeroProperty);
        set => SetValue(OffAtZeroProperty, value);
    }

    /// <summary>The bar fills from the maximum, so right is the smaller value.</summary>
    public bool IsDirectionReversed
    {
        get => (bool)GetValue(IsDirectionReversedProperty);
        set => SetValue(IsDirectionReversedProperty, value);
    }

    /// <summary>The tag shown above the number while the bar is open; the accessibility name when not set.</summary>
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>A picture before the number (the speaker of a volume).</summary>
    public object? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Writes the value in words of its own, instead of the number and unit. It has to begin with the number.</summary>
    public Func<double, string>? Describe
    {
        get => _describe;
        set
        {
            _describe = value;
            Show();
        }
    }

    /// <summary>A slider stands beside the box, so there is no bar: one click types.</summary>
    public bool HasSlider
    {
        get => (bool)GetValue(HasSliderProperty);
        set
        {
            SetValue(HasSliderProperty, value);
            Cursor = value ? Cursors.IBeam : Cursors.Hand;
        }
    }

    /// <summary>
    /// Stands for several values that differ: reads "Mixed" until one is set. Setting the value it happens to hold counts as
    /// well, so it can be given to all of them.
    /// </summary>
    public bool IsMixed
    {
        get => (bool)GetValue(IsMixedProperty);
        set => SetValue(IsMixedProperty, value);
    }

    public bool IsOpen => _bar is not null;

    internal bool IsTyping => _bar?.Editor.Visibility == Visibility.Visible;

    /// <summary>The value as the box writes it.</summary>
    public string Text => IsMixed ? MixedValue.Word : Format(Value);

    /// <summary>The bar, the number over it and the tag, while open.</summary>
    internal FrameworkElement? OpenBar => _bar?.Track;

    internal FrameworkElement? NumberSlot => _bar?.Number;

    internal TextBox? Editor => _bar?.Editor;

    private double Direction => IsDirectionReversed ? -1 : 1;

    /// <summary>Re-reads <see cref="Describe"/> when what it writes depends on something besides the value.</summary>
    public void Show()
    {
        if (GetTemplateChild("PART_Text") is not TextBlock text)
        {
            return;
        }
        text.Text = Text;
        ((TextBlock)GetTemplateChild("PART_Widest")).Text = Format(Maximum);
        ((TextBlock)GetTemplateChild("PART_Longest")).Text = Format(Minimum);
        ((ContentPresenter)GetTemplateChild("PART_Icon")).Content = Icon;
        _bar?.Show();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Show();
    }

    /// <summary><paramref name="value"/> on the nearest step, inside the range.</summary>
    public double Snap(double value)
    {
        var step = SmallChange;
        if (step > 0)
        {
            value = Minimum + (Math.Round((value - Minimum) / step, MidpointRounding.AwayFromZero) * step);
        }
        return Math.Clamp(Math.Round(value, 6), Minimum, Maximum);
    }

    /// <summary>Takes what was typed: a number as shown (with or without its unit), or "off". Anything else is ignored.</summary>
    public void Type(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        if (OffAtZero && typed.Trim().Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            Take(Snap(0));
            return;
        }
        var match = Number().Match(typed);
        if (!match.Success)
        {
            return;
        }
        var digits = match.Groups[1].Value.Replace(',', '.');
        if (double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var shown) && double.IsFinite(shown))
        {
            Take(Snap((shown - DisplayOffset) / DisplayScale));
        }
    }

    // A value the player set. Where it was mixed it is passed on also when it is the one the box already held.
    private void Take(double value)
    {
        var same = IsMixed && value == Value;
        IsMixed = false;
        SetCurrentValue(ValueProperty, value);
        if (same)
        {
            GetBindingExpression(ValueProperty)?.UpdateSource();
            RaiseEvent(new RoutedPropertyChangedEventArgs<double>(value, value, ValueChangedEvent));
        }
    }

    public void Open()
    {
        if (_bar is not null || !IsEnabled || !IsVisible)
        {
            return;
        }
        _window = Window.GetWindow(this);
        if (_window?.Content is not UIElement root || AdornerLayer.GetAdornerLayer(root) is not { } layer)
        {
            return;
        }
        _bar = new Bar(this, root, layer);
        layer.Add(_bar);
        _bar.Show();
        _bar.Place();
        _bar.UpdateLayout();
        _window.PreviewMouseDown += OnWindowMouseDown;
        _window.PreviewKeyDown += OnWindowKeyDown;
        _window.Deactivated += OnWindowDeactivated;
        LayoutUpdated += OnLayoutMoved;
    }

    /// <summary>Takes anything typed and puts the bar away.</summary>
    public void Close()
    {
        if (_bar is not { } bar)
        {
            return;
        }
        EndTyping(apply: true);
        Release();
        _bar = null;
        _numberPressedAt = null;
        bar.Layer.Remove(bar);
        LayoutUpdated -= OnLayoutMoved;
        if (_window is not null)
        {
            _window.PreviewMouseDown -= OnWindowMouseDown;
            _window.PreviewKeyDown -= OnWindowKeyDown;
            _window.Deactivated -= OnWindowDeactivated;
            _window = null;
        }
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        Show();
    }

    protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
    {
        base.OnMinimumChanged(oldMinimum, newMinimum);
        Show();
    }

    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);
        Show();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true;
        Focus();
        Open();
        if (_bar is null)
        {
            return;
        }
        if (HasSlider)
        {
            StartTyping();
            return;
        }
        // The box is where the number will be, so this press counts as the first of a double click on it.
        _numberPressedAt = e.Timestamp;
        Press(this, e.GetPosition(this), clickSteps: false, clickTypes: false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Left or Key.Right:
                StepBy(e.Key == Key.Right ? Direction : -Direction);
                break;
            case Key.Enter:
                Open();
                StartTyping();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private static DependencyProperty Register<T>(string name, T value) => DependencyProperty.Register(
        name, typeof(T), typeof(NumberBox), new FrameworkPropertyMetadata(value, (d, _) => ((NumberBox)d).Show()));

    [GeneratedRegex(@"^\s*([-+]?(?:\d+(?:[.,]\d*)?|[.,]\d+))[^\d]*$")]
    private static partial Regex Number();

    private string Format(double value) =>
        _describe?.Invoke(value)
        ?? (OffAtZero && value == 0 ? "Off" : ((value * DisplayScale) + DisplayOffset).ToString(NumberFormat, CultureInfo.InvariantCulture) + Unit);

    private void StepBy(double sign) => Take(Snap(Value + (sign * SmallChange)));

    private void Press(UIElement on, Point at, bool clickSteps, bool clickTypes)
    {
        _pressed = on;
        _pressPoint = PointToScreen(on.TranslatePoint(at, this));
        _pressValue = Value;
        _dragging = false;
        (_clickSteps, _clickTypes) = (clickSteps, clickTypes);
        on.CaptureMouse();
    }

    private void Release()
    {
        var pressed = _pressed;
        _pressed = null;
        pressed?.ReleaseMouseCapture();
    }

    private void OnPointerMove(object sender, MouseEventArgs e)
    {
        if (_pressed is null || _bar is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }
        var now = PointToScreen(e.GetPosition(this));
        var moved = (now.X - _pressPoint.X) / VisualTreeHelper.GetDpi(this).DpiScaleX;
        Drag(moved);
    }

    /// <summary>The value follows how far the pointer has gone from where it was pressed, not where it is.</summary>
    internal void Drag(double moved)
    {
        if (_bar is null || (!_dragging && Math.Abs(moved) < DragThreshold))
        {
            return;
        }
        _dragging = true;
        _numberPressedAt = null; // a drag is not half of a double click
        _clickTypes = false;
        IsMixed = false;
        SetCurrentValue(ValueProperty, Snap(_pressValue + (Direction * moved / _bar.Track.Width * (Maximum - Minimum))));
    }

    private void OnPointerUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressed is null)
        {
            return;
        }
        var steps = !_dragging && _clickSteps;
        var types = !_dragging && _clickTypes;
        Release();
        if (types)
        {
            StartTyping();
        }
        else if (steps && _bar is not null)
        {
            Click(e.GetPosition(_bar.Track).X);
        }
        e.Handled = true;
    }

    /// <summary>A click <paramref name="x"/> along the bar: one step down left of the fill edge, one step up right of it.</summary>
    internal void Click(double x)
    {
        if (_bar is not null)
        {
            StepBy(x < _bar.FillWidth ? -Direction : Direction);
        }
    }

    private void OnBarDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_bar is null || (IsTyping && ReferenceEquals(sender, _bar.Number)))
        {
            return;
        }
        if (IsTyping)
        {
            FinishTyping(apply: true);
            return;
        }
        var onNumber = ReferenceEquals(sender, _bar.Number);
        // The second click of a double click types, but only when it is let go: until then it may turn into a drag.
        var second = onNumber && _numberPressedAt is { } before && e.Timestamp - before <= DoubleClickMilliseconds;
        if (onNumber)
        {
            _numberPressedAt = second ? null : e.Timestamp;
        }
        var on = (UIElement)sender;
        Press(on, e.GetPosition(on), clickSteps: !onNumber, clickTypes: second);
    }

    internal void StartTyping()
    {
        if (_bar is not { } bar || IsTyping)
        {
            return;
        }
        Release();
        var shown = Text;
        var match = Number().Match(shown);
        bar.Editor.Text = match.Success ? match.Groups[1].Value : shown;
        bar.Editor.Visibility = Visibility.Visible;
        bar.Words.Visibility = bar.Over.Visibility = Visibility.Hidden;
        bar.Editor.UpdateLayout();
        bar.Editor.Focus();
        bar.Editor.SelectAll();
    }

    internal void EndTyping(bool apply)
    {
        if (_bar is not { } bar || !IsTyping)
        {
            return;
        }
        var typed = bar.Editor.Text;
        var hadFocus = bar.Editor.IsKeyboardFocusWithin;
        bar.Editor.Visibility = Visibility.Collapsed;
        bar.Words.Visibility = bar.Over.Visibility = Visibility.Visible;
        if (hadFocus)
        {
            Focus();
        }
        if (apply)
        {
            Type(typed);
        }
    }

    /// <summary>Ends typing; without a bar to go back to, the whole overlay goes.</summary>
    private void FinishTyping(bool apply)
    {
        EndTyping(apply);
        if (HasSlider)
        {
            Close();
        }
    }

    private void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, _bar))
            {
                return;
            }
        }
        Close();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when IsTyping:
                FinishTyping(apply: false);
                break;
            case Key.Escape:
                Close();
                break;
            case Key.Enter when IsTyping:
                FinishTyping(apply: true);
                break;
            case Key.Tab:
                Close(); // focus is back on the box, so Tab goes on from it
                return;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => Close();

    // Scrolling and resizing move the box under the bar.
    private void OnLayoutMoved(object? sender, EventArgs e) => _bar?.Place();

    private sealed class Peer(NumberBox owner) : RangeBaseAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

        protected override string GetClassNameCore() => nameof(NumberBox);
    }

    /// <summary>Drawn over the window's content, so nothing under it moves and no scrolling area cuts it off.</summary>
    private sealed class Bar : Adorner
    {
        private const double Edge = 4;

        private readonly NumberBox _box;
        private readonly UIElement _root;
        private readonly Canvas _canvas = new();
        private readonly Border _fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(5) };
        private readonly Border _tag = new() { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 0, 6, 1), BorderThickness = new Thickness(1), IsHitTestVisible = false };
        private readonly TextBlock _tagText = new() { FontSize = 11 };
        private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly ContentControl _icon = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _overText = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly System.Windows.Shapes.Rectangle _overIcon = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly Grid _over = new() { IsHitTestVisible = false };
        private Rect _at;
        private Rect _window;

        public Bar(NumberBox box, UIElement root, AdornerLayer layer)
            : base(root)
        {
            _box = box;
            _root = root;
            Layer = layer;

            Track = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = _fill, Cursor = Cursors.SizeWE };
            Track.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
            Track.SetResourceReference(Border.BorderBrushProperty, "Theme.Accent");
            _fill.SetResourceReference(Border.BackgroundProperty, "Theme.Accent");

            _text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text");
            Words = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _icon, _text },
            };
            Editor = new TextBox
            {
                Visibility = Visibility.Collapsed,
                TextAlignment = TextAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0),
                MinHeight = 0,
            };
            AutomationProperties.SetName(Editor, TagName(box));
            _overText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.AccentText");
            _overIcon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Theme.AccentText");
            _over.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _overIcon, _overText },
            });
            Number = new Grid { Background = Brushes.Transparent, Children = { Words, _over, Editor }, Cursor = Cursors.SizeWE };

            _tagText.Text = TagName(box);
            _tagText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text");
            _tag.Child = _tagText;
            _tag.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
            _tag.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
            _tag.Visibility = _tagText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

            if (box.HasSlider)
            {
                Track.Visibility = _tag.Visibility = Visibility.Hidden;
            }

            _canvas.Children.Add(Track);
            _canvas.Children.Add(Number);
            _canvas.Children.Add(_tag);
            foreach (var part in new FrameworkElement[] { Track, Number })
            {
                part.MouseLeftButtonDown += box.OnBarDown;
                part.MouseMove += box.OnPointerMove;
                part.MouseLeftButtonUp += box.OnPointerUp;
            }
            AddVisualChild(_canvas);
            AddLogicalChild(_canvas);
        }

        public AdornerLayer Layer { get; }

        public Border Track { get; }

        public Grid Number { get; }

        public StackPanel Words { get; }

        public Grid Over => _over;

        public TextBox Editor { get; }

        public double FillWidth => _fill.Width;

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => _canvas;

        protected override Size MeasureOverride(Size constraint)
        {
            _canvas.Measure(constraint);
            return _root.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _canvas.Arrange(new Rect(finalSize));
            return finalSize;
        }

        public void Show()
        {
            _text.Text = _overText.Text = _box.Text;
            if (_icon.Content is null && Copy(_box.Icon) is { } icon)
            {
                _icon.Content = icon;
                if (icon is System.Windows.Shapes.Rectangle picture)
                {
                    // The same shape, painted in the text colour of the fill.
                    (_overIcon.Width, _overIcon.Height, _overIcon.Margin) = (picture.Width, picture.Height, picture.Margin);
                    _overIcon.OpacityMask = picture.Fill;
                }
            }
            var range = _box.Maximum - _box.Minimum;
            var fraction = range > 0 ? (_box.Value - _box.Minimum) / range : 0;
            if (_box.IsDirectionReversed)
            {
                fraction = 1 - fraction;
            }
            _fill.Width = Math.Max(0, Track.Width - 2) * fraction;
            if (double.IsNaN(_fill.Width))
            {
                _fill.Width = 0;
            }
            // Only the part of the second copy that the fill lies under is shown.
            var from = Canvas.GetLeft(Track) + 1 - Canvas.GetLeft(Number);
            _over.Clip = double.IsNaN(from) ? Geometry.Empty : new RectangleGeometry(new Rect(from, -2, _fill.Width, Number.Height + 4));
        }

        /// <summary>The number goes exactly over the box; the bar is centred on it, shifted in where the window ends.</summary>
        public void Place()
        {
            if (!_box.IsVisible || !_root.IsAncestorOf(_box))
            {
                return;
            }
            var at = _box.TransformToAncestor(_root).TransformBounds(new Rect(_box.RenderSize));
            // What is on screen of the window, in the content's own coordinates: the content can be larger than that.
            var origin = _root.TranslatePoint(default, Layer);
            var window = new Rect(-origin.X, -origin.Y, Layer.ActualWidth, Layer.ActualHeight);
            if (at == _at && window == _window)
            {
                return;
            }
            (_at, _window) = (at, window);
            var width = Math.Min(at.Width * BarWidthInBoxes, Math.Max(at.Width, window.Width - (2 * Edge)));
            var left = Math.Clamp(at.X + ((at.Width - width) / 2), window.Left + Edge, Math.Max(window.Left + Edge, window.Right - width - Edge));
            (Track.Width, Track.Height) = (width, at.Height);
            Canvas.SetLeft(Track, left);
            Canvas.SetTop(Track, at.Y);
            (Number.Width, Number.Height) = (at.Width, at.Height);
            Canvas.SetLeft(Number, at.X);
            Canvas.SetTop(Number, at.Y);
            _tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var tag = _tag.DesiredSize;
            Canvas.SetLeft(_tag, Math.Clamp(at.X + ((at.Width - tag.Width) / 2), window.Left, Math.Max(window.Left, window.Right - tag.Width)));
            Canvas.SetTop(_tag, Math.Max(window.Top, at.Y - tag.Height - 2));
            Show();
        }

        private static string TagName(NumberBox box) =>
            box.Label.Length > 0 ? box.Label : AutomationProperties.GetName(box);

        // An element can only be in one place, so the bar draws a picture of the box's icon.
        private static object? Copy(object? icon) =>
            icon is Visual visual
                ? new System.Windows.Shapes.Rectangle
                {
                    Width = (visual as FrameworkElement)?.ActualWidth ?? 0,
                    Height = (visual as FrameworkElement)?.ActualHeight ?? 0,
                    Fill = new VisualBrush(visual) { Stretch = Stretch.None },
                    Margin = (visual as FrameworkElement)?.Margin ?? default,
                }
                : icon;
    }
}
