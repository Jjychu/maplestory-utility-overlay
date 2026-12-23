using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Alerts;
using Orientation = System.Windows.Controls.Orientation;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// One thing's own screen glow: pattern, motion (with its speed, or for the ramps the time they take), colour, strength,
/// max duration and fade. The same controls and words on every page that has a screen glow.
/// </summary>
internal sealed class ScreenGlowOptionsView : StackPanel
{
    private const double Label = 90;

    private readonly IScreenGlowChoice _choice;
    private readonly ComboBox _pattern = new() { MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox _motion = new() { Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Slider _strength = Slide(ScreenGlowLimits.MinIntensity, ScreenGlowLimits.MaxIntensity, 0.05);
    private readonly Slider _duration = Slide(AlertSettings.GlowDurationStepMilliseconds, ScreenGlowLimits.MaxMilliseconds, AlertSettings.GlowDurationStepMilliseconds);
    private readonly Slider _fade = Slide(0, ScreenGlowLimits.MaxFadeMilliseconds, 10);
    private readonly Slider _fadeIn = Slide(0, ScreenGlowLimits.MaxFadeInMilliseconds, 10);
    private readonly Slider _lead = Slide(0, ScreenGlowLimits.MaxLeadSeconds, 1);
    private readonly TextBlock _fadeInText = Value(60);
    private readonly TextBlock _leadText = Value(60);
    private readonly Slider _pace = Slide(ScreenGlowLimits.MinPatternSpeed, ScreenGlowLimits.MaxPatternSpeed, 5);
    private readonly TextBlock _paceText = Value(60);
    private readonly DockPanel _paceRow;
    private readonly Slider _speed = Slide(ScreenGlowLimits.MinMotionSpeed, ScreenGlowLimits.MaxMotionSpeed, 5);
    private readonly Slider _ramp = Slide(ScreenGlowLimits.MinRampMilliseconds, ScreenGlowLimits.MaxRampMilliseconds, 100);
    private readonly Slider _bar = Slide(ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent, 1);
    private readonly CheckBox _repeat = new() { Content = "Loop", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _strengthText = Value(60);
    private readonly TextBlock _durationText = Value(60);
    private readonly TextBlock _fadeText = Value(60);
    private readonly TextBlock _speedText = Value(44);
    private readonly TextBlock _rampText = Value(44);
    private readonly TextBlock _barText = Value(44);
    private readonly StackPanel _speedBox;
    private readonly StackPanel _rampBox;
    private readonly StackPanel _barBox;
    private readonly HashSet<Slider> _moving = [];
    private bool _filling;

    private readonly Func<ScreenGlowPattern>? _primary;
    private readonly INotifyPropertyChanged? _owner;
    private readonly StackPanel _rest = new();
    private readonly TextBlock _patternLabel;
    private bool? _listsFrames;

    /// <summary>With <paramref name="primary"/>, the controls are for a second layer: its patterns are the other kind than the first's, or none.</summary>
    public ScreenGlowOptionsView(IScreenGlowChoice choice, IRecentColors recent, Func<ScreenGlowPattern>? primary = null, INotifyPropertyChanged? owner = null, bool startEarly = false)
    {
        _primary = primary;
        _owner = owner;
        Margin = new Thickness(0, primary is null ? 0 : 8, 0, 0);
        _choice = choice ?? throw new ArgumentNullException(nameof(choice));
        ArgumentNullException.ThrowIfNull(recent);

        FillPatterns();
        foreach (var motion in ScreenGlowNames.Motions)
        {
            _motion.Items.Add(new ComboBoxItem { Content = ScreenGlowNames.Motion(motion), Tag = motion });
        }
        _motion.ToolTip = "How its strength moves: holding steady, breathing, beating, swelling and snapping, wandering or building up.";
        _pattern.SelectionChanged += (_, _) =>
        {
            if (_filling || _pattern.SelectedItem is not ComboBoxItem item)
            {
                return;
            }
            if (item.Tag is ScreenGlowPattern chosen)
            {
                _choice.Pattern = chosen;
            }
            if (_primary is not null && _choice is ScreenGlowOptions second)
            {
                second.Enabled = item.Tag is ScreenGlowPattern;
                Refresh();
            }
        };
        _motion.SelectionChanged += (_, _) =>
        {
            if (!_filling && _motion.SelectedItem is ComboBoxItem { Tag: ScreenGlowMotion chosen })
            {
                _choice.Motion = chosen;
            }
        };
        Rested(_strength, () => _choice.Intensity = _strength.Value, () => _strengthText.Text = $"{(int)Math.Round(_strength.Value * 100)}%");
        Rested(_duration, () => _choice.Milliseconds = (int)_duration.Value, () => _durationText.Text = $"{_duration.Value / 1000.0:0.0} s");
        Rested(_fade, () => _choice.FadeMilliseconds = (int)_fade.Value, () => _fadeText.Text = $"{(int)_fade.Value} ms");
        Rested(_speed, () => _choice.MotionSpeed = (int)_speed.Value, () => _speedText.Text = $"{(int)_speed.Value}%");
        Rested(_ramp, () => _choice.RampMilliseconds = (int)_ramp.Value, () => _rampText.Text = $"{_ramp.Value / 1000.0:0.0} s");
        Rested(_bar, () => _choice.BarPercent = (int)_bar.Value, () => _barText.Text = $"{(int)_bar.Value}%");
        Rested(_fadeIn, () => _choice.FadeInMilliseconds = (int)_fadeIn.Value, () => _fadeInText.Text = $"{(int)_fadeIn.Value} ms");
        Rested(_lead, () => ((ScreenGlowOptions)_choice).LeadSeconds = (int)_lead.Value, () => _leadText.Text = LeadText((int)_lead.Value));
        Rested(_pace, () => _choice.PatternSpeed = (int)_pace.Value, () => _paceText.Text = $"{(int)_pace.Value}%");
        _pace.ToolTip = "How fast the pattern itself moves or builds up.";
        _fadeIn.ToolTip = "How long the screen glow takes to come up. 0: at once.";
        _lead.ToolTip = "Show this layer this long before it is ready. Off: when it is ready.";
        _repeat.ToolTip = "Ticked: it builds up, goes and starts over. Not ticked: it builds up once and stays.";
        _repeat.Click += (_, _) => _choice.Repeat = _repeat.IsChecked == true;
        _duration.ToolTip = "How long the screen glow lasts at most. Where something can end it early (using the skill), that ends it.";
        _fade.ToolTip = "How long the screen glow takes to fade out at the end. 0: gone at once.";

        _speed.Width = _ramp.Width = _bar.Width = 60;
        _barBox = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), ToolTip = "How far each bar reaches in, as a share of the screen's height",
            Children = { new TextBlock { Text = "Size", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, _bar, _barText },
        };
        _speedBox = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), ToolTip = "How fast the motion repeats",
            Children = { new TextBlock { Text = "Speed", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, _speed, _speedText },
        };
        _rampBox = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), ToolTip = "How long it takes to reach full strength",
            Children = { new TextBlock { Text = "Time", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, _ramp, _rampText },
        };

        var patternRow = Row(primary is null ? "Pattern" : "Add", new WrapPanel { Children = { _pattern, _barBox, _repeat } }, null);
        _patternLabel = (TextBlock)patternRow.Children[0];
        Children.Add(patternRow);
        _paceRow = Row("Pattern speed", _pace, _paceText);
        _rest.Children.Add(_paceRow);
        _rest.Children.Add(Row("Motion", new StackPanel { Orientation = Orientation.Horizontal, Children = { _motion, _speedBox, _rampBox } }, null));
        _rest.Children.Add(new ColorOptionsView(choice, recent, Label));
        _rest.Children.Add(Row("Strength", _strength, _strengthText));
        _rest.Children.Add(Row("Max duration", _duration, _durationText));
        _rest.Children.Add(Row("Fade in", _fadeIn, _fadeInText));
        _rest.Children.Add(Row("Fade out", _fade, _fadeText));
        if (startEarly && choice is ScreenGlowOptions)
        {
            _rest.Children.Add(Row("Start early", _lead, _leadText));
        }
        Children.Add(_rest);
        if (primary is null && choice.Second is { } layer)
        {
            Children.Add(new ScreenGlowOptionsView(layer, recent, () => choice.Pattern, choice));
        }

        Loaded += (_, _) =>
        {
            _choice.PropertyChanged -= OnChanged;
            _choice.PropertyChanged += OnChanged;
            if (_owner is not null)
            {
                _owner.PropertyChanged -= OnChanged;
                _owner.PropertyChanged += OnChanged;
            }
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            _choice.PropertyChanged -= OnChanged;
            if (_owner is not null)
            {
                _owner.PropertyChanged -= OnChanged;
            }
        };
        Refresh();
    }

