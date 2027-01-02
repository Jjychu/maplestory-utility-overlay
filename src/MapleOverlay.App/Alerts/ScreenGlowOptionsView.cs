using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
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

namespace MapleOverlay.App.Alerts;

/// <summary>
/// One thing's screen glow: a timeline of its layers, and under it the settings of the one picked, layer 1, layer 2 or
/// the plain glow. The same panel on every page that has a screen glow.
/// </summary>
internal sealed class ScreenGlowOptionsView : StackPanel, IExtraRows, IPendingChanges
{
    // The settings are rows in two headed columns, appearance on the left, timing and trigger on the right.
    private readonly StackPanel _timing = new();
    private readonly StackPanel _extra = new();

    /// <summary>Strength and the opacity settings: under whichever column is shorter without them.</summary>
    private readonly StackPanel _intensity = new();
    private readonly SettingHeading _appearanceHeading = new("Appearance");
    private StackPanel? _appearance;
    private readonly IScreenGlowChoice _choice;
    private readonly ScreenGlowOptions? _second;
    private readonly ScreenGlowGroup? _group;
    private readonly ScreenGlowTimeline _timeline = new();
    private readonly RadioButton[] _tabs = [Tab("Layer 1"), Tab("Layer 2"), Tab("Glow")];
    private readonly TextBlock _cost = new() { Text = "Two moving layers use about twice the CPU.", Margin = new Thickness(0, 0, 0, 6) };
    private readonly CheckBox[] _uses = [Use("Layer 1"), Use("Layer 2"), Use("Glow")];
    private readonly TextBlock _off = new() { Text = "Off. Tick its box to use it.", Margin = new Thickness(0, 0, 0, 6) };
    /// <summary>The width of the Opacity list, and of the Repeat row's two boxes together.</summary>
    private const double ChoiceWidth = 180;

