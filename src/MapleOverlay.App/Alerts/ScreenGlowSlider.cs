using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// One number of a screen effect layer: a name, a slider and its value. The value shows at every step; the setting
/// changes once the slider rests (each step would rewrite the settings file).
/// </summary>
internal sealed class ScreenGlowSlider : DockPanel
{
    private readonly Slider _slider;
    private readonly TextBlock _value = new() { Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Action<IScreenGlowChoice, double> _apply;
    private readonly Func<double, string> _words;
    private IScreenGlowChoice? _moved;
    private bool _filling;

    /// <param name="labelWidth">The room for the name beside the slider, or null to put the name and the value above it.</param>
    public ScreenGlowSlider(
        string name, double? labelWidth, (double Min, double Max, double Step) range, string tip, Func<double, string> words,
        Func<IScreenGlowChoice?> layer, Action<IScreenGlowChoice, double> apply)
    {
        (_apply, _words) = (apply, words);
        Margin = new Thickness(0, 0, 0, 6);
        _slider = new Slider
        {
            Minimum = range.Min, Maximum = range.Max, TickFrequency = range.Step, SmallChange = range.Step, IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center, ToolTip = tip,
        };
        System.Windows.Automation.AutomationProperties.SetName(_slider, name);
        var caption = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
        SetDock(caption, Dock.Left);
        SetDock(_value, Dock.Right);
        if (labelWidth is { } width)
        {
            caption.Width = width;
            Children.Add(caption);
            Children.Add(_value);
        }
        else
        {
            var above = new DockPanel { Margin = new Thickness(0, 0, 0, 2), Children = { caption, _value } };
            _value.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
            SetDock(above, Dock.Top);
            Children.Add(above);
        }
        Children.Add(_slider);
        _rest.Tick += (_, _) => Commit();
        _slider.ValueChanged += (_, _) =>
        {
            _value.Text = _words(_slider.Value);
            if (!_filling)
            {
                _moved = layer();
                _rest.Stop();
                _rest.Start();
            }
        };
    }

    internal static string Percent(double value) => $"{(int)Math.Round(value)}%";

    /// <summary>Shows a saved value. A slider the player is still moving keeps its place.</summary>
    public void Show(double value)
    {
        if (_moved is not null)
        {
            return;
        }
        _filling = true;
        _slider.Value = value;
        _value.Text = _words(value);
        _filling = false;
    }

    /// <summary>Writes a move that has not rested yet, to the layer it was made on.</summary>
    public void Commit()
    {
        _rest.Stop();
        if (_moved is { } layer)
        {
            _moved = null;
            _apply(layer, _slider.Value);
        }
    }
}