    private static string LeadText(int seconds) => seconds == 0 ? "Off" : $"{seconds} s";

    private void FillPatterns()
    {
        bool? frames = _primary is null ? null : !ScreenGlowLimits.IsFrame(_primary());
        if (_pattern.Items.Count > 0 && frames == _listsFrames)
        {
            return;
        }
        _listsFrames = frames;
        _pattern.Items.Clear();
        if (frames is not null)
        {
            _pattern.Items.Add(new ComboBoxItem { Content = "None" });
        }
        foreach (var pattern in Enum.GetValues<ScreenGlowPattern>().Where(p => frames is null || ScreenGlowLimits.IsFrame(p) == frames))
        {
            _pattern.Items.Add(new ComboBoxItem { Content = ScreenGlowNames.Pattern(pattern), Tag = pattern });
        }
    }

    // The value shows at every step; the setting changes once the slider rests (each step would rewrite the settings file).
    private void Rested(Slider slider, Action apply, Action show)
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _moving.Remove(slider);
            apply();
        };
        slider.ValueChanged += (_, _) =>
        {
            if (_filling)
            {
                return;
            }
            show();
            _moving.Add(slider);
            timer.Stop();
            timer.Start();
        };
    }

    private static Slider Slide(double min, double max, double step) => new()
    {
        Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
    };

    private static TextBlock Value(double width) =>
        new() { Width = width, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

    private static DockPanel Row(string label, FrameworkElement control, TextBlock? value)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var caption = new TextBlock { Text = label, Width = Label, VerticalAlignment = VerticalAlignment.Center };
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

    private void Show(Slider slider, double value, TextBlock text, string shown)
    {
        if (_moving.Contains(slider))
        {
            return;
        }
        slider.Value = value;
        text.Text = shown;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        _filling = true;
        FillPatterns();
        var on = _primary is null || (_choice is ScreenGlowOptions { Enabled: true } && ScreenGlowLimits.IsFrame(_choice.Pattern) == _listsFrames);
        _pattern.SelectedItem = on
            ? _pattern.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is ScreenGlowPattern p && p == _choice.Pattern)
            : _pattern.Items[0];
        if (_primary is not null)
        {
            _patternLabel.Text = _listsFrames == true ? "Add frame" : "Add effect";
        }
        _rest.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _motion.SelectedIndex = Math.Max(0, ScreenGlowNames.Motions.ToList().IndexOf(_choice.Motion));
        // A slider the player is still moving keeps its place: another one's change (saved a moment later) refreshes this
        // page too, and must not pull it back to the value saved so far.
        Show(_strength, _choice.Intensity, _strengthText, $"{(int)Math.Round(_choice.Intensity * 100)}%");
        Show(_duration, _choice.Milliseconds, _durationText, $"{_choice.Milliseconds / 1000.0:0.0} s");
        Show(_fade, _choice.FadeMilliseconds, _fadeText, $"{_choice.FadeMilliseconds} ms");
        Show(_speed, _choice.MotionSpeed, _speedText, $"{_choice.MotionSpeed}%");
        Show(_ramp, _choice.RampMilliseconds, _rampText, $"{_choice.RampMilliseconds / 1000.0:0.0} s");
        Show(_bar, _choice.BarPercent, _barText, $"{_choice.BarPercent}%");
        Show(_fadeIn, _choice.FadeInMilliseconds, _fadeInText, $"{_choice.FadeInMilliseconds} ms");
        if (_choice is ScreenGlowOptions layer)
        {
            Show(_lead, layer.LeadSeconds, _leadText, LeadText(layer.LeadSeconds));
        }
        Show(_pace, _choice.PatternSpeed, _paceText, $"{_choice.PatternSpeed}%");
        _paceRow.Visibility = ScreenGlowLimits.Moves(_choice.Pattern) ? Visibility.Visible : Visibility.Collapsed;
        _repeat.IsChecked = _choice.Repeat;
        _filling = false;
        _speedBox.Visibility = ScreenGlowMotions.Repeats(_choice.Motion) ? Visibility.Visible : Visibility.Collapsed;
        _rampBox.Visibility = ScreenGlowMotions.IsRamp(_choice.Motion) ? Visibility.Visible : Visibility.Collapsed;
        _barBox.Visibility = on && _choice.Pattern == ScreenGlowPattern.CinemaBars ? Visibility.Visible : Visibility.Collapsed;
        _repeat.Visibility = on && ScreenGlowLimits.CanRepeat(_choice.Pattern) ? Visibility.Visible : Visibility.Collapsed;
    }
}
