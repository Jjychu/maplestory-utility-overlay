using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using MapleOverlay.App.Theme;
using MapleOverlay.Core.Alerts;
using Button = System.Windows.Controls.Button;
using Binding = System.Windows.Data.Binding;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// One thing's own alert sound on one line: its name (with an on/off box for a sound that can be off on its own), the
/// file (built in or chosen), the volume behind a button and a play button.
/// </summary>
internal sealed class SoundOptionsView : DockPanel
{
    private const string BuiltInLabel = "Built-in";
    private const string ChooseLabel = "Choose file…";

    /// <summary>The narrowest the name, file, volume and play fit side by side.</summary>
    internal const double OneLineFrom = 270;

    private readonly ISoundChoice _choice;
    private readonly ComboBox _file = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBoxItem _builtIn = new() { Content = BuiltInLabel };
    private readonly ComboBoxItem _custom = new();
    private readonly ComboBoxItem _chooseItem = new() { Content = ChooseLabel };
    private readonly Func<string?> _pickFile;
    private bool _filling;

    /// <param name="pickFile">Asks the player for a sound file (null: they backed out); by default the Windows dialog.</param>
    public SoundOptionsView(ISoundChoice choice, ISoundService sound, string name, Func<string?>? pickFile = null)
    {
        _pickFile = pickFile ?? PickFile;
        _choice = choice ?? throw new ArgumentNullException(nameof(choice));
        ArgumentNullException.ThrowIfNull(sound);
        DataContext = choice;
        Margin = new Thickness(0, 0, 0, 6);

        var caption = Caption(choice, name);
        SetDock(caption, Dock.Left);
        Children.Add(caption);

        var play = new Button
        {
            Content = "▶", ToolTip = "Play it", Margin = new Thickness(4, 0, 0, 0), Padding = new Thickness(8, 2, 8, 3),
            VerticalAlignment = VerticalAlignment.Center,
        };
        play.Click += (_, _) =>
        {
            if (choice.IsTick)
            {
                sound.PlayTick(choice.SoundPath, choice.SoundVolume);
            }
            else
            {
                sound.Play(choice.SoundPath, choice.SoundVolume);
            }
        };
        SetDock(play, Dock.Right);
        Children.Add(play);

        var volume = VolumeButton();
        SetDock(volume, Dock.Right);
        Children.Add(volume);

        _file.Items.Add(_builtIn);
        _file.Items.Add(_custom);
        _file.Items.Add(_chooseItem);
        _file.SelectionChanged += OnFilePicked;
        _file.DropDownClosed += OnFileClosed;
        // A closed dropdown changes its selection on the wheel, which would drop the chosen file while the page scrolls.
        _file.PreviewMouseWheel += OnFileWheel;
        Children.Add(_file);

        if (choice is ISwitchedSoundChoice)
        {
            foreach (var control in new UIElement[] { _file, volume, play })
            {
                BindingOperations.SetBinding(control, IsEnabledProperty, new Binding(nameof(ISwitchedSoundChoice.On)));
            }
        }

        // Where the line is too narrow for a readable file name, the name goes above the rest.
        SizeChanged += (_, e) =>
        {
            var above = e.NewSize.Width < OneLineFrom;
            SetDock(caption, above ? Dock.Top : Dock.Left);
            caption.Margin = new Thickness(0, 0, 0, above ? 4 : 0);
            caption.HorizontalAlignment = above ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Stretch;
        };

        // Subscribed only while shown: what is edited outlives every copy of these controls.
        Loaded += (_, _) =>
        {
            choice.PropertyChanged -= OnChanged;
            choice.PropertyChanged += OnChanged;
            ShowFile();
        };
        Unloaded += (_, _) => choice.PropertyChanged -= OnChanged;
        ShowFile();
    }

