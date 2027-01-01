using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;

namespace MapleOverlay.Features.Common;

// The pieces of the settings pages: headed columns of rows, each with its label on the left, its control on
// the right and a thin rule under it.

/// <summary>One setting: the label on the left, the control on the right. Without a label the control fills the row.</summary>
[ContentProperty(nameof(Control))]
public sealed class SettingRow : Border
{
    private readonly DockPanel _line = new() { MinHeight = 24 };
    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _mixed = new() { Text = MixedValue.Word, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _note = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-4, 0, 8, 0), Visibility = Visibility.Collapsed };
    private FrameworkElement? _control;

    public SettingRow()
    {
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(0, 1, 0, 1);
        SetResourceReference(BorderBrushProperty, "Theme.Line");
        DockPanel.SetDock(_label, Dock.Left);
        _label.Visibility = Visibility.Collapsed;
        _line.Children.Add(_label);
        DockPanel.SetDock(_note, Dock.Left);
        _note.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _line.Children.Add(_note);
        DockPanel.SetDock(_mixed, Dock.Left);
        _mixed.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _line.Children.Add(_mixed);
        Child = _line;
    }

    public SettingRow(string label, FrameworkElement control)
        : this()
    {
        Label = label;
        Control = control;
    }

    public string Label
    {
        get => _label.Text;
        set
        {
            _label.Text = value;
            _label.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            Place();
        }
    }

    /// <summary>A few muted words after the label.</summary>
    public string Note
    {
        get => _note.Text;
        set
        {
            _note.Text = value;
            _note.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Says "Mixed" after the label, for a control that can't say it itself.</summary>
    public bool IsMixed
    {
        get => _mixed.Visibility == Visibility.Visible;
        set => _mixed.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    public FrameworkElement? Control
    {
        get => _control;
        set
        {
            if (_control is not null)
            {
                _line.Children.Remove(_control);
            }
            _control = value;
            if (value is not null)
            {
                _line.Children.Add(value);
                Place();
            }
        }
    }

    // A slider takes the room the label leaves; anything else sits against the right edge.
    private void Place()
    {
        if (_control is null)
        {
            return;
        }
        _control.VerticalAlignment = VerticalAlignment.Center;
        if (_control is ContentControl host)
        {
            host.HorizontalContentAlignment = HorizontalAlignment.Stretch; // so what it shows can reach the right edge
        }
        if (_control is not SliderBox && _label.Visibility == Visibility.Visible)
        {
            _control.HorizontalAlignment = HorizontalAlignment.Right;
        }
        if (_control is SliderBox)
        {
            _label.MinWidth = 82; // the sliders of a column start level
        }
    }
}

/// <summary>A column's heading: small capitals over a rule.</summary>
public sealed class SettingHeading : Border
{
    private readonly TextBlock _text = new() { FontSize = 10.5, FontWeight = FontWeights.Bold };

    public SettingHeading()
    {
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(0, 4, 0, 3);
        SetResourceReference(BorderBrushProperty, "Theme.Line");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        Child = _text;
    }

    public SettingHeading(string text)
        : this() => Text = text;

    public string Text
    {
        get => _text.Text;
        set => _text.Text = value.ToUpperInvariant();
    }
}

/// <summary>A slider with its <see cref="NumberBox"/> to the right: both show and set the box's value.</summary>
[ContentProperty(nameof(Box))]
public sealed class SliderBox : DockPanel
{
    private readonly Slider _slider = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 50, IsSnapToTickEnabled = true };
    private NumberBox? _box;

    public SliderBox()
    {
    }

    public SliderBox(NumberBox box) => Box = box;

    public NumberBox? Box
    {
        get => _box;
        set
        {
            Children.Clear();
            _box = value;
            if (value is null)
            {
                return;
            }
            value.HasSlider = true;
            value.MinWidth = Math.Max(value.MinWidth, 58);
            value.Margin = new Thickness(8, 0, 0, 0);
            SetDock(value, Dock.Right);
            Children.Add(value);
            Children.Add(_slider);
            void Follow(DependencyProperty on, DependencyProperty from, BindingMode mode = BindingMode.OneWay) =>
                _slider.SetBinding(on, new Binding { Source = value, Path = new PropertyPath(from), Mode = mode });
            // The range first, or the value would be held to the slider's own.
            Follow(Slider.MinimumProperty, NumberBox.MinimumProperty);
            Follow(Slider.MaximumProperty, NumberBox.MaximumProperty);
            Follow(Slider.SmallChangeProperty, NumberBox.SmallChangeProperty);
            Follow(Slider.LargeChangeProperty, NumberBox.SmallChangeProperty); // a click beside the thumb is one step
            Follow(Slider.TickFrequencyProperty, NumberBox.SmallChangeProperty);
            Follow(Slider.ValueProperty, NumberBox.ValueProperty, BindingMode.TwoWay);
            Follow(IsEnabledProperty, IsEnabledProperty);
            // Moved by hand, a mixed value is no longer mixed.
            _slider.ValueChanged += (_, _) =>
            {
                if (value.IsMixed && (_slider.IsMouseCaptureWithin || _slider.IsKeyboardFocusWithin))
                {
                    value.IsMixed = false;
                }
            };
            System.Windows.Automation.AutomationProperties.SetName(_slider, value.Label + " slider");
        }
    }
}

/// <summary>A settings panel that a page can add rows of its own to, under its timing settings.</summary>
public interface IExtraRows
{
    void AddRow(FrameworkElement row);
}
