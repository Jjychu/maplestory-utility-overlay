using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The colour and opacity of one thing in the graph, with the app's colour controls.</summary>
internal sealed class ColorCard : StackPanel
{
    private readonly GraphOptions _options;
    private readonly Func<GraphColors> _colors;
    private readonly Action _changed;

    /// <param name="colorChoice">Makes the app's colour controls; null where there are none.</param>
    /// <param name="colors">The colours as they are now.</param>
    /// <param name="changed">Called after each change of the options.</param>
    public ColorCard(string key, string name, GraphOptions options, Func<IGlowColorChoice, IRecentColors, object?> colorChoice, Func<GraphColors> colors, Action changed)
    {
        (_options, _colors, _changed) = (options, colors, changed);
        var recent = new Recent(options, changed);
        Build();

        void Build()
        {
            Children.Clear();
            var bar = key == GraphKeys.Bind || GraphKeys.IsBuff(key) ? GraphKeys.Bar(key) : null;
            if (colorChoice(new Choice(this, key), recent) is UIElement choice)
            {
                Children.Add(choice);
            }
            Children.Add(Named(bar is null ? "Opacity" : "Bar Opacity", OpacityBox(options, bar ?? key, $"Opacity of {name}", changed)));
            if (bar is not null)
            {
                Children.Add(Named("Shade Opacity", OpacityBox(options, key, $"Opacity of the shading of {name}", changed)));
            }
            var original = new Button { Content = "Default", ToolTip = "Its colour and opacity as they were at first", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            original.Click += (_, _) =>
            {
                options.Colors.Remove(key);
                options.Opacities.Remove(key);
                options.Opacities.Remove(bar ?? key);
                changed();
                Build();
            };
            Children.Add(original);
        }
    }

    public static SliderBox OpacityBox(GraphOptions options, string key, string name, Action changed)
    {
        var box = new NumberBox { Label = name, Minimum = 1, Maximum = 100, SmallChange = 1, Unit = "%", Value = Math.Round(options.Opacity(key) * 100) };
        box.ValueChanged += (_, _) =>
        {
            options.Opacities[key] = box.Value / 100;
            changed();
        };
        return new SliderBox(box);
    }

    private static DockPanel Named(string text, UIElement control)
    {
        var caption = new TextBlock { Text = text, Width = 88, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(caption, Dock.Left);
        return new DockPanel { Margin = new Thickness(0, 4, 0, 4), Children = { caption, control } };
    }

    /// <summary>The colour of one thing, as the colour controls take it.</summary>
    private sealed class Choice(ColorCard card, string key) : IGlowColorChoice
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string GlowColor
        {
            get => card._colors().Hex(key);
            set
            {
                if (value != GlowColor && AlertColor.TryParse(value, out _))
                {
                    card._options.Colors[key] = value;
                    card._changed();
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlowColor)));
                }
            }
        }
    }

    private sealed class Recent(GraphOptions options, Action changed) : IRecentColors
    {
        private const int Most = 3;

        public event PropertyChangedEventHandler? PropertyChanged;

        public List<string> RecentColors => options.RecentColors;

        public void RememberColor(string color)
        {
            options.RecentColors = [.. options.RecentColors.Where(c => c != color).Prepend(color).Take(Most)];
            changed();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RecentColors)));
        }
    }
}
