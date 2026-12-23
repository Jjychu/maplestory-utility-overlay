using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>One of the screen glow defaults a skill can be given all at once.</summary>
internal enum ScreenGlowSetting
{
    Color,
    Look,
    When,
    Length,
    Strength,
    Fade,
    During,
}

/// <summary>
/// The screen glow's defaults, in the "Defaults" section beside the glow card: closed a one-line summary and
/// Test; open the colour, when, length and strength a new skill starts with, each with "All" to give it to every skill.
/// </summary>
internal sealed class ScreenGlowDefaultsCard : Expander
{
    private const double LabelWidth = 90;

    private readonly SkillNotifierSettings _settings;
    private readonly TextBlock _summary = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
    private readonly RadioButton _everyTime = Segment("Every time");
    private readonly RadioButton _skipsOnly = Segment("Skips only");
    private readonly ComboBox _pattern = new() { MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox _motion = new() { MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly CheckBox _inBurst = Chip("Burst");
    private readonly CheckBox _inMiniBurst = Chip("Mini burst");
    private readonly Slider _length = new()
    {
        Minimum = WatchedSkill.BorderStepMilliseconds, Maximum = WatchedSkill.MaxBorderMilliseconds,
        TickFrequency = WatchedSkill.BorderStepMilliseconds, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Slider _strength = new()
    {
        Minimum = 0.1, Maximum = 1, TickFrequency = 0.05, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _lengthText = Value();
    private readonly Slider _speed = new()
    {
        Minimum = WatchedSkill.MinBorderMotionSpeed, Maximum = WatchedSkill.MaxBorderMotionSpeed, TickFrequency = 5,
        IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _speedText = Value();
    private readonly Slider _ramp = new()
    {
        Minimum = WatchedSkill.MinBorderRampMilliseconds, Maximum = WatchedSkill.MaxBorderRampMilliseconds, TickFrequency = 100,
        IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _rampText = Value();
    private StackPanel? _speedBox;
    private StackPanel? _rampBox;
    private readonly Slider _bar = new()
    {
        Minimum = ScreenGlowLimits.MinBarPercent, Maximum = ScreenGlowLimits.MaxBarPercent, TickFrequency = 1,
        IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Width = 60,
    };
    private readonly TextBlock _barText = Value();
    private readonly CheckBox _repeat = new() { Content = "Loop", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private StackPanel? _barBox;

    private readonly TextBlock _strengthText = Value();
    private readonly Slider _fade = new()
    {
        Minimum = 0, Maximum = WatchedSkill.MaxBorderFadeMilliseconds, TickFrequency = 10, IsSnapToTickEnabled = true,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _fadeText = Value();
    private readonly Slider _fadeIn = new()
    {
        Minimum = 0, Maximum = ScreenGlowLimits.MaxFadeInMilliseconds, TickFrequency = 10, IsSnapToTickEnabled = true,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _fadeInText = Value();
    private readonly Slider _pace = new()
    {
        Minimum = ScreenGlowLimits.MinPatternSpeed, Maximum = ScreenGlowLimits.MaxPatternSpeed, TickFrequency = 5, IsSnapToTickEnabled = true,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _paceText = Value();
    private readonly Button _undo = new() { Content = "Undo screen glow", Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _reset = new() { Content = "Reset screen glow" };
    private Values? _opened;
    private ScreenGlowOptions? _openedSecond;
    private bool _filling;

    private sealed record Values(
        string Color, bool SkipOnly, double Strength, int Length, ScreenGlowPattern Pattern, ScreenGlowMotion Motion, int Fade, int FadeIn, int Pace, int Speed, int Ramp, int Bar, bool Repeat, string Second, bool InBurst, bool InMiniBurst);

    public ScreenGlowDefaultsCard(SkillNotifierSettings settings, IAlertServices? alerts, Action<ScreenGlowSetting> applyToAll)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        ArgumentNullException.ThrowIfNull(applyToAll);
        SetResourceReference(StyleProperty, "CardExpander");

        _summary.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        var test = new Button { Content = "Test", Margin = new Thickness(0) };
        test.Click += (_, _) => alerts?.Flash.FlashBorder(
            AlertColor.ParseOr(_settings.ScreenGlowColor, AlertColor.DefaultGlow), _settings.ScreenGlowIntensity,
            TimeSpan.FromMilliseconds(_settings.ScreenGlowMilliseconds),
            ScreenGlowLimits.Combine(new ScreenGlowLook(_settings.ScreenGlowPattern, _settings.ScreenGlowMotion, FadeMilliseconds: _settings.ScreenGlowFadeMilliseconds, RampMilliseconds: ScreenGlowMotions.IsRamp(_settings.ScreenGlowMotion) ? _settings.ScreenGlowRampMilliseconds : null, Speed: _settings.ScreenGlowMotionSpeed / 100.0, BarPercent: ScreenGlowLimits.BarPercentFor(_settings.ScreenGlowPattern, _settings.ScreenGlowBarPercent), Repeat: ScreenGlowLimits.CanRepeat(_settings.ScreenGlowPattern) && _settings.ScreenGlowRepeat, FadeInMilliseconds: _settings.ScreenGlowFadeInMilliseconds, PatternSpeed: _settings.ScreenGlowPatternSpeed / 100.0), _settings.ScreenGlowMilliseconds, TimeSpan.FromMilliseconds(_settings.ScreenGlowMilliseconds), _settings.ScreenGlowSecond));
        DockPanel.SetDock(test, Dock.Right);
        Header = new DockPanel
        {
            Children = { test, new TextBlock { Text = "Screen Glow (Skills)", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, _summary },
        };

        var rows = new StackPanel();

        // The same order as a skill's own screen glow options.
        _everyTime.Click += (_, _) => _settings.ScreenGlowOnSkipOnly = false;
        _skipsOnly.Click += (_, _) => _settings.ScreenGlowOnSkipOnly = true;

        foreach (var pattern in Enum.GetValues<ScreenGlowPattern>())
        {
            _pattern.Items.Add(new ComboBoxItem { Content = PatternName(pattern), Tag = pattern });
        }
        _pattern.SelectionChanged += (_, _) =>
        {
            if (!_filling && _pattern.SelectedItem is ComboBoxItem { Tag: ScreenGlowPattern chosen })
            {
                _settings.ScreenGlowPattern = chosen;
            }
        };
        foreach (var motion in ScreenGlowNames.Motions)
        {
            _motion.Items.Add(new ComboBoxItem { Content = MotionName(motion), Tag = motion });
        }
        _motion.SelectionChanged += (_, _) =>
        {
            if (!_filling && _motion.SelectedItem is ComboBoxItem { Tag: ScreenGlowMotion chosen })
            {
                _settings.ScreenGlowMotion = chosen;
            }
        };
        _motion.ToolTip = "How its strength moves: holding steady, breathing, beating, swelling and snapping, wandering, building up or dying down.";
        _speed.ToolTip = "How fast the motion repeats.";
        // Applied once the slider rests: every step would rewrite the settings file and redraw the skill bar.
        var applySpeed = new DelayedRedraw(() => _settings.ScreenGlowMotionSpeed = (int)_speed.Value);
        _speed.ValueChanged += (_, _) =>
        {
            if (!_filling)
            {
                _speedText.Text = $"{(int)_speed.Value}%";
                applySpeed.Request();
            }
        };
        // A pattern with a size of its own has its slider to the right of the pattern box.
        _pattern.Width = 140;
        _barText.Width = 40;
        _bar.ToolTip = "How far each bar reaches in, as a share of the screen's height.";
        _bar.Rested(() => _settings.ScreenGlowBarPercent = (int)_bar.Value, () => _filling, () => _barText.Text = $"{(int)_bar.Value}%");
        _barBox = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), Children = { new TextBlock { Text = "Size", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, _bar, _barText } };
        _repeat.ToolTip = "Ticked: it builds up, goes and starts over. Not ticked: it builds up once and stays.";
        _repeat.Click += (_, _) => _settings.ScreenGlowRepeat = _repeat.IsChecked == true;
        rows.Children.Add(Row("Pattern", new WrapPanel { Children = { _pattern, _barBox, _repeat } }, null, ScreenGlowSetting.Look, applyToAll));
        _ramp.ToolTip = "How long the ramp takes.";
        _ramp.Rested(() => _settings.ScreenGlowRampMilliseconds = (int)_ramp.Value, () => _filling, () => _rampText.Text = $"{_ramp.Value / 1000.0:0.0} s");
        // The slider for the chosen motion sits to the right of the motion box: its speed, or for the ramps the time they take.
        _motion.Width = 120;
        (_speed.Width, _ramp.Width) = (60, 60);
        (_speedText.Width, _rampText.Width) = (40, 40);
        var speedLabel = new TextBlock { Text = "Speed", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        _speedBox = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), Children = { speedLabel, _speed, _speedText } };
        _rampBox = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), Children = { new TextBlock { Text = "Time", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, _ramp, _rampText } };
        rows.Children.Add(Row("Motion", new StackPanel { Orientation = Orientation.Horizontal, Children = { _motion, _speedBox, _rampBox } }, null, ScreenGlowSetting.Look, applyToAll));

        if (alerts?.CreateColorOptions(_settings.ScreenGlowColorOptions, _settings) is FrameworkElement colour)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(colour);
            AddApply(row, 1, ScreenGlowSetting.Color, applyToAll);
            rows.Children.Add(row);
        }

        rows.Children.Add(Row("When", new WrapPanel { Children = { _everyTime, _skipsOnly } }, null, ScreenGlowSetting.When, applyToAll));
        var note = new TextBlock { Text = "Using the skill always ends it.", Margin = new Thickness(LabelWidth, -4, 0, 6) };
        note.SetResourceReference(StyleProperty, "Muted");
        rows.Children.Add(note);

        _length.ToolTip = "The glow stays until you use the skill, but stops after this long at the latest, in case the use wasn't seen.";
        _length.Rested(() => _settings.ScreenGlowMilliseconds = (int)_length.Value, () => _filling, () => _lengthText.Text = $"{_length.Value / 1000.0:0.0} s");
        _strength.Rested(() => _settings.ScreenGlowIntensity = _strength.Value, () => _filling, () => _strengthText.Text = $"{(int)Math.Round(_strength.Value * 100)}%");
        rows.Children.Add(Row("Max duration", _length, _lengthText, ScreenGlowSetting.Length, applyToAll));
        rows.Children.Add(Row("Strength", _strength, _strengthText, ScreenGlowSetting.Strength, applyToAll));
        _fade.ToolTip = "How long the screen glow takes to fade out at the end and when you use the skill. 0: gone at once.";
        _fade.Rested(() => _settings.ScreenGlowFadeMilliseconds = (int)_fade.Value, () => _filling, () => _fadeText.Text = $"{(int)_fade.Value} ms");
        _pace.ToolTip = "How fast the pattern itself moves or builds up.";
        _pace.Rested(() => _settings.ScreenGlowPatternSpeed = (int)_pace.Value, () => _filling, () => _paceText.Text = $"{(int)_pace.Value}%");
        rows.Children.Add(Row("Pattern speed", _pace, _paceText, ScreenGlowSetting.Look, applyToAll));
        _fadeIn.ToolTip = "How long the screen glow takes to come up. 0: at once.";
        _fadeIn.Rested(() => _settings.ScreenGlowFadeInMilliseconds = (int)_fadeIn.Value, () => _filling, () => _fadeInText.Text = $"{(int)_fadeIn.Value} ms");
        rows.Children.Add(Row("Fade in", _fadeIn, _fadeInText, ScreenGlowSetting.Fade, applyToAll));
        rows.Children.Add(Row("Fade out", _fade, _fadeText, ScreenGlowSetting.Fade, applyToAll));
        if (alerts?.CreateSecondGlowOptions(_settings, () => _settings.ScreenGlowPattern, _settings.ScreenGlowSecond, _settings) is UIElement second)
        {
            rows.Children.Add(second); // the "All" button of Pattern takes it along
        }
        // As on a skill: limit the screen glow to the burst or the mini burst (either, if both are ticked).
        _inBurst.Click += (_, _) => _settings.ScreenGlowInBurst = _inBurst.IsChecked == true;
        _inMiniBurst.Click += (_, _) => _settings.ScreenGlowInMiniBurst = _inMiniBurst.IsChecked == true;
        _inBurst.ToolTip = _inMiniBurst.ToolTip = "A new skill's screen glow goes off only while the burst or the mini burst is on (either, if both are ticked). Neither: always.";
        rows.Children.Add(Row("Only during", new WrapPanel { Children = { _inBurst, _inMiniBurst } }, null, ScreenGlowSetting.During, applyToAll));

        _undo.ToolTip = "Back to how these were when you opened them. Skills you already have keep their own.";
        _undo.Click += (_, _) => Undo();
        _reset.ToolTip = "Back to the starting screen glow settings. Skills you already have keep their own.";
        _reset.Click += (_, _) => Reset();
        rows.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { _undo, _reset } });
        Content = rows;

        _opened = Read();
        _openedSecond = _settings.ScreenGlowSecond.Clone();
        Refresh();
        // The settings change from elsewhere too (undo all, another character).
        Loaded += (_, _) =>
        {
            _settings.PropertyChanged -= OnChanged;
            _settings.PropertyChanged += OnChanged;
            Refresh();
        };
        Unloaded += (_, _) => _settings.PropertyChanged -= OnChanged;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _opened = Read();
                _openedSecond = _settings.ScreenGlowSecond.Clone();
                Refresh();
            }
        };
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Refresh();

    private Values Read() => new(
        _settings.ScreenGlowColor, _settings.ScreenGlowOnSkipOnly, _settings.ScreenGlowIntensity, _settings.ScreenGlowMilliseconds,
        _settings.ScreenGlowPattern, _settings.ScreenGlowMotion, _settings.ScreenGlowFadeMilliseconds, _settings.ScreenGlowFadeInMilliseconds, _settings.ScreenGlowPatternSpeed,
        _settings.ScreenGlowMotionSpeed, _settings.ScreenGlowRampMilliseconds, _settings.ScreenGlowBarPercent, _settings.ScreenGlowRepeat,
        _settings.ScreenGlowSecond.Signature(),
        _settings.ScreenGlowInBurst, _settings.ScreenGlowInMiniBurst);

    internal static string MotionName(ScreenGlowMotion motion) => motion switch
    {
        ScreenGlowMotion.Pulse => "Pulse",
        ScreenGlowMotion.Heartbeat => "Heartbeat",
        ScreenGlowMotion.Ramp => "Ramp up",
        ScreenGlowMotion.RampDown => "Ramp down",
        ScreenGlowMotion.Swell => "Swell and snap",
        ScreenGlowMotion.Wander => "Wander",
        _ => "Steady",
    };

    internal static string PatternName(ScreenGlowPattern pattern) => pattern switch
    {
        ScreenGlowPattern.Vignette => "Vignette",
        ScreenGlowPattern.Rain => "Rain",
        ScreenGlowPattern.Embers => "Embers",
        ScreenGlowPattern.Aurora => "Aurora",
        ScreenGlowPattern.SparkleEdge => "Sparkle edge",
        ScreenGlowPattern.Scanline => "Scanline",
        ScreenGlowPattern.PetalFall => "Petal drift",
        ScreenGlowPattern.Fireflies => "Fireflies",
        ScreenGlowPattern.Fireworks => "Fireworks",
        ScreenGlowPattern.CinemaBars => "Cinema bars",
        ScreenGlowPattern.CornerBlooms => "Corner blooms",
        ScreenGlowPattern.BladeCuts => "Blade cuts",
        ScreenGlowPattern.Constellation => "Constellation",
        ScreenGlowPattern.ConstellationDrift => "Constellation drift",
        ScreenGlowPattern.Bloom => "Bloom",
        ScreenGlowPattern.Sandstorm => "Sandstorm",
        ScreenGlowPattern.PetalGust => "Petal gust",
        ScreenGlowPattern.Mist => "Drifting mist",
        ScreenGlowPattern.BladeFlurry => "Blade flurry",
        ScreenGlowPattern.SpeedLines => "Speed lines",
        _ => "Edges",
    };

    private void Refresh()
    {
        _filling = true;
        (_everyTime.IsChecked, _skipsOnly.IsChecked) = (!_settings.ScreenGlowOnSkipOnly, _settings.ScreenGlowOnSkipOnly);
        _pattern.SelectedIndex = Math.Max(0, Enum.GetValues<ScreenGlowPattern>().ToList().IndexOf(_settings.ScreenGlowPattern));
        _motion.SelectedIndex = _motion.Items.OfType<ComboBoxItem>().ToList().FindIndex(i => i.Tag is ScreenGlowMotion m && m == _settings.ScreenGlowMotion);
        _speed.Value = _settings.ScreenGlowMotionSpeed;
        _ramp.Value = _settings.ScreenGlowRampMilliseconds;
        _bar.Value = _settings.ScreenGlowBarPercent;
        _repeat.IsChecked = _settings.ScreenGlowRepeat;
        _repeat.Visibility = ScreenGlowLimits.CanRepeat(_settings.ScreenGlowPattern) ? Visibility.Visible : Visibility.Collapsed;
        _barText.Text = $"{_settings.ScreenGlowBarPercent}%";
        if (_barBox is not null)
        {
            _barBox.Visibility = _settings.ScreenGlowPattern == ScreenGlowPattern.CinemaBars ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_speedBox is not null && _rampBox is not null)
        {
            _speedBox.Visibility = ScreenGlowMotions.Repeats(_settings.ScreenGlowMotion) ? Visibility.Visible : Visibility.Collapsed;
            _rampBox.Visibility = ScreenGlowMotions.IsRamp(_settings.ScreenGlowMotion) ? Visibility.Visible : Visibility.Collapsed;
        }
        _fade.Value = _settings.ScreenGlowFadeMilliseconds;
        _fadeIn.Value = _settings.ScreenGlowFadeInMilliseconds;
        _pace.Value = _settings.ScreenGlowPatternSpeed;
        _paceText.Text = $"{_settings.ScreenGlowPatternSpeed}%";
        _fadeInText.Text = $"{_settings.ScreenGlowFadeInMilliseconds} ms";
        (_inBurst.IsChecked, _inMiniBurst.IsChecked) = (_settings.ScreenGlowInBurst, _settings.ScreenGlowInMiniBurst);
        _length.Value = _settings.ScreenGlowMilliseconds;
        _strength.Value = _settings.ScreenGlowIntensity;
        _filling = false;
        _lengthText.Text = $"{_settings.ScreenGlowMilliseconds / 1000.0:0.0} s";
        _strengthText.Text = $"{(int)Math.Round(_settings.ScreenGlowIntensity * 100)}%";
        _speedText.Text = $"{_settings.ScreenGlowMotionSpeed}%";
        _rampText.Text = $"{_settings.ScreenGlowRampMilliseconds / 1000.0:0.0} s";
        _fadeText.Text = $"{_settings.ScreenGlowFadeMilliseconds} ms";
        _summary.Text = $"{_settings.ScreenGlowMilliseconds / 1000.0:0.##} s, {_strengthText.Text}";
        _undo.IsEnabled = _opened is not null && Read() != _opened;
    }

    private void Undo()
    {
        if (_opened is { } then)
        {
            (_settings.ScreenGlowColor, _settings.ScreenGlowOnSkipOnly, _settings.ScreenGlowIntensity, _settings.ScreenGlowMilliseconds) =
                (then.Color, then.SkipOnly, then.Strength, then.Length);
            (_settings.ScreenGlowPattern, _settings.ScreenGlowMotion, _settings.ScreenGlowFadeMilliseconds) = (then.Pattern, then.Motion, then.Fade);
            (_settings.ScreenGlowMotionSpeed, _settings.ScreenGlowRampMilliseconds) = (then.Speed, then.Ramp);
            _settings.ScreenGlowBarPercent = then.Bar;
            _settings.ScreenGlowFadeInMilliseconds = then.FadeIn;
            _settings.ScreenGlowPatternSpeed = then.Pace;
            _settings.ScreenGlowRepeat = then.Repeat;
            if (_openedSecond is not null)
            {
                _settings.ScreenGlowSecond.CopyFrom(_openedSecond);
            }
            (_settings.ScreenGlowInBurst, _settings.ScreenGlowInMiniBurst) = (then.InBurst, then.InMiniBurst);
            Refresh();
        }
    }

    private void Reset()
    {
        (_settings.ScreenGlowColor, _settings.ScreenGlowOnSkipOnly, _settings.ScreenGlowIntensity, _settings.ScreenGlowMilliseconds) =
            (AlertColor.DefaultGlow.ToHex(), true, WatchedSkill.DefaultBorderIntensity, WatchedSkill.DefaultBorderMilliseconds);
        (_settings.ScreenGlowPattern, _settings.ScreenGlowMotion, _settings.ScreenGlowFadeMilliseconds) = (ScreenGlowPattern.Edges, ScreenGlowMotion.Steady, WatchedSkill.DefaultBorderFadeMilliseconds);
        (_settings.ScreenGlowMotionSpeed, _settings.ScreenGlowRampMilliseconds) = (WatchedSkill.DefaultBorderMotionSpeed, WatchedSkill.DefaultBorderRampMilliseconds);
        _settings.ScreenGlowBarPercent = ScreenGlowLimits.DefaultBarPercent;
        _settings.ScreenGlowRepeat = false;
        _settings.ScreenGlowFadeInMilliseconds = ScreenGlowLimits.DefaultFadeInMilliseconds;
        _settings.ScreenGlowPatternSpeed = ScreenGlowLimits.DefaultPatternSpeed;
        _settings.ScreenGlowSecond.CopyFrom(new ScreenGlowOptions());
        (_settings.ScreenGlowInBurst, _settings.ScreenGlowInMiniBurst) = (false, false);
        Refresh();
    }

    // "Label  control  [value]  [All]"
    private static Grid Row(string label, FrameworkElement control, TextBlock? value, ScreenGlowSetting setting, Action<ScreenGlowSetting> applyToAll)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(control, 1);
        control.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(control);
        if (value is not null)
        {
            Grid.SetColumn(value, 2);
            row.Children.Add(value);
        }
        AddApply(row, 3, setting, applyToAll);
        return row;
    }

    private static void AddApply(Grid row, int column, ScreenGlowSetting setting, Action<ScreenGlowSetting> applyToAll)
    {
        const string label = "All";
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        var button = new Button
        {
            Content = label, FontSize = 11, MinWidth = 40, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 1, 8, 2),
            VerticalAlignment = VerticalAlignment.Center, ToolTip = "Apply to all: give every skill this value.",
        };
        button.Click += (_, _) =>
        {
            applyToAll(setting);
            button.Content = "\u2713";
            timer.Stop();
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            button.Content = label;
        };
        Grid.SetColumn(button, column);
        row.Children.Add(button);
    }

    private static CheckBox Chip(string text)
    {
        var box = new CheckBox { Content = text, Margin = new Thickness(4, 0, 0, 0) };
        box.SetResourceReference(StyleProperty, "Chip");
        return box;
    }

    private static TextBlock Value() => new() { MinWidth = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

    private static RadioButton Segment(string text)
    {
        var button = new RadioButton { Content = text };
        button.SetResourceReference(StyleProperty, "Segment");
        return button;
    }
}