    private readonly StackPanel _cells = new();
    private readonly ComboBox _pattern = new() { Width = 134 };
    private readonly System.Collections.ObjectModel.ObservableCollection<PatternChoice> _patterns = [];
    private readonly ComboBox _motion = new() { Width = ChoiceWidth, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox _after = new() { Margin = new Thickness(6, 0, 0, 0) };
    private readonly NumberBox _cycles = Slide(0, ScreenGlowLimits.MaxCycles, 1);
    private readonly NumberBox _bar = Slide(ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent, 1);
    private readonly CheckBox _repeat = new OnOffBox { Content = "Loop", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly NumberBox _pace = Slide(ScreenGlowLimits.MinPatternSpeed, ScreenGlowLimits.MaxPatternSpeed, 1);
    private readonly NumberBox _strength = Slide(ScreenGlowLimits.MinIntensity, ScreenGlowLimits.MaxIntensity, 0.01);
    private readonly NumberBox _speed = Slide(ScreenGlowLimits.MinMotionSpeed, ScreenGlowLimits.MaxMotionSpeed, 1);
    private readonly NumberBox _ramp = Slide(ScreenGlowLimits.MinRampMilliseconds, ScreenGlowLimits.MaxRampMilliseconds, 100);
    private readonly NumberBox _size = Slide(ScreenGlowLimits.MinSizePercent, ScreenGlowLimits.MaxSizePercent, 1);
    private readonly FrameworkElement _sizeRow;
    private readonly CheckBox[] _sides = [Side(Dock.Top), Side(Dock.Right), Side(Dock.Bottom), Side(Dock.Left)];
    private readonly FrameworkElement _sideRow;
    private readonly CheckBox[] _areas = [Area(ScreenGlowArea.WholeScreen), Area(ScreenGlowArea.Edges)];
    private readonly FrameworkElement _areaRow;
    private readonly CheckBox[] _movements = [Movement(choppy: false), Movement(choppy: true)];
    private readonly FrameworkElement _movementRow;
    private readonly NumberBox _lead = Slide(0, ScreenGlowLimits.MaxLeadSeconds, 0.1);
    private readonly NumberBox _stays = Slide(ScreenGlowLimits.MinMilliseconds, ScreenGlowLimits.MaxMilliseconds, 100);
    private readonly NumberBox _fadeIn = Slide(0, ScreenGlowLimits.MaxFadeInMilliseconds, 100);
    private readonly NumberBox _fadeOut = Slide(0, ScreenGlowLimits.MaxFadeMilliseconds, 100);
    private readonly FrameworkElement _barBox;
    private readonly CheckBox[] _corners = [Corner("◤", "Top Left"), Corner("◥", "Top Right"), Corner("◢", "Bottom Right"), Corner("◣", "Bottom Left")];
    private readonly FrameworkElement _cornerRow;
    private readonly FrameworkElement _paceRow;
    private readonly FrameworkElement _speedRow;
    private readonly FrameworkElement _afterRow;
    private readonly FrameworkElement _rampRow;
    private readonly FrameworkElement _leadBox;
    private readonly StackPanel _layer = new();
    private readonly HashSet<NumberBox> _moving = [];
    private ColorOptionsView? _colour;
    private IScreenGlowChoice? _colourOf;
    private readonly IRecentColors _recent;
    private readonly IIconSource? _icon;
    private int _tab;
    private bool? _listsBasics;
    private bool _filling;

    private readonly ScreenEffectPresets? _presets;
    private readonly ComboBox _preset = new() { Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _presetMenu = new() { Content = "Manage\u2026", Margin = new Thickness(6, 0, 0, 0), ToolTip = "Save over, rename or delete your presets" };

    public ScreenGlowOptionsView(IScreenGlowChoice choice, IRecentColors recent, ScreenEffectPresets? presets = null, IIconSource? icon = null)
    {
        _choice = choice ?? throw new ArgumentNullException(nameof(choice));
        _recent = recent ?? throw new ArgumentNullException(nameof(recent));
        _presets = presets;
        _icon = icon;
        _second = choice.Second;
        _group = choice as ScreenGlowGroup; // several screen effects, edited together
        _tab = ScreenGlowLimits.IsBasic(choice.Pattern) ? GlowTab : 0;

        _timeline.Picked += Pick;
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
        foreach (var after in Enum.GetValues<ScreenGlowAfter>())
        {
            _after.Items.Add(new ComboBoxItem { Content = ScreenGlowNames.After(after), Tag = after });
        }
        _after.ToolTip = "What it does after the last repeat: stay at full strength, or ramp down. Not used while it keeps repeating (∞).";
        ToolTipService.SetShowOnDisabled(_after, true);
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
        _motion.SelectionChanged += (_, _) =>
        {
            if (!_filling && Layer is { } layer && _motion.SelectedItem is ComboBoxItem { Tag: ScreenGlowMotion chosen })
            {
                layer.Motion = chosen;
                Refresh();
            }
        };
        _after.SelectionChanged += (_, _) =>
        {
            if (!_filling && Layer is { } layer && _after.SelectedItem is ComboBoxItem { Tag: ScreenGlowAfter chosen })
            {
                layer.After = chosen;
                Refresh();
            }
        };
        Dress(_strength, "Strength", "%", 100);
        Dress(_pace, "Speed", "%");
        Dress(_speed, "Cycle Speed", "%");
        Dress(_cycles, "Repeat", "");
        _cycles.Describe = v => v < 1 ? "∞" : $"{v:0}";
        _cycles.ToolTip = "How many times it plays before it goes on to what is picked beside it. 0 (∞): it keeps repeating for as long as it is up.";
        Rested(_cycles, (l, v) =>
        {
            l.Cycles = (int)v;
            Refresh(); // what follows can be picked now, or no longer
        });
        Dress(_ramp, "Ramp Time", " s", 0.001, "0.0");
        Dress(_bar, "Size", "%");
        Dress(_size, "Size", "%");
        Rested(_strength, (l, v) => l.Intensity = v);
        Rested(_pace, (l, v) => l.PatternSpeed = (int)v);
        Rested(_speed, (l, v) => l.MotionSpeed = (int)v);
        Rested(_ramp, (l, v) => l.RampMilliseconds = (int)v);
        Rested(_bar, (l, v) => l.BarPercent = (int)v);
        _pace.ToolTip = "How fast the pattern itself moves or builds up.";
        Rested(_size, (l, v) => l.SizePercent = (int)v);
        _size.ToolTip = "How thick or deep it is.";
        _speed.ToolTip = "How fast the transparency change goes.";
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
        Dress(_lead, "Start Early", " s", 1, "0.#");
        Dress(_stays, "Stays", " s", 0.001, "0.#");
        Dress(_fadeIn, "Fade In", " ms");
        Dress(_fadeOut, "Fade Out", " ms");
        Rested(_lead, (l, v) => l.LeadSeconds = Math.Round(v, 1));
        Rested(_stays, (l, v) => l.Milliseconds = (int)Math.Round(v));
        Rested(_fadeIn, (l, v) => l.FadeInMilliseconds = (int)Math.Round(v));
        Rested(_fadeOut, (l, v) => l.FadeMilliseconds = (int)Math.Round(v));

        // Each row of the timeline has its on/off box and its name beside it; the name picks the row's settings.
        var names = new StackPanel();
        for (var i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].Width = 74;
            _tabs[i].Height = ScreenGlowTimeline.Row;
            names.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 4, ScreenGlowTimeline.Gap),
                Children = { _uses[i], _tabs[i] },
            });
        }
        if (_presets is not null)
        {
            Children.Add(PresetRow());
        }
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(names, Dock.Left);
        top.Children.Add(names);
        top.Children.Add(_timeline);
        Children.Add(top);
        Children.Add(_cost);
        Children.Add(_off);

