using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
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
/// One thing's screen glow: its layers (layer 1, layer 2 and the plain glow) one under another, each with its place on the
/// timeline and, under it, its pattern and what belongs to that; and a side bar with every other setting of the picked
/// layer. The same panel on every page that has a screen glow.
/// </summary>
internal sealed class ScreenGlowOptionsView : StackPanel
{
    private const double Label = 80;
    private const double NarrowSide = 170;
    private const double WideSide = 250;

    /// <summary>The narrowest the layers and the side bar fit beside each other; under it the bar goes below them.</summary>
    internal const double SideBySideFrom = 370;

    private readonly IScreenGlowChoice _choice;
    private readonly ScreenGlowOptions? _second;
    private readonly ScreenGlowTimeline[] _lanes = [new(), new(), new()];
    private readonly ScreenGlowTimeline.Ruler _ruler = new();
    private readonly ScreenGlowPatternView[] _patterns = new ScreenGlowPatternView[3];
    private readonly Border[] _blocks = new Border[3];
    private readonly TextBlock _sideTitle = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
    private readonly RadioButton[] _tabs = [Tab("Layer 1"), Tab("Layer 2"), Tab("Glow")];
    private readonly TextBlock _cost = new() { Text = "Two moving layers use about twice the CPU.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly CheckBox[] _uses = [Use("Layer 1"), Use("Layer 2"), Use("Glow")];
    private readonly TextBlock _off = new() { Text = "Off. Tick its box to use it.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly ComboBox _motion = new();
    private readonly ScreenGlowSlider _strength;
    private readonly ScreenGlowSlider _speed;
    private readonly ScreenGlowSlider _ramp;
    private readonly TextBox _lead = Number("Start early, in seconds");
    private readonly TextBox _stays = Number("Stays, in seconds");
    private readonly TextBox _fadeIn = Number("Fade in, in milliseconds");
    private readonly TextBox _fadeOut = Number("Fade out, in milliseconds");
    private readonly FrameworkElement _leadBox;
    private readonly StackPanel _layer = new();
    private ColorOptionsView? _colour;
    private IScreenGlowChoice? _colourOf;
    private readonly IRecentColors _recent;
    private int _tab;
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
        foreach (var motion in ScreenGlowNames.Motions)
        {
            _motion.Items.Add(new ComboBoxItem { Content = ScreenGlowNames.Motion(motion), Tag = motion });
        }
        _motion.ToolTip = "How its transparency changes while it is up: holding steady, breathing, beating, swelling and snapping, wandering or building up.";
        _motion.SelectionChanged += (_, _) =>
        {
            if (!_filling && Layer is { } layer && _motion.SelectedItem is ComboBoxItem { Tag: ScreenGlowMotion chosen })
            {
                layer.Motion = chosen;
                Refresh();
            }
        };
        _strength = Slider("Strength", (ScreenGlowLimits.MinIntensity, ScreenGlowLimits.MaxIntensity, 0.05), "How strong it is at its peak.",
            v => ScreenGlowSlider.Percent(v * 100), (l, v) => l.Intensity = v);
        _speed = Slider("Cycle speed", (ScreenGlowLimits.MinMotionSpeed, ScreenGlowLimits.MaxMotionSpeed, 5), "How fast the opacity change repeats.",
            ScreenGlowSlider.Percent, (l, v) => l.MotionSpeed = (int)v);
        _ramp = Slider("Ramp time", (ScreenGlowLimits.MinRampMilliseconds, ScreenGlowLimits.MaxRampMilliseconds, 100), "How long the ramp takes.",
            v => $"{v / 1000.0:0.0} s", (l, v) => l.RampMilliseconds = (int)v);
        _lead.ToolTip = "Show this layer this many seconds before it is ready. 0: when it is ready.";
        _stays.ToolTip = "How long this layer lasts at most. Where something can end it early (using the skill), that ends it.";
        _fadeIn.ToolTip = "How long this layer takes to come up, in milliseconds. 0: at once.";
        _fadeOut.ToolTip = "How long this layer takes to fade out, in milliseconds. 0: gone at once. When it ends on its own, the fade takes at most three quarters of \"Stays\".";
        Typed(_lead, 1, (l, v) => l.LeadSeconds = (int)Math.Round(v));
        Typed(_stays, 0.5, (l, v) => l.Milliseconds = (int)Math.Round(v * 1000));
        Typed(_fadeIn, 100, (l, v) => l.FadeInMilliseconds = (int)Math.Round(v));
        Typed(_fadeOut, 100, (l, v) => l.FadeMilliseconds = (int)Math.Round(v));

        // Each layer: its on/off box, its name and its lane of the timeline on one line, and its pattern under them.
        var layers = new StackPanel();
        _ruler.Margin = new Thickness(108, 0, 9, 0);
        layers.Children.Add(_ruler);
        for (var i = 0; i < _tabs.Length; i++)
        {
            var row = i;
            _tabs[i].Width = 74;
            _tabs[i].Height = 22;
            _patterns[i] = new ScreenGlowPatternView(
                ScreenGlowNames.Patterns.Where(p => _second is null || ScreenGlowLimits.IsBasic(p) == (row == GlowTab)), () => LayerOf(row), Refresh)
            {
                Margin = new Thickness(0, 8, 0, 0),
            };
            _commits.Add(_patterns[i].Commit);
            var names = new StackPanel { Orientation = Orientation.Horizontal, Width = 99, Children = { _uses[i], _tabs[i] } };
            DockPanel.SetDock(names, Dock.Left);
            _blocks[i] = new Border
            {
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 6),
                Background = System.Windows.Media.Brushes.Transparent, // the whole block picks its layer
                Child = new StackPanel { Children = { new DockPanel { Children = { names, _lanes[i] } }, _patterns[i] } },
            };
            // Whatever is used in a block, the side bar shows that block's layer.
            _blocks[i].PreviewMouseLeftButtonDown += (_, _) => PickOther(row);
            _blocks[i].GotKeyboardFocus += (_, _) => PickOther(row);
            layers.Children.Add(_blocks[i]);
        }
        layers.Children.Add(_cost);
        if (_presets is not null)
        {
            Children.Add(PresetRow());
        }
        _layer.Children.Add(new TextBlock { Text = "Colour", Margin = new Thickness(0, 0, 0, 2) });
        _layer.Children.Add(_colourHost);
        _layer.Children.Add(_strength);
        _layer.Children.Add(new TextBlock { Text = "Opacity", Margin = new Thickness(0, 0, 0, 2) });
        _motion.Margin = new Thickness(0, 0, 0, 6);
        _layer.Children.Add(_motion);
        _layer.Children.Add(_speed);
        _layer.Children.Add(_ramp);
        var timing = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        _leadBox = Field("Start early", "s", _lead);
        timing.Children.Add(_leadBox);
        timing.Children.Add(Field("Stays", "s", _stays));
        timing.Children.Add(Field("Fade in", "ms", _fadeIn));
        timing.Children.Add(Field("Fade out", "ms", _fadeOut));
        _layer.Children.Add(timing);
        var side = new Border
        {
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10), VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel { Children = { _sideTitle, _off, _layer } },
        };
        side.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        var body = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() }, RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } } };
        body.Children.Add(layers);
        body.Children.Add(side);
        void Arrange(double width)
        {
            var beside = width >= SideBySideFrom;
            body.ColumnDefinitions[1].Width = beside ? new GridLength(Math.Clamp(width * 0.4, NarrowSide, WideSide)) : new GridLength(0);
            Grid.SetColumn(side, beside ? 1 : 0);
            Grid.SetRow(side, beside ? 0 : 1);
            side.Margin = beside ? new Thickness(10, 16, 0, 0) : new Thickness(0, 4, 0, 0); // level with the first layer
        }
        Arrange(0);
        body.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
            {
                Arrange(e.NewSize.Width);
            }
        };
        Children.Add(body);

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

    private void PickOther(int tab)
    {
        if (tab != _tab)
        {
            Pick(tab);
        }
    }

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
        CommitTyped(); // while each layer is still in its place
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
        return Row("Preset", line);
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

    private ScreenGlowSlider Slider(
        string name, (double, double, double) range, string tip, Func<double, string> words, Action<IScreenGlowChoice, double> apply)
    {
        var slider = new ScreenGlowSlider(name, null, range, tip, words, () => Layer, apply);
        _commits.Add(slider.Commit);
        return slider;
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
        var axis = ScreenGlowTimeline.Axis.Of([LayerOf(0), LayerOf(1), LayerOf(GlowTab)], _choice.HasLead);
        _ruler.Show(axis, _choice.HasLead);
        for (var i = 0; i < _lanes.Length; i++)
        {
            _lanes[i].Show(LayerOf(i), axis, _choice.HasLead);
            _patterns[i].Refresh();
            _blocks[i].SetResourceReference(Border.BorderBrushProperty, i == _tab ? "Theme.Accent" : "Theme.Line");
        }
        _sideTitle.Text = _tab == GlowTab ? "Glow" : $"Layer {_tab + 1}";
        if (layer is null)
        {
            _filling = false;
            return;
        }
        _motion.SelectedIndex = Math.Max(0, ScreenGlowNames.Motions.ToList().IndexOf(layer.Motion));
        if (!ReferenceEquals(_colourOf, layer))
        {
            _colourOf = layer;
            _colour = new ColorOptionsView(layer, _recent, labelWidth: 0);
            _colourHost.Content = _colour;
        }
        _strength.Show(layer.Intensity);
        _speed.Show(layer.MotionSpeed);
        _ramp.Show(layer.RampMilliseconds);
        _lead.Text = layer.LeadSeconds.ToString(CultureInfo.CurrentCulture);
        _stays.Text = (layer.Milliseconds / 1000.0).ToString("0.###", CultureInfo.CurrentCulture);
        _fadeIn.Text = layer.FadeInMilliseconds.ToString(CultureInfo.CurrentCulture);
        _fadeOut.Text = layer.FadeMilliseconds.ToString(CultureInfo.CurrentCulture);
        _filling = false;
        _leadBox.Visibility = _choice.HasLead ? Visibility.Visible : Visibility.Collapsed;
        _speed.Visibility = ScreenGlowMotions.Repeats(layer.Motion) ? Visibility.Visible : Visibility.Collapsed;
        _ramp.Visibility = ScreenGlowMotions.IsRamp(layer.Motion) ? Visibility.Visible : Visibility.Collapsed;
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
                foreach (var lane in _lanes)
                {
                    lane.Play(_choice.HasLead ? layer.LeadSeconds : 0);
                }
                return;
            }
        }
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

    private static CheckBox Use(string name)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Use " + name);
        return box;
    }

    private static TextBox Number(string name)
    {
        var box = new TextBox();
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        return box;
    }

    private static DockPanel Field(string label, string unit, TextBox box)
    {
        var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        var after = new TextBlock { Text = unit, Width = 20, Margin = new Thickness(4, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        after.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        caption.Margin = new Thickness(0, 0, 0, 6);
        box.Width = 48;
        box.Margin = new Thickness(0, 0, 0, 6);
        DockPanel.SetDock(after, Dock.Right);
        DockPanel.SetDock(box, Dock.Right);
        return new DockPanel { Children = { after, box, caption } };
    }

    private static DockPanel Row(string label, FrameworkElement control)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        var caption = new TextBlock { Text = label, Width = Label, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(caption, Dock.Left);
        row.Children.Add(caption);
        row.Children.Add(control);
        return row;
    }
}
