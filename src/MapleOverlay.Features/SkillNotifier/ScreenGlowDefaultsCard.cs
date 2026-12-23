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
    private readonly CheckBox _inBurst = Chip("Burst");
    private readonly CheckBox _inMiniBurst = Chip("Mini burst");
    private readonly Button _undo = new() { Content = "Undo screen glow", Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _reset = new() { Content = "Reset screen glow" };
    private Values? _opened;
    private ScreenGlowOptions? _openedSecond;
    private bool _filling;

    private sealed record Values(
        string Color, bool SkipOnly, double Strength, int Length, ScreenGlowPattern Pattern, ScreenGlowMotion Motion, int Fade, int FadeIn, int Pace, int Speed, int Ramp, int Bar, bool Repeat, int Corners, string Second, bool InBurst, bool InMiniBurst);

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

        // The same panel as a skill's own screen glow options.
        if (alerts?.CreateScreenGlowOptions(_settings.ScreenGlowDefaultOptions, _settings) is UIElement panel)
        {
            rows.Children.Add(panel);
        }
        var give = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        give.Children.Add(new TextBlock { Text = "Give every skill", Width = LabelWidth, VerticalAlignment = VerticalAlignment.Center });
        AddApply(give, "Pattern and movement", ScreenGlowSetting.Look, applyToAll);
        AddApply(give, "Colour", ScreenGlowSetting.Color, applyToAll);
        AddApply(give, "Strength", ScreenGlowSetting.Strength, applyToAll);
        AddApply(give, "Stays", ScreenGlowSetting.Length, applyToAll);
        AddApply(give, "Fades", ScreenGlowSetting.Fade, applyToAll);
        rows.Children.Add(give);

        rows.Children.Add(Row("When", new WrapPanel { Children = { _everyTime, _skipsOnly } }, null, ScreenGlowSetting.When, applyToAll));
        var note = new TextBlock { Text = "Using the skill always ends it.", Margin = new Thickness(LabelWidth, -4, 0, 6) };
        note.SetResourceReference(StyleProperty, "Muted");
        rows.Children.Add(note);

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
        _settings.ScreenGlowMotionSpeed, _settings.ScreenGlowRampMilliseconds, _settings.ScreenGlowBarPercent, _settings.ScreenGlowRepeat, _settings.ScreenGlowCorners,
        _settings.ScreenGlowSecond.Signature(),
        _settings.ScreenGlowInBurst, _settings.ScreenGlowInMiniBurst);

    private void Refresh()
    {
        _filling = true;
        (_everyTime.IsChecked, _skipsOnly.IsChecked) = (!_settings.ScreenGlowOnSkipOnly, _settings.ScreenGlowOnSkipOnly);
        (_inBurst.IsChecked, _inMiniBurst.IsChecked) = (_settings.ScreenGlowInBurst, _settings.ScreenGlowInMiniBurst);
        _filling = false;
        _summary.Text = $"{_settings.ScreenGlowMilliseconds / 1000.0:0.##} s, {(int)Math.Round(_settings.ScreenGlowIntensity * 100)}%";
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
            _settings.ScreenGlowCorners = then.Corners;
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
        _settings.ScreenGlowCorners = (int)ScreenCorners.All;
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
        var apply = new Grid();
        AddApply(apply, "All", setting, applyToAll);
        Grid.SetColumn(apply, 3);
        row.Children.Add(apply);
        return row;
    }

    private static void AddApply(System.Windows.Controls.Panel into, string label, ScreenGlowSetting setting, Action<ScreenGlowSetting> applyToAll)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        var button = new Button
        {
            Content = label, FontSize = 11, MinWidth = 40, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(8, 1, 8, 2),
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
        into.Children.Add(button);
    }

    private static CheckBox Chip(string text)
    {
        var box = new CheckBox { Content = text, Margin = new Thickness(4, 0, 0, 0) };
        box.SetResourceReference(StyleProperty, "Chip");
        return box;
    }

    private static RadioButton Segment(string text)
    {
        var button = new RadioButton { Content = text };
        button.SetResourceReference(StyleProperty, "Segment");
        return button;
    }
}