        _barBox = new SettingRow("Size", new SliderBox(_bar)) { ToolTip = "How far each bar reaches in, as a share of the screen's height" };
        // In reading order; the boxes' places in the list are their bits.
        var corners = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var i in new[] { 0, 1, 3, 2 })
        {
            var bit = 1 << i;
            _corners[i].Click += (_, _) =>
            {
                if (Layer is { } layer)
                {
                    var on = Same(layer, l => (l.Corners & bit) != 0) != true;
                    Edit(layer, l => l.Corners = on ? l.Corners | bit : l.Corners & ~bit);
                    Refresh(); // the last one stays ticked
                }
            };
            corners.Children.Add(_corners[i]);
        }
        _cornerRow = Field("Corners", corners);
        var sides = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var i in new[] { 0, 2, 3, 1 }) // Top, Bottom, Left, Right
        {
            var bit = 1 << i;
            _sides[i].Click += (_, _) =>
            {
                if (Layer is { } layer)
                {
                    var on = Same(layer, l => (l.Sides & bit) != 0) != true;
                    Edit(layer, l => l.Sides = on ? l.Sides | bit : l.Sides & ~bit);
                    Refresh(); // the last one stays ticked
                }
            };
            sides.Children.Add(_sides[i]);
        }
        _sideRow = Field("Sides", sides);
        var areas = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var box in _areas)
        {
            box.Click += (_, _) => PickArea((ScreenGlowArea)box.Tag);
            areas.Children.Add(box);
        }
        _areaRow = Field("Particles", areas);
        var movements = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var box in _movements)
        {
            box.Click += (_, _) => PickChoppy((bool)box.Tag);
            movements.Children.Add(box);
        }
        _movementRow = Field("Movement", movements);
        _sizeRow = Field("Size", _size);
        _paceRow = Field("Speed", _pace);
        _speedRow = Field("Cycle Speed", _speed);
        var repeats = new DockPanel { Width = ChoiceWidth };
        DockPanel.SetDock(_cycles, Dock.Left);
        repeats.Children.Add(_cycles);
        repeats.Children.Add(_after);
        _afterRow = Field("Repeat", repeats);
        _rampRow = Field("Ramp Time", _ramp);
        _leadBox = Field("Start Early", _lead);
        BuildColumns();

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

    internal const int GlowTab = ScreenGlowLayers.Glow;

    internal bool OffersRepeats => _afterRow.Visibility == Visibility.Visible;

    internal bool OffersRampTime => _rampRow.Visibility == Visibility.Visible;

    internal bool OffersAfter => _after.IsEnabled;

    /// <summary>Sets the number as moving its box does, once that has come to rest.</summary>
    internal void PickCycles(int cycles)
    {
        _cycles.Value = cycles;
        ApplyMoved();
    }

    internal bool OffersArea => _areaRow.Visibility == Visibility.Visible;

    /// <summary>Which of the two places is lit: null where those edited together differ.</summary>
    internal ScreenGlowArea? AreaShown => _areas.FirstOrDefault(b => b.IsChecked == true)?.Tag as ScreenGlowArea?;

    /// <summary>Puts the open layer's particles there. A click on the one already lit changes nothing.</summary>
    internal void PickArea(ScreenGlowArea area)
    {
        if (Layer is { } layer)
        {
            Edit(layer, l =>
            {
                if (ScreenGlowLimits.HasArea(l.Pattern))
                {
                    l.Area = ScreenGlowLimits.AreaFor(l.Pattern, area);
                }
            });
            Refresh(); // one of the two stays ticked
        }
    }

    internal bool OffersChoppy => _movementRow.Visibility == Visibility.Visible;

    /// <summary>Whether choppy is lit: null where those edited together differ.</summary>
    internal bool? ChoppyShown => _movements.FirstOrDefault(b => b.IsChecked == true)?.Tag as bool?;

    /// <summary>Makes the open layer choppy or smooth. A click on the one already lit changes nothing.</summary>
    internal void PickChoppy(bool choppy)
    {
        if (Layer is { } layer)
        {
            Edit(layer, l =>
            {
                if (ScreenGlowLimits.CanBeChoppy(l.Pattern))
                {
                    l.Choppy = choppy;
                }
            });
            Refresh(); // one of the two stays ticked
        }
    }

    internal void PickAfter(ScreenGlowAfter after) => _after.SelectedIndex = (int)after;

    /// <summary>The layer the open tab edits, or null when that tab has none.</summary>
    private IScreenGlowChoice? Layer => LayerOf(_tab);

    private IScreenGlowChoice? LayerOf(int tab) => _group is not null ? _group.At(PlaceOf(tab)) : ScreenGlowLayers.At(_choice, PlaceOf(tab));

    // Layer 1 switched off moves layer 2 into its place. Here each stays in its own row: the box clicked is the one that
    // goes empty, not the other.
    private bool _swapped;

    /// <summary>Where the layer of a row is kept (<see cref="ScreenGlowLayers"/>).</summary>
    private int PlaceOf(int tab) => _swapped && tab != GlowTab ? 1 - tab : tab;

    private bool? Uses(int tab) => _group is null ? LayerOf(tab) is not null : _group.Uses(PlaceOf(tab));

    /// <summary>Whether there are layers to switch on and off besides the first.</summary>
    private bool HasLayers => _second is not null || _group is not null;

    // Where the layers edited together have different patterns, a setting shows if any of them uses it.
    private static bool Any(IScreenGlowChoice layer, Func<IScreenGlowChoice, bool> has) =>
        layer is SharedScreenGlow shared ? shared.Layers.Any(has) : has(layer);

    private static bool? Same(IScreenGlowChoice layer, Func<IScreenGlowChoice, bool> has) =>
        layer is not SharedScreenGlow shared || shared.Layers.All(has) ? has(layer) : shared.Layers.Any(has) ? null : false;

    // Only those that have the choice count: one without it would leave the others looking mixed.
    private static bool? SameArea(IScreenGlowChoice layer, ScreenGlowArea area) =>
        SameWhere(layer, l => ScreenGlowLimits.HasArea(l.Pattern), l => ScreenGlowLimits.AreaOf(l.Pattern, l.Area) == area);

    private static bool? SameWhere(IScreenGlowChoice layer, Func<IScreenGlowChoice, bool> counts, Func<IScreenGlowChoice, bool> has)
    {
        var all = (layer is SharedScreenGlow shared ? shared.Layers : [layer]).Where(counts).Select(has).Distinct().ToList();
        return all.Count > 1 ? null : all.Count == 1 && all[0];
    }

    private static void Edit(IScreenGlowChoice layer, Action<IScreenGlowChoice> change)
    {
        if (layer is SharedScreenGlow shared)
        {
            shared.Edit(change);
        }
        else
        {
            ChangesTogether.Make(() => change(layer));
        }
    }

    internal void Pick(int tab)
    {
        ApplyMoved();
        _tab = tab;
        Refresh();
    }

    /// <summary>Switches the open tab's layer on or off (<see cref="ScreenGlowLayers.Use"/>).</summary>
    internal void Use(bool on)
    {
        _filling = true; // one change at a time would show a half-moved layer
        var place = PlaceOf(_tab);
        var movesUp = !on && place == 0 && Uses(PlaceOf(1)) != false;
        Each(c => ScreenGlowLayers.Use(c, place, on));
        _swapped ^= movesUp;
        _filling = false;
        Refresh();
    }

    // The whole screen effect: each of them where several are edited together.
    private void Each(Action<IScreenGlowChoice> change)
    {
        if (_group is not null)
        {
            _group.Edit(change);
        }
        else
        {
            ChangesTogether.Make(() => change(_choice));
        }
    }

    private DockPanel PresetRow()
    {
        System.Windows.Automation.AutomationProperties.SetName(_preset, "Screen Effect Preset");
        System.Windows.Automation.AutomationProperties.SetName(_presetMenu, "Manage Screen Effect Presets");
        _preset.ToolTip = "Pick a preset to copy all of its settings here. Changing them afterwards leaves the preset as it is.";
        _preset.SelectionChanged += (_, _) =>
        {
            if (!_filling && _preset.SelectedItem is ComboBoxItem { Tag: ScreenEffectPreset chosen })
            {
                ApplyPreset(chosen);
            }
        };
        var save = new Button { Content = "Save As\u2026", ToolTip = "Save these settings as a preset of your own." };
        save.Click += (_, _) =>
        {
            ApplyMoved();
            if (NameDialog.Ask("Save Screen Effect Preset", "", ScreenEffectPreset.MaxNameLength) is { } name)
            {
                SavePreset(name);
            }
        };
        _presetMenu.Click += (_, _) => ManagePresets();
        save.Visibility = _presetMenu.Visibility = _group is null ? Visibility.Visible : Visibility.Collapsed; // which one's would it save?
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
        ApplyMoved();
        _filling = true; // one change at a time would show a half-applied preset
        Each(preset.ApplyTo);
        _filling = false;
        _swapped = false;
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
        AppDialog.Tell("Save Screen Effect Preset", why);
    }

    private void ManagePresets()
    {
        ApplyMoved();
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
        _preset.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is ScreenEffectPreset preset && (_group?.Layers.All(preset.Matches) ?? preset.Matches(_choice)));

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

    private readonly List<Action> _pending = [];

    // What was just set takes effect before the layer shown changes or the settings are copied.
    void IPendingChanges.ApplyPending() => ApplyMoved();

    private void ApplyMoved() => _pending.ForEach(apply => apply());

    // The box shows every step; the setting changes once the slider rests (each step would rewrite the settings file).
    private void Rested(NumberBox slider, Action<IScreenGlowChoice, double> apply)
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        IScreenGlowChoice? moved = null;
        void Take()
        {
            if (!timer.IsEnabled)
            {
                return;
            }
            timer.Stop();
            _moving.Remove(slider);
            if (moved is not null)
            {
                apply(moved, slider.Value);
            }
        }
        timer.Tick += (_, _) => Take();
        _pending.Add(Take);
        slider.ValueChanged += (_, _) =>
        {
            if (_filling)
            {
                return;
            }
            moved = Layer; // the tab may change before it rests
            _moving.Add(slider);
            timer.Stop();
            timer.Start();
        };
    }

    private void Refresh()
    {
        _filling = true;
        SelectPreset();
        _swapped &= LayerOf(1) is not null; // with neither left there is nothing to keep in its row
        var layer = Layer;
        for (var i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].IsChecked = i == _tab;
        }
        for (var i = 0; i < _uses.Length; i++)
        {
            var on = Uses(i);
            var needsFirst = PlaceOf(i) == 1 && LayerOf(PlaceOf(0)) is null;
            _uses[i].IsChecked = on;
            _uses[i].IsEnabled = HasLayers && (on == true ? (_group?.Layers ?? [_choice]).Any(c => ScreenGlowLayers.Active(c).Count > 1) : !needsFirst);
            _uses[i].ToolTip = _uses[i].IsEnabled ? null : needsFirst ? "Use Layer 1 first." : "A screen effect has at least one layer.";
            _uses[i].Visibility = !HasLayers ? Visibility.Collapsed : Visibility.Visible;
        }
        _cost.Visibility = new[] { LayerOf(0), LayerOf(1) }.All(l => l is not null && (!ScreenGlowLimits.CanRepeat(l.Pattern) || l.Repeat))
            ? Visibility.Visible : Visibility.Collapsed;
        _off.Visibility = layer is null ? Visibility.Visible : Visibility.Collapsed;
        _layer.Visibility = layer is null ? Visibility.Collapsed : Visibility.Visible;
        _appearanceHeading.Text = !HasLayers ? "Appearance" : $"Appearance · {(_tab == GlowTab ? "Glow" : $"Layer {_tab + 1}")}";
        if (_appearance is not null)
        {
            // The page's own rows (when it shows) stay while a switched off layer's settings go.
            _appearance.Visibility = _timing.Visibility = _intensity.Visibility = _layer.Visibility;
        }
        _timeline.Show([LayerOf(0), LayerOf(1), LayerOf(GlowTab)], _choice.HasLead);
        if (layer is null)
        {
            _filling = false;
            return;
        }
        FillPatterns();
        var mixedPattern = MixedValue.Is(layer, nameof(layer.Pattern));
        _pattern.SelectedItem = mixedPattern ? null : _pattern.Items.OfType<PatternChoice>().FirstOrDefault(c => c.Pattern == layer.Pattern);
        MixedValue.SetIsShown(_pattern, mixedPattern);
        var mixedMotion = MixedValue.Is(layer, nameof(layer.Motion));
        _motion.SelectedIndex = mixedMotion ? -1 : Math.Max(0, ScreenGlowNames.Motions.ToList().IndexOf(layer.Motion));
        MixedValue.SetIsShown(_motion, mixedMotion);
        var mixedAfter = MixedValue.Is(layer, nameof(layer.After));
        _after.SelectedIndex = mixedAfter ? -1 : (int)layer.After;
        MixedValue.SetIsShown(_after, mixedAfter);
        Show(_cycles, layer.Cycles, MixedValue.Is(layer, nameof(layer.Cycles)));
        _after.IsEnabled = Any(layer, l => l.Cycles > 0);
        _after.Opacity = _after.IsEnabled ? 1 : 0.5;
        if (!ReferenceEquals(_colourOf, layer))
        {
            _colourOf = layer;
            _colour = new ColorOptionsView(layer, _recent, icon: _icon);
            _colourHost.Content = _colour;
        }
        // A slider the player is still moving keeps its place: another change must not pull it back to the saved value.
        Show(_strength, layer.Intensity, MixedValue.Is(layer, nameof(layer.Intensity)));
        Show(_pace, layer.PatternSpeed, MixedValue.Is(layer, nameof(layer.PatternSpeed)));
        Show(_speed, layer.MotionSpeed, MixedValue.Is(layer, nameof(layer.MotionSpeed)));
        Show(_ramp, layer.RampMilliseconds, MixedValue.Is(layer, nameof(layer.RampMilliseconds)));
        Show(_bar, layer.BarPercent, MixedValue.Is(layer, nameof(layer.BarPercent)));
        Show(_size, layer.SizePercent, MixedValue.Is(layer, nameof(layer.SizePercent)));
        for (var i = 0; i < _sides.Length; i++)
        {
            _sides[i].IsChecked = Same(layer, l => (l.Sides & (1 << i)) != 0);
        }
        foreach (var box in _areas)
        {
            box.IsChecked = SameArea(layer, (ScreenGlowArea)box.Tag);
        }
        foreach (var box in _movements)
        {
            box.IsChecked = SameWhere(layer, l => ScreenGlowLimits.CanBeChoppy(l.Pattern), l => l.Choppy == (bool)box.Tag);
        }
        Show(_lead, layer.LeadSeconds, MixedValue.Is(layer, nameof(layer.LeadSeconds)));
        Show(_stays, layer.Milliseconds, MixedValue.Is(layer, nameof(layer.Milliseconds)));
        Show(_fadeIn, layer.FadeInMilliseconds, MixedValue.Is(layer, nameof(layer.FadeInMilliseconds)));
        Show(_fadeOut, layer.FadeMilliseconds, MixedValue.Is(layer, nameof(layer.FadeMilliseconds)));
        _repeat.IsChecked = Same(layer, l => l.Repeat);
        for (var i = 0; i < _corners.Length; i++)
        {
            _corners[i].IsChecked = Same(layer, l => (l.Corners & (1 << i)) != 0);
        }
        _filling = false;
        _leadBox.Visibility = _choice.HasLead ? Visibility.Visible : Visibility.Collapsed;
        _paceRow.Visibility = Any(layer, l => ScreenGlowLimits.Moves(l.Pattern)) ? Visibility.Visible : Visibility.Collapsed;
        _speedRow.Visibility = Any(layer, l => ScreenGlowMotions.Repeats(l.Motion)) ? Visibility.Visible : Visibility.Collapsed;
        _afterRow.Visibility = Any(layer, l => ScreenGlowMotions.HasCycles(l.Motion)) ? Visibility.Visible : Visibility.Collapsed;
        _rampRow.Visibility = Any(layer, l => ScreenGlowMotions.HasRampTime(l.Motion, l.Cycles, l.After)) ? Visibility.Visible : Visibility.Collapsed;
        _cornerRow.Visibility = Any(layer, l => ScreenGlowLimits.HasCorners(l.Pattern)) ? Visibility.Visible : Visibility.Collapsed;
        _sideRow.Visibility = Any(layer, l => ScreenGlowLimits.HasSides(l.Pattern)) ? Visibility.Visible : Visibility.Collapsed;
        _areaRow.Visibility = Any(layer, l => ScreenGlowLimits.HasArea(l.Pattern)) ? Visibility.Visible : Visibility.Collapsed;
        _movementRow.Visibility = Any(layer, l => ScreenGlowLimits.CanBeChoppy(l.Pattern)) ? Visibility.Visible : Visibility.Collapsed;
        _sizeRow.Visibility = Any(layer, l => ScreenGlowLimits.HasSize(l.Pattern)) ? Visibility.Visible : Visibility.Collapsed;
        _barBox.Visibility = Any(layer, l => l.Pattern == ScreenGlowPattern.CinemaBars) ? Visibility.Visible : Visibility.Collapsed;
        _repeat.Visibility = Any(layer, l => ScreenGlowLimits.CanRepeat(l.Pattern)) ? Visibility.Visible : Visibility.Collapsed;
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
        foreach (var pattern in ScreenGlowNames.Patterns.Where(p => !HasLayers || ScreenGlowLimits.IsBasic(p) == basics))
        {
            _patterns.Add(new PatternChoice(pattern, ScreenGlowNames.Pattern(pattern)));
        }
    }

    // A row of data, not a ready-made ComboBoxItem: a list only puts headings over data.
    internal sealed record PatternChoice(ScreenGlowPattern Pattern, string Name)
    {
        public override string ToString() => Name;
    }

    private void Show(NumberBox slider, double value, bool mixed)
    {
        if (!_moving.Contains(slider))
        {
            slider.Value = value;
            slider.IsMixed = mixed;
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

    private static CheckBox Corner(string mark, string name)
    {
        var box = new OnOffBox { Content = mark, ToolTip = name, Margin = new Thickness(0, 0, 4, 0) };
        box.SetResourceReference(StyleProperty, "Chip");
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        return box;
    }

    /// <summary>A side's chip: a small picture of the screen with that side drawn thick.</summary>
    private static CheckBox Side(Dock side)
    {
        const double thin = 1, thick = 5;
        var screen = new Border
        {
            Width = 20,
            Height = 14,
            BorderThickness = new Thickness(
                side == Dock.Left ? thick : thin, side == Dock.Top ? thick : thin,
                side == Dock.Right ? thick : thin, side == Dock.Bottom ? thick : thin),
        };
        screen.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(CheckBox), 1),
        });
        var box = Corner("", side + " side");
        box.Content = screen;
        return box;
    }

    /// <summary>A chip for where the particles are: a small picture of the screen with dots all over it, or only round its edge.</summary>
    private static CheckBox Area(ScreenGlowArea area)
    {
        var whole = area == ScreenGlowArea.WholeScreen;
        // Inside the line round the picture there are 18 by 12 to fill.
        (double X, double Y)[] dots = whole
            ? [(2, 1), (8, 1), (14, 1), (5, 5), (11, 5), (2, 9), (8, 9), (14, 9)]
            : [(2, 1), (6, 1), (10, 1), (14, 1), (2, 5), (14, 5), (2, 9), (6, 9), (10, 9), (14, 9)];
        var inside = new Canvas();
        var screen = new Border { Width = 20, Height = 14, BorderThickness = new Thickness(1), Child = inside };
        var box = Corner("", whole ? "Whole Screen" : "Edges");
        screen.SetBinding(Border.BorderBrushProperty, Foreground());
        foreach (var (x, y) in dots)
        {
            var dot = new System.Windows.Shapes.Rectangle { Width = 2, Height = 2 };
            dot.SetBinding(System.Windows.Shapes.Shape.FillProperty, Foreground());
            Canvas.SetLeft(dot, x);
            Canvas.SetTop(dot, y);
            inside.Children.Add(dot);
        }
        (box.Content, box.Tag) = (screen, area);
        box.ToolTip = whole ? "Whole screen" : "Edges only: what falls or rises keeps to the left and right sides, what blows sideways to the top and bottom";
        return box;

        static System.Windows.Data.Binding Foreground() => new(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(CheckBox), 1),
        };
    }

    /// <summary>A chip for how the pattern moves.</summary>
    private static CheckBox Movement(bool choppy)
    {
        var box = Corner(choppy ? "Choppy" : "Smooth", choppy ? "Choppy" : "Smooth");
        box.Tag = choppy;
        box.ToolTip = choppy ? "The moving parts hold still between 20 steps a second. It changes the look only." : "Moves as smoothly as the screen can show.";
        return box;
    }

    private static CheckBox Use(string name)
    {
        var box = new OnOffBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Use " + name);
        return box;
    }

    public void AddRow(FrameworkElement row) => _extra.Children.Add(row);

    // A setting with its label: a row of a column, with a slider for a number.
    private static SettingRow Field(string label, FrameworkElement control) =>
        new(label, control is NumberBox box ? new SliderBox(box) : control);

    private void BuildColumns()
    {
        _appearance = new StackPanel { Children = { _appearanceHeading } };
        _pattern.Width = 160;
        foreach (var row in new[]
                 {
                     Field("Pattern", new StackPanel { Orientation = Orientation.Horizontal, Children = { _pattern, _repeat } }), _barBox,
                     _sizeRow, _sideRow, _cornerRow, _areaRow, new SettingRow { Control = _colourHost }, _paceRow, _movementRow, _intensity,
                 })
        {
            _appearance.Children.Add(row);
        }
        foreach (var row in new[] { Field("Strength", _strength), Field("Opacity", _motion), _afterRow, _speedRow, _rampRow })
        {
            _intensity.Children.Add(row);
        }
        foreach (var row in new[] { _leadBox, Field("Stays", _stays), Field("Fade In", _fadeIn), Field("Fade Out", _fadeOut) })
        {
            _timing.Children.Add(row);
        }
        var right = new StackPanel { Children = { new SettingHeading("Timing and Trigger"), _timing, _extra } };
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(right, 2);
        (_appearance.VerticalAlignment, right.VerticalAlignment) = (VerticalAlignment.Top, VerticalAlignment.Top); // their own heights
        _appearance.SizeChanged += (_, _) => Balance(right);
        right.SizeChanged += (_, _) => Balance(right);
        columns.Children.Add(_appearance);
        columns.Children.Add(right);
        // One under the other where two would be too narrow to read.
        columns.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged)
            {
                return;
            }
            var narrow = e.NewSize.Width < 500;
            columns.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 16);
            columns.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(right, narrow ? 0 : 2);
            Grid.SetRow(right, narrow ? 1 : 0);
        };
        Children.Add(columns);
    }

    // Judged by the heights without the group itself, so moving it can't send it back again.
    private void Balance(StackPanel right)
    {
        var mine = _intensity.ActualHeight;
        var onLeft = _appearance!.Children.Contains(_intensity);
        var wantLeft = _appearance.ActualHeight - (onLeft ? mine : 0) <= right.ActualHeight - (onLeft ? 0 : mine);
        if (wantLeft == onLeft)
        {
            return;
        }
        if (wantLeft)
        {
            right.Children.Remove(_intensity);
            _appearance.Children.Add(_intensity);
        }
        else
        {
            _appearance.Children.Remove(_intensity);
            right.Children.Insert(right.Children.IndexOf(_extra), _intensity);
        }
    }

    private static NumberBox Slide(double min, double max, double step) => new() { Maximum = max, Minimum = min, SmallChange = step };

    private static void Dress(NumberBox box, string name, string unit, double scale = 1, string format = "0")
    {
        (box.Label, box.Unit, box.DisplayScale, box.NumberFormat) = (name, unit, scale, format);
        System.Windows.Automation.AutomationProperties.SetName(box, name);
    }

    private static DockPanel Row(string label, FrameworkElement control, TextBlock? value)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        var caption = new TextBlock { Text = label, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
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