    private static FrameworkElement Caption(ISoundChoice choice, string name)
    {
        var text = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
        var caption = new DockPanel { Width = 92, Background = Brushes.Transparent };
        if (choice is ISwitchedSoundChoice switched)
        {
            var box = new System.Windows.Controls.CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            box.SetResourceReference(StyleProperty, "FillBox");
            box.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(ISwitchedSoundChoice.On)) { Mode = BindingMode.TwoWay });
            SetDock(box, Dock.Left);
            caption.Children.Add(box);
            caption.ToolTip = switched.SwitchToolTip;
        }
        caption.Children.Add(text);
        return caption;
    }

    /// <summary>A speaker and the percentage; clicking opens the slider under it.</summary>
    private FrameworkElement VolumeButton()
    {
        var speaker = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,3 L2.5,3 L6,0 L6,11 L2.5,8 L0,8 Z M8,3 Q10,5.5 8,8 M9.5,1 Q13.5,5.5 9.5,10"),
            StrokeThickness = 1.2,
            Margin = new Thickness(0, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        speaker.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Theme.Text");
        var percent = new TextBlock { MinWidth = 32, TextAlignment = TextAlignment.Right };
        percent.SetBinding(TextBlock.TextProperty, new Binding(nameof(ISoundChoice.SoundVolume)) { StringFormat = "P0" });
        var button = new ToggleButton
        {
            Content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { speaker, percent } },
            ToolTip = "Volume",
            Margin = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(7, 2, 7, 3),
        };
        button.SetResourceReference(StyleProperty, "VolumeButton");

        var slider = new Slider
        {
            Minimum = 0,
            Maximum = 1,
            Width = 160,
            TickFrequency = 0.01,
            IsSnapToTickEnabled = true,
            SmallChange = 0.01,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.SetBinding(RangeBase.ValueProperty, new Binding(nameof(ISoundChoice.SoundVolume)) { Mode = BindingMode.TwoWay, Source = _choice });
        var box = new Border { Child = slider, Padding = new Thickness(10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        box.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        box.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
        var popup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = box,
        };
        popup.SetBinding(Popup.IsOpenProperty, new Binding(nameof(ToggleButton.IsChecked)) { Source = button, Mode = BindingMode.TwoWay });
        // Else the click that closes the popup from the button opens it again.
        popup.Opened += (_, _) => button.IsHitTestVisible = false;
        popup.Closed += (_, _) => button.IsHitTestVisible = true;
        return new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { button, popup } };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ISoundChoice.SoundPath))
        {
            ShowFile();
        }
    }

    private void ShowFile()
    {
        _filling = true;
        var path = _choice.SoundPath;
        _custom.Content = path is null ? null : new TextBlock { Text = Path.GetFileName(path), TextTrimming = TextTrimming.CharacterEllipsis };
        _custom.ToolTip = path;
        _custom.Visibility = path is null ? Visibility.Collapsed : Visibility.Visible;
        _file.SelectedItem = path is null ? _builtIn : _custom;
        _file.ToolTip = path;
        _filling = false;
    }

    private void OnFilePicked(object sender, SelectionChangedEventArgs e)
    {
        e.Handled = true; // not for the page around it
        if (_filling)
        {
            return;
        }
        if (_file.SelectedItem == _builtIn)
        {
            _choice.SoundPath = null;
        }
        else if (_file.SelectedItem == _chooseItem && !_file.IsDropDownOpen)
        {
            // Picked in a closed or closing list: ask once it has settled.
            Dispatcher.BeginInvoke(ChooseFile);
        }
    }

    private void OnFileClosed(object? sender, EventArgs e)
    {
        if (_file.SelectedItem == _chooseItem)
        {
            Dispatcher.BeginInvoke(ChooseFile);
        }
    }

    private void ChooseFile()
    {
        if (_file.SelectedItem != _chooseItem)
        {
            return; // already asked
        }
        ShowFile();
        if (_pickFile() is { } path)
        {
            _choice.SoundPath = path;
            ShowFile();
        }
    }

    private static string? PickFile()
    {
        var dialog = new OpenFileDialog { Filter = "Sound files (*.wav;*.mp3)|*.wav;*.mp3|All files|*.*", Title = "Choose an alert sound" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void OnFileWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (_file.IsDropDownOpen || VisualTreeHelper.GetParent(_file) is not UIElement parent)
        {
            return;
        }
        e.Handled = true;
        parent.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
}

/// <summary>One thing's own glow colour: presets, the colours last picked in the picker, the picker and the current colour.</summary>
internal sealed class ColorOptionsView : DockPanel
{
    private readonly IGlowColorChoice _choice;
    private readonly IRecentColors _recent;
    private readonly WrapPanel _swatches = new();
    private readonly List<Button> _recentSwatches = [];
    private int _presetCount;
    private readonly Border _current;

    public ColorOptionsView(
        IGlowColorChoice choice, IRecentColors recent, double labelWidth = 64, IReadOnlyList<string>? presets = null)
    {
        _choice = choice ?? throw new ArgumentNullException(nameof(choice));
        _recent = recent ?? throw new ArgumentNullException(nameof(recent));
        Margin = new Thickness(0, 0, 0, 4);

        // The label is apart from the swatches, so what wraps stays under them.
        var caption = new TextBlock { Text = "Colour", Width = labelWidth, VerticalAlignment = VerticalAlignment.Center };
        SetDock(caption, Dock.Left);
        Children.Add(caption);
        var swatches = _swatches;
        Children.Add(swatches);
        foreach (var color in presets ?? PresetColors)
        {
            swatches.Children.Add(Swatch(color, color));
            _presetCount++;
        }
        var more = new Button { Content = "+", ToolTip = "Pick any colour", Margin = new Thickness(4, 0, 8, 0) };
        more.Click += (_, _) => OpenPicker(more);
        var picked = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { more } };
        swatches.Children.Add(picked);
        _current = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _current.SetResourceReference(Border.BorderBrushProperty, "Theme.Text");
        picked.Children.Add(_current); // beside the "+" button, on whichever line that lands

        // Subscribed only while shown: what is edited outlives every copy of these controls.
        Loaded += (_, _) =>
        {
            Subscribe(false);
            Subscribe(true);
            Refresh();
        };
        Unloaded += (_, _) => Subscribe(false);
        Refresh();
    }

    /// <summary>Quick glow colours; the three colours last picked in the picker follow them.</summary>
    public static IReadOnlyList<string> PresetColors { get; } = ["#FFD54A", "#FF3B3B", "#FF4FD8", "#33B5FF", "#3BFF8C"];

    private void Subscribe(bool on)
    {
        if (on)
        {
            _choice.PropertyChanged += OnChanged;
            _recent.PropertyChanged += OnChanged;
        }
        else
        {
            _choice.PropertyChanged -= OnChanged;
            _recent.PropertyChanged -= OnChanged;
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IGlowColorChoice.GlowColor) or nameof(IRecentColors.RecentColors))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        // In the same row of swatches as the others, so they wrap one by one where the room ends.
        foreach (var old in _recentSwatches)
        {
            _swatches.Children.Remove(old);
        }
        _recentSwatches.Clear();
        foreach (var color in _recent.RecentColors)
        {
            var swatch = Swatch(color, $"Recent: {color}");
            _swatches.Children.Insert(_presetCount + _recentSwatches.Count, swatch);
            _recentSwatches.Add(swatch);
        }
        _current.Background = BrushOf(_choice.GlowColor);
        _current.ToolTip = _choice.GlowColor;
    }

    private static Brush BrushOf(string color) =>
        AlertColor.TryParse(color, out var parsed)
            ? new SolidColorBrush(Color.FromRgb(parsed.R, parsed.G, parsed.B))
            : Brushes.Transparent;

    /// <summary>A round button showing its colour; clicking picks it.</summary>
    private Button Swatch(string color, string tip)
    {
        var circle = new FrameworkElementFactory(typeof(Border));
        circle.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        circle.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        circle.SetValue(Border.BorderBrushProperty, Brushes.Gray);
        circle.SetBinding(Border.BackgroundProperty, new Binding(nameof(Button.Background)) { RelativeSource = RelativeSource.TemplatedParent });
        var button = new Button
        {
            Width = 20,
            Height = 20,
            Margin = new Thickness(2),
            Background = BrushOf(color),
            ToolTip = tip,
            Tag = color,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = circle },
        };
        button.Click += (_, _) => _choice.GlowColor = color;
        return button;
    }

    /// <summary>Opens the colour picker under the button; the colour it ends on joins the recent ones.</summary>
    private void OpenPicker(Button button)
    {
        var picker = new ColorPicker();
        if (AlertColor.TryParse(_choice.GlowColor, out var current))
        {
            picker.Show(current);
        }
        string? picked = null;
        picker.Picked += color => _choice.GlowColor = picked = color;
        var box = new Border { Child = picker, Padding = new Thickness(10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        box.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        box.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
        var popup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = box,
        };
        picker.Done += () => popup.IsOpen = false;
        popup.Closed += (_, _) =>
        {
            if (picked is not null)
            {
                _recent.RememberColor(picked);
            }
        };
        popup.IsOpen = true;
    }
}
