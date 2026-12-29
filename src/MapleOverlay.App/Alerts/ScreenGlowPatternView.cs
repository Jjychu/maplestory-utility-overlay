using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The pattern of one screen effect layer and what belongs to it: its speed, size, sides or corners and Loop, each only
/// for a pattern that has it.
/// </summary>
internal sealed class ScreenGlowPatternView : StackPanel
{
    private const double Label = 56;

    private readonly Func<IScreenGlowChoice?> _layer;
    private readonly Action _changed;
    private readonly ComboBox _pattern = new();
    private readonly CheckBox _repeat = new() { Content = "Loop", Margin = new Thickness(Label, 0, 0, 8) };
    private readonly CheckBox[] _corners = [Chip("◤", "Top left"), Chip("◥", "Top right"), Chip("◢", "Bottom right"), Chip("◣", "Bottom left")];
    private readonly CheckBox[] _sides = [Chip("Top", "Top side"), Chip("Right", "Right side"), Chip("Bottom", "Bottom side"), Chip("Left", "Left side")];
    private readonly DockPanel _cornerRow;
    private readonly DockPanel _sideRow;
    private readonly ScreenGlowSlider _pace;
    private readonly ScreenGlowSlider _size;
    private readonly ScreenGlowSlider _bar;
    private bool _filling;

    /// <param name="patterns">What the dropdown lists.</param>
    /// <param name="layer">The layer edited, or null while there is none.</param>
    /// <param name="changed">Called after a change that can show or hide something.</param>
    public ScreenGlowPatternView(IEnumerable<ScreenGlowPattern> patterns, Func<IScreenGlowChoice?> layer, Action changed)
    {
        (_layer, _changed) = (layer, changed);
        // Rows of data, not ready-made ComboBoxItems: a list only puts headings over data.
        _pattern.ItemsSource = patterns.Select(p => new PatternChoice(p, ScreenGlowNames.Pattern(p))).ToList();
        System.Windows.Automation.AutomationProperties.SetName(_pattern, "Pattern");
        EffectFilter.Attach(_pattern, item => item is PatternChoice c && HiddenEffects.IsHidden(c.Pattern),
            item => item is PatternChoice c ? ScreenGlowNames.Group(c.Pattern) : "");
        _pattern.SelectionChanged += (_, _) =>
        {
            if (_pattern.SelectedItem is PatternChoice { Pattern: var chosen })
            {
                Change(l => l.Pattern = chosen);
            }
        };
        _repeat.ToolTip = "Ticked: it builds up, goes and starts over. Not ticked: it builds up once and stays.";
        _repeat.Click += (_, _) => Change(l => l.Repeat = _repeat.IsChecked == true);
        Children.Add(Row("Pattern", _pattern));
        Children.Add(_repeat);

        _pace = new ScreenGlowSlider("Speed", Label, (ScreenGlowLimits.MinPatternSpeed, ScreenGlowLimits.MaxPatternSpeed, 5),
            "How fast the pattern itself moves or builds up.", ScreenGlowSlider.Percent, layer, (l, v) => l.PatternSpeed = (int)v);
        _size = new ScreenGlowSlider("Size", Label, (ScreenGlowLimits.MinSizePercent, ScreenGlowLimits.MaxSizePercent, 5),
            "How thick or deep it is.", ScreenGlowSlider.Percent, layer, (l, v) => l.SizePercent = (int)v);
        _bar = new ScreenGlowSlider("Size", Label, (ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent, 1),
            "How far each bar reaches in, as a share of the screen's height.", ScreenGlowSlider.Percent, layer, (l, v) => l.BarPercent = (int)v);
        // In reading order; the boxes' places in the list are their bits.
        _cornerRow = Row("Corners", Line(new[] { 0, 1, 3, 2 }.Select(i => _corners[i])));
        _sideRow = Row("Sides", Line(new[] { 0, 2, 3, 1 }.Select(i => _sides[i])));
        for (var i = 0; i < 4; i++)
        {
            var bit = 1 << i;
            _corners[i].Click += (_, _) => Change(l => l.Corners = Toggled(l.Corners, bit));
            _sides[i].Click += (_, _) => Change(l => l.Sides = Toggled(l.Sides, bit));
        }
        foreach (var row in new UIElement[] { _pace, _size, _bar, _cornerRow, _sideRow })
        {
            Children.Add(row);
        }
    }

    // The last one stays on.
    private static int Toggled(int parts, int part) => (parts ^ part) is var left and not 0 ? left : parts;

    private void Change(Action<IScreenGlowChoice> change)
    {
        if (!_filling && _layer() is { } layer)
        {
            change(layer);
            _changed();
        }
    }

    public void Commit()
    {
        _pace.Commit();
        _size.Commit();
        _bar.Commit();
    }

    public void Refresh()
    {
        var layer = _layer();
        Visibility = Shown(layer is not null);
        if (layer is null)
        {
            return;
        }
        _filling = true;
        var pattern = layer.Pattern;
        _pattern.SelectedItem = _pattern.Items.OfType<PatternChoice>().FirstOrDefault(c => c.Pattern == pattern);
        _repeat.IsChecked = layer.Repeat;
        for (var i = 0; i < 4; i++)
        {
            _corners[i].IsChecked = (layer.Corners & (1 << i)) != 0;
            _sides[i].IsChecked = (layer.Sides & (1 << i)) != 0;
        }
        _filling = false;
        _pace.Show(layer.PatternSpeed);
        _size.Show(layer.SizePercent);
        _bar.Show(layer.BarPercent);
        _repeat.Visibility = Shown(ScreenGlowLimits.CanRepeat(pattern));
        _pace.Visibility = Shown(ScreenGlowLimits.Moves(pattern));
        _size.Visibility = Shown(ScreenGlowLimits.HasSize(pattern));
        _bar.Visibility = Shown(pattern == ScreenGlowPattern.CinemaBars);
        _cornerRow.Visibility = Shown(ScreenGlowLimits.HasCorners(pattern));
        _sideRow.Visibility = Shown(ScreenGlowLimits.HasSides(pattern));
    }

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private sealed record PatternChoice(ScreenGlowPattern Pattern, string Name)
    {
        public override string ToString() => Name;
    }

    private static DockPanel Row(string label, UIElement control)
    {
        var caption = new TextBlock { Text = label, Width = Label, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(caption, Dock.Left);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { caption, control } };
    }

    private static WrapPanel Line(IEnumerable<UIElement> controls)
    {
        var line = new WrapPanel();
        foreach (var control in controls)
        {
            line.Children.Add(control);
        }
        return line;
    }

    private static CheckBox Chip(string mark, string name)
    {
        var box = new CheckBox { Content = mark, ToolTip = name, Margin = new Thickness(0, 0, 4, 2) };
        box.SetResourceReference(StyleProperty, "Chip");
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        return box;
    }
}
