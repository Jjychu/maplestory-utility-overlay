using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Theme;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using CheckBox = System.Windows.Controls.CheckBox;
using Orientation = System.Windows.Controls.Orientation;
using RadioButton = System.Windows.Controls.RadioButton;
using TextBox = System.Windows.Controls.TextBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// One thing's screen glow: a timeline of its layers that is edited by dragging it, and under it what the picked layer
/// (layer 1, layer 2 or the plain glow) looks like: its opacity shape, its pattern and colour, and a small screen to set
/// where it sits. "Exact values" has the same settings as sliders and numbers. The same panel on every page that has a
/// screen glow.
/// </summary>
internal sealed class ScreenGlowOptionsView : StackPanel
{
    private const double Label = 88;
    private const double ShortLabel = 56;

    private readonly IScreenGlowChoice _choice;
    private readonly ScreenGlowOptions? _second;
    private readonly ScreenGlowTimeline _timeline = new();
    private readonly RadioButton[] _tabs = [Tab("Layer 1"), Tab("Layer 2"), Tab("Glow")];
    private readonly TextBlock _cost = new() { Text = "Two moving layers use about twice the CPU.", Margin = new Thickness(0, 0, 0, 6) };
    private readonly CheckBox[] _uses = [Use("Layer 1"), Use("Layer 2"), Use("Glow")];
    private readonly TextBlock _off = new() { Text = "Off. Tick its box to use it.", Margin = new Thickness(0, 0, 0, 6) };
    private readonly WrapPanel _cells = new();
    private readonly ComboBox _pattern = new() { Width = 134 };
    private readonly System.Collections.ObjectModel.ObservableCollection<PatternChoice> _patterns = [];
    private readonly RadioButton[] _motions = [.. ScreenGlowNames.Motions.Select(MotionShape)];
    private readonly ScreenGlowPlacement _placement = new() { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 12, 6) };
    private readonly Slider _bar = Slide(ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent, 1);
    private readonly CheckBox _repeat = new() { Content = "Loop", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _pace = Slide(ScreenGlowLimits.MinPatternSpeed, ScreenGlowLimits.MaxPatternSpeed, 5);
    private readonly Slider _strength = Slide(ScreenGlowLimits.MinIntensity, ScreenGlowLimits.MaxIntensity, 0.05);
    private readonly Slider _speed = Slide(ScreenGlowLimits.MinMotionSpeed, ScreenGlowLimits.MaxMotionSpeed, 5);
    private readonly Slider _ramp = Slide(ScreenGlowLimits.MinRampMilliseconds, ScreenGlowLimits.MaxRampMilliseconds, 100);
    private readonly TextBlock _barText = Value(40);
    private readonly Slider _size = Slide(ScreenGlowLimits.MinSizePercent, ScreenGlowLimits.MaxSizePercent, 5);
    private readonly TextBlock _sizeText = Value(40);
    private readonly DockPanel _sizeRow;
    private readonly CheckBox[] _sides = [Corner("Top", "Top side"), Corner("Right", "Right side"), Corner("Bottom", "Bottom side"), Corner("Left", "Left side")];
    private readonly DockPanel _sideRow;
    private readonly TextBlock _paceText = Value(40);
    private readonly TextBlock _strengthText = Value(40);
    private readonly TextBlock _speedText = Value(40);
    private readonly TextBlock _rampText = Value(40);
    private readonly TextBox _lead = Number("Start early, in seconds");
    private readonly TextBox _stays = Number("Stays, in seconds");
    private readonly TextBox _fadeIn = Number("Fade in, in milliseconds");
    private readonly TextBox _fadeOut = Number("Fade out, in milliseconds");
    private readonly DockPanel _barRow;
    private readonly CheckBox[] _corners = [Corner("◤", "Top left"), Corner("◥", "Top right"), Corner("◢", "Bottom right"), Corner("◣", "Bottom left")];
    private readonly DockPanel _cornerRow;
    private readonly DockPanel _paceRow;
    private readonly DockPanel _speedRow;
    private readonly DockPanel _rampRow;
    private readonly StackPanel[] _names = new StackPanel[ScreenGlowTimeline.Lanes];
    private readonly FrameworkElement _leadBox;
    private readonly StackPanel _layer = new();
    private readonly HashSet<Slider> _moving = [];
    private ColorOptionsView? _colour;
    private IScreenGlowChoice? _colourOf;
    private readonly IRecentColors _recent;
    private int _tab;
    private bool? _listsBasics;
    private bool _filling;

    private readonly ScreenEffectPresets? _presets;
    private readonly ComboBox _preset = new() { Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _presetMenu = new() { Content = "Manage\u2026", Margin = new Thickness(6, 0, 0, 0), ToolTip = "Save over, rename or delete your presets" };

    public ScreenGlowOptionsView(IScreenGlowChoice choice, IRecentColors recent, ScreenEffectPresets? presets = null)
    {
        _choice = choice ?? throw new ArgumentNullException(nameof(choice));
        _recent = recent ?? throw new ArgumentNullException(nameof(recent));
        _presets = presets;
        _second = choice.Second;
        _tab = ScreenGlowLimits.IsBasic(choice.Pattern) ? GlowTab : 0;

        _timeline.Picked += lane =>
        {
            Pick(lane);
            if (Layer is null && _uses[lane].IsEnabled)
            {
                Use(true);
            }
        };
        _timeline.Edited += Refresh;
        _placement.Edited += Refresh;
        // Only while on screen: the event outlives this view.
        Loaded += (_, _) =>
        {
            FlashService.BorderShown -= OnBorderShown;
            FlashService.BorderShown += OnBorderShown;
        };
        Unloaded += (_, _) => FlashService.BorderShown -= OnBorderShown;
        for (var i = 0; i < _tabs.Length; i++)
        {
            var tab = i;
            _tabs[i].Click += (_, _) => Pick(tab);
        }
        _cost.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        for (var i = 0; i < _uses.Length; i++)
        {
            var row = i;
            _uses[i].Click += (_, _) =>
            {
                var on = _uses[row].IsChecked == true;
                Pick(row);
                Use(on);
            };
        }
        _off.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _pattern.ItemsSource = _patterns;
        EffectFilter.Attach(_pattern, item => item is PatternChoice c && HiddenEffects.IsHidden(c.Pattern),
            item => item is PatternChoice c ? ScreenGlowNames.Group(c.Pattern) : "");
        _pattern.SelectionChanged += (_, _) =>
        {
            if (!_filling && Layer is { } layer && _pattern.SelectedItem is PatternChoice { Pattern: var chosen })
            {
                layer.Pattern = chosen;
                Refresh();
            }
        };
        foreach (var shape in _motions)
        {
            shape.Click += (_, _) =>
            {
                if (Layer is { } layer)
                {
                    layer.Motion = (ScreenGlowMotion)shape.Tag;
                    Refresh();
                }
            };
        }
        Rested(_strength, (l, v) => l.Intensity = v, () => _strengthText.Text = Percent(_strength.Value * 100));
        Rested(_pace, (l, v) => l.PatternSpeed = (int)v, () => _paceText.Text = Percent(_pace.Value));
        Rested(_speed, (l, v) => l.MotionSpeed = (int)v, () => _speedText.Text = Percent(_speed.Value));
        Rested(_ramp, (l, v) => l.RampMilliseconds = (int)v, () => _rampText.Text = $"{_ramp.Value / 1000.0:0.0} s");
        Rested(_bar, (l, v) => l.BarPercent = (int)v, () => _barText.Text = Percent(_bar.Value));
        _pace.ToolTip = "How fast the pattern itself moves or builds up.";
        Rested(_size, (l, v) => l.SizePercent = (int)v, () => _sizeText.Text = Percent(_size.Value));
        _size.ToolTip = "How thick or deep it is.";
        _speed.ToolTip = "How fast the transparency change repeats.";
        _ramp.ToolTip = "How long the ramp takes.";
        _repeat.ToolTip = "Ticked: it builds up, goes and starts over. Not ticked: it builds up once and stays.";
        _repeat.Click += (_, _) =>
        {
            if (Layer is { } layer)
            {
                layer.Repeat = _repeat.IsChecked == true;
            }
        };
        _lead.ToolTip = "Show this layer this many seconds before it is ready. 0: when it is ready.";
        _stays.ToolTip = "How long this layer lasts at most. Where something can end it early (using the skill), that ends it.";
        _fadeIn.ToolTip = "How long this layer takes to come up, in milliseconds. 0: at once.";
        _fadeOut.ToolTip = "How long this layer takes to fade out, in milliseconds. 0: gone at once. When it ends on its own, the fade takes at most three quarters of \"Stays\".";
        Typed(_lead, 1, (l, v) => l.LeadSeconds = (int)Math.Round(v));
        Typed(_stays, 0.5, (l, v) => l.Milliseconds = (int)Math.Round(v * 1000));
        Typed(_fadeIn, 100, (l, v) => l.FadeInMilliseconds = (int)Math.Round(v));
        Typed(_fadeOut, 100, (l, v) => l.FadeMilliseconds = (int)Math.Round(v));

        // Each row of the timeline has its on/off box and its name beside it; the name picks the row's settings.
        var names = new StackPanel();
        for (var i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].Width = 74;
            _tabs[i].Height = 22;
            _names[i] = new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 4, ScreenGlowTimeline.Gap),
                Children = { _uses[i], _tabs[i] },
            };
            names.Children.Add(_names[i]);
        }
        if (_presets is not null)
        {
            Children.Add(PresetRow());
        }
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        DockPanel.SetDock(names, Dock.Left);
        top.Children.Add(names);
        top.Children.Add(_timeline);
        Children.Add(top);
        Children.Add(_cost);
        Children.Add(_off);

        var hint = new TextBlock { Text = "Drag the ends, the dots, the dashed line and the marks under it.", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _layer.Children.Add(hint);
        var shapes = new WrapPanel();
        foreach (var shape in _motions)
        {
            shapes.Children.Add(shape);
        }
        _layer.Children.Add(Row("Opacity", shapes, null));
        var look = new DockPanel();
        DockPanel.SetDock(_placement, Dock.Left);
        look.Children.Add(_placement);
        look.Children.Add(new StackPanel
        {
            Children = { Row("Pattern", new WrapPanel { Children = { _pattern, _repeat } }, null, ShortLabel), _colourHost },
        });
        _layer.Children.Add(look);

        _barRow = Row("Bar size", _bar, _barText);
        _bar.ToolTip = "How far each bar reaches in, as a share of the screen's height";
        _cells.Children.Add(_barRow);
        // In reading order; the boxes' places in the list are their bits.
        var corners = new WrapPanel();
        foreach (var i in new[] { 0, 1, 3, 2 })
        {
            var bit = 1 << i;
            _corners[i].Click += (_, _) =>
            {
                if (Layer is { } layer)
                {
                    layer.Corners ^= bit;
                    Refresh(); // the last one stays ticked
                }
            };
            corners.Children.Add(_corners[i]);
        }
        _cornerRow = Row("Corners", corners, null);
        _cells.Children.Add(_cornerRow);
        var sides = new WrapPanel();
        foreach (var i in new[] { 0, 2, 3, 1 }) // Top, Bottom, Left, Right
        {
            var bit = 1 << i;
            _sides[i].Click += (_, _) =>
            {
                if (Layer is { } layer)
                {
                    layer.Sides ^= bit;
                    Refresh(); // the last one stays ticked
                }
            };
            sides.Children.Add(_sides[i]);
        }
        _sideRow = Row("Sides", sides, null);
        _cells.Children.Add(_sideRow);
        _sizeRow = Row("Size", _size, _sizeText);
        _cells.Children.Add(_sizeRow);
        _paceRow = Row("Pattern speed", _pace, _paceText);
        _cells.Children.Add(_paceRow);
        _cells.Children.Add(Row("Strength", _strength, _strengthText));
        _speedRow = Row("Cycle speed", _speed, _speedText);
        _rampRow = Row("Ramp time", _ramp, _rampText);
        _cells.Children.Add(_speedRow);
        _cells.Children.Add(_rampRow);
        // Two settings to a line where there is room for both.
        _cells.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged)
            {
                return;
            }
            var two = e.NewSize.Width >= 500;
            foreach (var cell in _cells.Children.OfType<FrameworkElement>())
            {
                cell.Width = Math.Floor(two ? e.NewSize.Width / 2 : e.NewSize.Width);
                cell.Margin = new Thickness(0, 0, two ? 8 : 0, 0);
                cell.Width -= cell.Margin.Right;
            }
        };
        var timing = new UniformGrid { Rows = 1 };
        _leadBox = Field("Start early (s)", _lead);
        timing.Children.Add(_leadBox);
        timing.Children.Add(Field("Stays (s)", _stays));
        timing.Children.Add(Field("Fade in (ms)", _fadeIn));
        timing.Children.Add(Field("Fade out (ms)", _fadeOut));
        // The same settings to type or step through, for an exact value or without a mouse.
        var exact = new Expander
        {
            Header = "Exact values", Margin = new Thickness(0, 2, 0, 0),
            Content = new StackPanel { Children = { _cells, Row("Timing", timing, null) } },
        };
        exact.SetResourceReference(StyleProperty, "SubExpander");
        _layer.Children.Add(exact);
        Children.Add(_layer);

        Loaded += (_, _) =>
        {
            Subscribe(true);
            FillPresets(); // another panel may have saved or removed one
            Refresh();
        };
        Unloaded += (_, _) => Subscribe(false);
        Refresh();
    }

    private readonly ContentControl _colourHost = new() { Focusable = false };

    internal const int GlowTab = 2;

    /// <summary>The layer the open tab edits, or null when that tab has none.</summary>
    private IScreenGlowChoice? Layer => LayerOf(_tab);

    /// <summary>The first layer and those switched on besides it.</summary>
    private List<IScreenGlowChoice> Active()
    {
        List<IScreenGlowChoice> active = [_choice];
        active.AddRange(new[] { _second, _second?.Third }.Where(l => l is { Enabled: true })!);
        return active;
    }

    // Layer 1 and 2 are the patterned layers in the order they are kept; the Glow tab is the plain one.
    private IScreenGlowChoice? LayerOf(int tab) => Active()
        .Where(l => ScreenGlowLimits.IsBasic(l.Pattern) == (tab == GlowTab))
        .ElementAtOrDefault(tab == GlowTab ? 0 : tab);

    internal void Pick(int tab)
    {
        CommitTyped();
        _tab = tab;
        Refresh();
    }

    /// <summary>Switches the open tab's layer on or off. A glow keeps at least one; taking the first away moves another into its place.</summary>
    internal void Use(bool on)
    {
        if (_second is null)
        {
            return;
        }
        if (on && Layer is null && !(_tab == 1 && LayerOf(0) is null))
        {
            var basic = _tab == GlowTab;
            var free = new[] { _second, _second.EnsureThird() }.Where(l => !l.Enabled)
                .OrderByDescending(l => ScreenGlowLimits.IsBasic(l.Pattern) == basic).FirstOrDefault();
            if (free is not null)
            {
                if (ScreenGlowLimits.IsBasic(free.Pattern) != basic)
                {
                    free.Pattern = basic ? ScreenGlowPattern.Edges : ScreenGlowPattern.Rain;
                }
                free.Enabled = true;
            }
        }
        else if (!on && Layer is ScreenGlowOptions extra && !ReferenceEquals(extra, _choice))
        {
            extra.Enabled = false;
        }
        else if (!on && ReferenceEquals(Layer, _choice) && Active().ElementAtOrDefault(1) is ScreenGlowOptions next)
        {
            _filling = true; // one change at a time would show a half-moved layer
            var moved = next.Clone();
            next.Enabled = false;
            ScreenGlowLimits.CopyLayer(moved, _choice);
            _filling = false;
        }
        Refresh();
    }

    private DockPanel PresetRow()
    {
        System.Windows.Automation.AutomationProperties.SetName(_preset, "Screen effect preset");
        System.Windows.Automation.AutomationProperties.SetName(_presetMenu, "Manage screen effect presets");
        _preset.ToolTip = "Pick a preset to copy all of its settings here. Changing them afterwards leaves the preset as it is.";
        _preset.SelectionChanged += (_, _) =>
        {
            if (!_filling && _preset.SelectedItem is ComboBoxItem { Tag: ScreenEffectPreset chosen })
            {
                ApplyPreset(chosen);
            }
        };
        var save = new Button { Content = "Save as\u2026", ToolTip = "Save these settings as a preset of your own." };
        save.Click += (_, _) =>
        {
            CommitTyped();
            if (NameDialog.Ask("Save screen effect preset", "", ScreenEffectPreset.MaxNameLength) is { } name)
            {
                SavePreset(name);
            }
        };
        _presetMenu.Click += (_, _) => ManagePresets();
        FillPresets();
        // One line that never wraps: the box takes the room left, whatever the length of the names in it.
        var line = new Grid();
        foreach (var (control, width) in new (FrameworkElement, GridLength)[]
                 { (_preset, new(1, GridUnitType.Star)), (save, GridLength.Auto), (_presetMenu, GridLength.Auto) })
        {
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            Grid.SetColumn(control, line.ColumnDefinitions.Count - 1);
            line.Children.Add(control);
        }
        return Row("Preset", line, null);
    }

    /// <summary>Copies <paramref name="preset"/> into the choice and shows its first layer.</summary>
    internal void ApplyPreset(ScreenEffectPreset preset)
    {
        CommitTyped();
        _filling = true; // one change at a time would show a half-applied preset
        preset.ApplyTo(_choice);
        _filling = false;
        _tab = ScreenGlowLimits.IsBasic(_choice.Pattern) ? GlowTab : 0;
        Refresh();
    }

    private void SavePreset(string name)
    {
        if (_presets!.Save(name, _choice))
        {
            FillPresets();
            return;
        }
        var why = _presets.ReadyMade.Any(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? "A ready-made preset has that name. Choose another."
            : $"You can keep {ScreenEffectPresets.MaxOwn} presets. Delete one first.";
        AppDialog.Tell("Save screen effect preset", why);
    }

    private void ManagePresets()
    {
        CommitTyped();
        var dialog = new PresetManagerDialog(_presets!, SavePreset);
        if (Window.GetWindow(this) is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        dialog.ShowDialog();
        FillPresets();
    }

    private void FillPresets()
    {
        if (_presets is null)
        {
            return;
        }
        var filling = _filling;
        _filling = true;
        _preset.Items.Clear();
        foreach (var preset in _presets.Own.Reverse().Concat(_presets.ReadyMade)) // the player's own first, newest on top
        {
            _preset.Items.Add(new ComboBoxItem { Content = new TextBlock { Text = preset.Name }, Tag = preset });
        }
        _preset.IsEnabled = _preset.Items.Count > 0;
        SelectPreset();
        _filling = filling;
    }

    internal IReadOnlyList<string> PresetNames => [.. _preset.Items.OfType<ComboBoxItem>().Select(i => ((ScreenEffectPreset)i.Tag).Name)];

    // The box names the preset the settings match, and nothing once they differ from every one.
    private void SelectPreset() => _preset.SelectedItem =
        _preset.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is ScreenEffectPreset preset && preset.Matches(_choice));

    private void Subscribe(bool on)
    {
        _choice.PropertyChanged -= OnChanged;
        if (_second is not null)
        {
            _second.PropertyChanged -= OnChanged;
        }
        if (on)
        {
            _choice.PropertyChanged += OnChanged;
            if (_second is not null)
            {
                _second.PropertyChanged += OnChanged;
            }
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_filling)
        {
            Refresh();
        }
    }

    private static string Percent(double value) => $"{(int)Math.Round(value)}%";

    // The value shows at every step; the setting changes once the slider rests (each step would rewrite the settings file).
    private void Rested(Slider slider, Action<IScreenGlowChoice, double> apply, Action show)
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        IScreenGlowChoice? moved = null;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _moving.Remove(slider);
            if (moved is not null)
            {
                apply(moved, slider.Value);
            }
        };
        slider.ValueChanged += (_, _) =>
        {
            if (_filling)
            {
                return;
            }
            show();
            moved = Layer; // the tab may change before it rests
            _moving.Add(slider);
            timer.Stop();
            timer.Start();
        };
    }

    private readonly List<Action> _commits = [];

    private void CommitTyped() => _commits.ForEach(commit => commit());

    // A number is taken when the box is left or Enter pressed; the arrow keys step it. What isn't a number is put back.
    private void Typed(TextBox box, double step, Action<IScreenGlowChoice, double> apply)
    {
        var edited = false;
        void Commit()
        {
            if (!edited || Layer is not { } layer)
            {
                return;
            }
            edited = false;
            if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) && double.IsFinite(value))
            {
                apply(layer, Math.Clamp(value, 0, 1_000_000));
            }
            Refresh();
        }
        _commits.Add(Commit);
        box.TextChanged += (_, _) => edited |= !_filling;
        box.LostKeyboardFocus += (_, _) => Commit();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key is Key.Up or Key.Down && double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value))
            {
                box.Text = Math.Max(0, value + (e.Key == Key.Up ? step : -step)).ToString("0.###", CultureInfo.CurrentCulture);
                Commit();
                e.Handled = true;
            }
        };
    }

    private void Refresh()
    {
        _filling = true;
        SelectPreset();
        var layer = Layer;
        for (var i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].IsChecked = i == _tab;
        }
        for (var i = 0; i < _uses.Length; i++)
        {
            var on = LayerOf(i) is not null;
            var needsFirst = i == 1 && LayerOf(0) is null;
            _uses[i].IsChecked = on;
            _uses[i].IsEnabled = _second is not null && (on ? Active().Count > 1 : !needsFirst);
            _uses[i].ToolTip = _uses[i].IsEnabled ? null : needsFirst ? "Use Layer 1 first." : "A screen effect has at least one layer.";
            _uses[i].Visibility = _second is null ? Visibility.Collapsed : Visibility.Visible;
        }
        _cost.Visibility = new[] { LayerOf(0), LayerOf(1) }.All(l => l is not null && (!ScreenGlowLimits.CanRepeat(l.Pattern) || l.Repeat))
            ? Visibility.Visible : Visibility.Collapsed;
        _off.Visibility = layer is null ? Visibility.Visible : Visibility.Collapsed;
        _layer.Visibility = layer is null ? Visibility.Collapsed : Visibility.Visible;
        for (var i = 0; i < _names.Length; i++)
        {
            _names[i].Height = ScreenGlowTimeline.LaneHeight(LayerOf(i) is not null);
        }
        _timeline.Show([LayerOf(0), LayerOf(1), LayerOf(GlowTab)], _choice.HasLead, _tab,
            [.. _uses.Select((box, i) => box.IsEnabled ? "Click to add" : i == 1 && LayerOf(0) is null ? "Use Layer 1 first" : "")]);
        _placement.Show(layer);
        if (layer is null)
        {
            _filling = false;
            return;
        }
        FillPatterns();
        _pattern.SelectedItem = _pattern.Items.OfType<PatternChoice>().FirstOrDefault(c => c.Pattern == layer.Pattern);
        foreach (var shape in _motions)
        {
            shape.IsChecked = (ScreenGlowMotion)shape.Tag == layer.Motion;
        }
        if (!ReferenceEquals(_colourOf, layer))
        {
            _colourOf = layer;
            _colour = new ColorOptionsView(layer, _recent, ShortLabel);
            _colourHost.Content = _colour;
        }
        // A slider the player is still moving keeps its place: another change must not pull it back to the saved value.
        Show(_strength, layer.Intensity, _strengthText, Percent(layer.Intensity * 100));
        Show(_pace, layer.PatternSpeed, _paceText, Percent(layer.PatternSpeed));
        Show(_speed, layer.MotionSpeed, _speedText, Percent(layer.MotionSpeed));
        Show(_ramp, layer.RampMilliseconds, _rampText, $"{layer.RampMilliseconds / 1000.0:0.0} s");
        Show(_bar, layer.BarPercent, _barText, Percent(layer.BarPercent));
        Show(_size, layer.SizePercent, _sizeText, Percent(layer.SizePercent));
        for (var i = 0; i < _sides.Length; i++)
        {
            _sides[i].IsChecked = (layer.Sides & (1 << i)) != 0;
        }
        _lead.Text = layer.LeadSeconds.ToString(CultureInfo.CurrentCulture);
        _stays.Text = (layer.Milliseconds / 1000.0).ToString("0.###", CultureInfo.CurrentCulture);
        _fadeIn.Text = layer.FadeInMilliseconds.ToString(CultureInfo.CurrentCulture);
        _fadeOut.Text = layer.FadeMilliseconds.ToString(CultureInfo.CurrentCulture);
        _repeat.IsChecked = layer.Repeat;
        for (var i = 0; i < _corners.Length; i++)
        {
            _corners[i].IsChecked = (layer.Corners & (1 << i)) != 0;
        }
        _filling = false;
        _leadBox.Visibility = _choice.HasLead ? Visibility.Visible : Visibility.Collapsed;
        _paceRow.Visibility = ScreenGlowLimits.Moves(layer.Pattern) ? Visibility.Visible : Visibility.Collapsed;
        _speedRow.Visibility = ScreenGlowMotions.Repeats(layer.Motion) ? Visibility.Visible : Visibility.Collapsed;
        _rampRow.Visibility = ScreenGlowMotions.IsRamp(layer.Motion) ? Visibility.Visible : Visibility.Collapsed;
        _cornerRow.Visibility = ScreenGlowLimits.HasCorners(layer.Pattern) ? Visibility.Visible : Visibility.Collapsed;
        _sideRow.Visibility = ScreenGlowLimits.HasSides(layer.Pattern) ? Visibility.Visible : Visibility.Collapsed;
        _sizeRow.Visibility = ScreenGlowLimits.HasSize(layer.Pattern) ? Visibility.Visible : Visibility.Collapsed;
        _barRow.Visibility = layer.Pattern == ScreenGlowPattern.CinemaBars ? Visibility.Visible : Visibility.Collapsed;
        _repeat.Visibility = ScreenGlowLimits.CanRepeat(layer.Pattern) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Runs the timeline's line when one of the layers shown here starts, from where that layer starts.</summary>
    internal void OnBorderShown(AlertColor color, ScreenGlowPattern pattern)
    {
        if (!IsVisible)
        {
            return;
        }
        foreach (var layer in new[] { LayerOf(0), LayerOf(1), LayerOf(GlowTab) })
        {
            if (layer is not null && layer.Pattern == pattern && AlertColor.ParseOr(layer.GlowColor, AlertColor.DefaultGlow) == color)
            {
                _timeline.Play(_choice.HasLead ? layer.LeadSeconds : 0);
                return;
            }
        }
    }

    private void FillPatterns()
    {
        var basics = _tab == GlowTab;
        if (_listsBasics == basics)
        {
            return;
        }
        _listsBasics = basics;
        _patterns.Clear();
        // A screen glow with no second layer to set has one list of everything.
        foreach (var pattern in ScreenGlowNames.Patterns.Where(p => _second is null || ScreenGlowLimits.IsBasic(p) == basics))
        {
            _patterns.Add(new PatternChoice(pattern, ScreenGlowNames.Pattern(pattern)));
        }
    }

    // A row of data, not a ready-made ComboBoxItem: a list only puts headings over data.
    internal sealed record PatternChoice(ScreenGlowPattern Pattern, string Name)
    {
        public override string ToString() => Name;
    }

    private void Show(Slider slider, double value, TextBlock text, string shown)
    {
        if (_moving.Contains(slider))
        {
            return;
        }
        slider.Value = value;
        text.Text = shown;
    }

    private static RadioButton Tab(string text)
    {
        // The name shrinks to fit its button rather than wrapping or being cut off, whatever the text size.
        var name = new TextBlock { Text = text, TextWrapping = TextWrapping.NoWrap, Margin = default, Padding = default };
        var tab = new RadioButton { Content = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = name } };
        System.Windows.Automation.AutomationProperties.SetName(tab, text);
        tab.SetResourceReference(StyleProperty, "SmallSegment");
        return tab;
    }

    // A small drawing of how the opacity goes, to pick it by its shape.
    private static RadioButton MotionShape(ScreenGlowMotion motion)
    {
        var sample = new ScreenGlowOptions { Motion = motion, Intensity = 1, Milliseconds = 4000, FadeInMilliseconds = 300, FadeMilliseconds = 400, RampMilliseconds = 3000 };
        var line = new System.Windows.Shapes.Polyline
        {
            Points = [.. ScreenGlowTimeline.Curve(sample, 0).Select(p => new System.Windows.Point(p.At * 6, 14 - 12 * p.Level))],
            Width = 24, Height = 16, StrokeThickness = 1.3, StrokeLineJoin = System.Windows.Media.PenLineJoin.Round,
        };
        var name = ScreenGlowNames.Motion(motion);
        var button = new RadioButton { Content = line, Tag = motion, Height = 24, ToolTip = name, Margin = new Thickness(0, 0, 0, 4) };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.SetResourceReference(StyleProperty, "SmallSegment");
        line.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(RadioButton.Foreground)) { Source = button });
        return button;
    }

    private static CheckBox Corner(string mark, string name)
    {
        var box = new CheckBox { Content = mark, ToolTip = name, Margin = new Thickness(0, 0, 4, 0) };
        box.SetResourceReference(StyleProperty, "Chip");
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        return box;
    }

    private static CheckBox Use(string name)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Use " + name);
        return box;
    }

    private static TextBox Number(string name)
    {
        var box = new TextBox { Margin = new Thickness(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        return box;
    }

    private static StackPanel Field(string label, TextBox box)
    {
        var caption = new TextBlock { Text = label, FontSize = 11 };
        caption.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return new StackPanel { Children = { caption, box } };
    }

    private static Slider Slide(double min, double max, double step) => new()
    {
        Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };

    private static TextBlock Value(double width) =>
        new() { Width = width, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

    private static DockPanel Row(string label, FrameworkElement control, TextBlock? value, double width = Label)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        var caption = new TextBlock { Text = label, Width = width, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(caption, Dock.Left);
        row.Children.Add(caption);
        if (value is not null)
        {
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
        }
        row.Children.Add(control);
        return row;
    }
}
