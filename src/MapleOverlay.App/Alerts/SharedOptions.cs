using System.ComponentModel;
using System.Globalization;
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
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace MapleOverlay.App.Alerts;

/// <summary>One thing's own alert sound: the file (chosen or built in), a play button and the volume.</summary>
internal sealed class SoundOptionsView : StackPanel
{
    public SoundOptionsView(ISoundChoice choice, ISoundService sound)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(sound);
        DataContext = choice;

        var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(ISoundChoice.SoundPath))
        {
            Converter = new FileName(),
            TargetNullValue = "Built-in",
        });
        var choose = new Button { Content = "Choose file", Margin = new Thickness(0, 0, 6, 0) };
        choose.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = "Sound files (*.wav;*.mp3)|*.wav;*.mp3|All files|*.*", Title = "Choose an alert sound" };
            if (dialog.ShowDialog() == true)
            {
                choice.SoundPath = dialog.FileName;
            }
        };
        var builtIn = new Button { Content = "Built-in", Margin = new Thickness(0, 0, 6, 0) };
        builtIn.Click += (_, _) => choice.SoundPath = null;
        var play = new Button { Content = "▶", ToolTip = "Play it" };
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

        name.SetBinding(ToolTipProperty, new Binding(nameof(ISoundChoice.SoundPath)));
        // The file name has its own line, so it keeps room at the smallest window; the buttons wrap under it.
        builtIn.Margin = new Thickness(0, 0, 6, 4);
        choose.Margin = new Thickness(0, 0, 6, 4);
        play.Margin = new Thickness(0, 0, 0, 4);
        var buttons = new WrapPanel { Children = { choose, builtIn, play } };
        var caption = new TextBlock { Text = "Sound", Width = 90, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(caption, Dock.Left);
        var fileRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4), Children = { caption, name } };

        var percent = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        percent.SetBinding(TextBlock.TextProperty, new Binding(nameof(ISoundChoice.SoundVolume)) { StringFormat = "P0" });
        DockPanel.SetDock(percent, Dock.Right);
        var slider = new Slider
        {
            Minimum = 0,
            Maximum = 1,
            TickFrequency = 0.01,
            IsSnapToTickEnabled = true,
            SmallChange = 0.01,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.SetBinding(RangeBase.ValueProperty, new Binding(nameof(ISoundChoice.SoundVolume)) { Mode = BindingMode.TwoWay });
        var label = new TextBlock { Text = "Volume", Width = 90, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(label, Dock.Left);
        var volumeRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { label, percent, slider } };
        if (!AppTheme.IsCompact)
        {
            Children.Add(fileRow);
            Children.Add(buttons);
            Children.Add(volumeRow);
            return;
        }

        // Compact: what plays (the file and its buttons) on the left, the volume on the right, so the tab is two short rows.
        caption.Width = 48;
        label.Width = 56;
        volumeRow.Margin = new Thickness(0, 4, 0, 0);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new StackPanel { Margin = new Thickness(0, 0, 12, 0), Children = { fileRow, buttons } };
        Grid.SetColumn(volumeRow, 1);
        volumeRow.Margin = new Thickness(12, 4, 0, 0);
        grid.Children.Add(left);
        grid.Children.Add(volumeRow);
        Children.Add(grid);
    }

    private sealed class FileName : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is string path ? Path.GetFileName(path) : "Built-in";

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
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
