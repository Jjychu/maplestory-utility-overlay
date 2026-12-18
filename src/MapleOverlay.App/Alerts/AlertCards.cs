using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using RadioButton = System.Windows.Controls.RadioButton;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The banner card (the Banners page, under App) and the glow card (Skill notifier "Defaults"): closed they show a one-line summary
/// and a Test button; open, a preview and the choices, with the less used ones under "More options". Every change is
/// saved at once; the services read the settings each time they fire.
/// </summary>
internal abstract class AlertCard : Expander
{
    private readonly ISettingsSection _settings;

    protected AlertCard(ISettingsSection settings, string title, Action test)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        SetResourceReference(StyleProperty, "CardExpander");

        Summary = SettingsUi.Note("");
        Summary.Margin = new Thickness(10, 0, 8, 0);
        Summary.VerticalAlignment = VerticalAlignment.Center;
        Test = SettingsUi.Button("Test", test);
        Test.Margin = new Thickness(0);
        DockPanel.SetDock(Test, Dock.Right);
        var name = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        Header = new DockPanel { Children = { Test, name, Summary } };

        // Edit layout (banner spot) or another page may have changed the values while this one was away.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Reload();
            }
        };
    }

    protected bool Loading { get; private set; }

    internal TextBlock Summary { get; }

    internal Button Test { get; }

    protected AlertSettings Current => _settings.Get<AlertSettings>();

    /// <summary>Shows the saved values in the controls, without saving.</summary>
    internal void Reload()
    {
        Loading = true;
        var value = Current;
        Load(value);
        Loading = false;
        Describe(value);
    }

    protected abstract void Load(AlertSettings value);

    /// <summary>Updates the summary line and the preview.</summary>
    protected abstract void Describe(AlertSettings value);

    protected void Save(Action<AlertSettings> change)
    {
        if (Loading)
        {
            return;
        }
        var value = _settings.Get<AlertSettings>();
        change(value);
        _settings.Set(value);
        Describe(value);
    }

    /// <summary>Saves a group's defaults and shows the result.</summary>
    protected void ResetTo(Action<AlertSettings> toDefaults)
    {
        Save(toDefaults);
        Reload();
    }

    protected static ComboBox Choice<T>(IReadOnlyList<KeyValuePair<T, string>> choices, string toolTip) => new()
    {
        ItemsSource = choices,
        DisplayMemberPath = "Value",
        SelectedValuePath = "Key",
        ToolTip = toolTip,
    };

    protected static Slider Slider(double min, double max, double step, string toolTip) => new()
    {
        Minimum = min,
        Maximum = max,
        SmallChange = step,
        TickFrequency = step,
        IsSnapToTickEnabled = true,
        VerticalAlignment = VerticalAlignment.Center,
        ToolTip = toolTip,
    };

    /// <summary>"Label  [slider]  value".</summary>
    protected static Grid SliderRow(string label, Slider slider, Func<double, string> format, out TextBlock value)
    {
        var text = new TextBlock { Text = format(slider.Value), MinWidth = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, _) => text.Text = format(slider.Value);
        value = text;
        var row = LabelRow(label, slider);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 2);
        row.Children.Add(text);
        return row;
    }

    protected static Grid LabelRow(string label, FrameworkElement control)
    {
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        control.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid
        {
            Margin = new Thickness(0, 3, 0, 3),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(78) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children = { text, control },
        };
        Grid.SetColumn(control, 1);
        return row;
    }

    protected static Border PreviewBox(UIElement content) => new()
    {
        Height = 90,
        CornerRadius = new CornerRadius(8),
        Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x46, 0x55)),
        Child = content,
        Margin = new Thickness(0, 0, 0, 8),
    };
}

internal sealed class BannerSettingsCard : AlertCard
{
    /// <summary>The choices of the "When several banners show" box, in order.</summary>
    internal static readonly IReadOnlyList<KeyValuePair<BannerCombine, string>> CombineChoices =
    [
        new(BannerCombine.Stacked, "Stacked (one under the other)"),
        new(BannerCombine.Overlap, "Slight overlap (earlier ones peek out)"),
        new(BannerCombine.OnTop, "On top (replaces the one before)"),
    ];

    /// <summary>The choices of the "When the same skill is ready again" box, in order.</summary>
    internal static readonly IReadOnlyList<KeyValuePair<BannerRepeat, string>> RepeatChoices =
    [
        new(BannerRepeat.SidewaysOverlap, "Sideways overlap (experimental)"),
        new(BannerRepeat.Counter, "Counter: 2x, 3x (experimental)"),
        new(BannerRepeat.Replace, "Replace (one banner)"),
    ];

    private readonly BannerKind _kind;

    /// <summary>The card's title: the banner source it sets.</summary>
    internal static string TitleOf(BannerKind kind) => kind switch
    {
        BannerKind.Summon => "Summons",
        BannerKind.Burst => "Burst / Mini burst",
        _ => "Skill Notifier",
    };

    /// <param name="banner">The source's banner, used by the Test buttons.</param>
    /// <param name="editLayout">Starts edit layout, where the banner is dragged.</param>
    /// <param name="kind">Which source this card sets: the skill banner (the default), the summon banner or the Burst / Mini burst banner.</param>
    public BannerSettingsCard(ISettingsSection settings, IBannerService banner, Action editLayout, BannerKind kind = BannerKind.Skill)
        : base(settings, TitleOf(kind), () => banner.Show(TestTextFor(kind)))
    {
        ArgumentNullException.ThrowIfNull(editLayout);
        _kind = kind;
        var skill = kind == BannerKind.Skill;

        Placement = new ComboBox
        {
            ItemsSource = Enum.GetValues<BannerPlacement>(),
            ToolTip = "A spot in the game window. Custom is where you dragged it with Edit.",
        };
        Placement.SelectionChanged += (_, _) =>
        {
            if (Placement.SelectedItem is BannerPlacement p)
            {
                Save(s => SetPlacement(s, p));
            }
        };
        Edit = SettingsUi.Button("Edit", editLayout, "Drag the banner over the game.");
        Edit.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(Edit, Dock.Right);
        var placementRow = new DockPanel { Children = { Edit, Placement } };

        BannerSeconds = Slider(AlertSettings.MinBannerSeconds, AlertSettings.MaxBannerSeconds, 0.1, "How long a banner stays.");
        BannerSeconds.Rested(() => Save(s => SetSeconds(s, BannerSeconds.Value)), () => Loading);

        CombineBox = Choice(CombineChoices, skill
            ? "What happens when a banner for another skill appears while one is showing."
            : "What happens when a banner appears while another of this source is showing.");
        CombineBox.SelectionChanged += (_, _) =>
        {
            if (CombineBox.SelectedValue is BannerCombine c)
            {
                Save(s => SetCombine(s, c));
            }
        };
        RepeatBox = Choice(
            RepeatChoices,
            "What a skill's banner does when the same skill is ready again while it still shows. Each repeat restarts the banner's time. "
            + "Sideways overlap and Counter are experimental: very quick skill resets can't be detected.");
        RepeatBox.SelectionChanged += (_, _) => Save(s => s.BannerRepeat = RepeatBox.SelectedValue is BannerRepeat r ? r : s.BannerRepeat);

        var defaults = new AlertSettings();
        TestSeveral = SettingsUi.Button("Test 3 skill banners", () => ShowSeveral(banner, sameSkill: false), "Shows three test banners to see how they combine.");
        TestRepeat = SettingsUi.Button("Test skill repeat", () => ShowSeveral(banner, sameSkill: true), "Shows the same test skill three times, to see how a repeat shows.");
        if (!skill)
        {
            TestSeveral.Content = "Test 3 banners";
        }
        Reset = SettingsUi.Button(
            "Reset banner",
            () => ResetTo(s =>
            {
                if (skill)
                {
                    s.BannerPlacement = defaults.BannerPlacement;
                    s.BannerCombine = defaults.BannerCombine;
                    s.BannerRepeat = defaults.BannerRepeat;
                    s.BannerSeconds = defaults.BannerSeconds;
                }
                else
                {
                    s.SplitBannerSources();
                    var source = SourceOf(s);
                    source.Placement = null;
                    source.Combine = kind == BannerKind.Burst ? BannerCombine.OnTop : BannerCombine.Stacked;
                    source.Seconds = defaults.BannerSeconds;
                }
            }),
            "The choices here go back to their defaults. The spot you dragged the banner to (Custom) and its size stay saved.");

        var preview = BannerService.BuildPreview(BannerMetrics.For(720));
        preview.HorizontalAlignment = HorizontalAlignment.Center;
        preview.VerticalAlignment = VerticalAlignment.Center;
        var children = new List<UIElement>
        {
            PreviewBox(new Viewbox { Child = preview, Margin = new Thickness(10), StretchDirection = StretchDirection.DownOnly }),
            LabelRow("Position", placementRow),
            SliderRow("Time", BannerSeconds, Seconds, out var secondsValue),
            SettingsUi.Label("When several banners show"), CombineBox,
        };
        if (skill)
        {
            children.Add(SettingsUi.Label("When the same skill is ready again"));
            children.Add(RepeatBox);
        }
        children.Add(SettingsUi.Buttons(skill ? [TestSeveral, TestRepeat, Reset] : [TestSeveral, Reset]));
        var content = new StackPanel();
        foreach (var child in children)
        {
            content.Children.Add(child);
        }
        Content = content;
        BannerSecondsValue = secondsValue;
        Reload();
    }

    private static string TestTextFor(BannerKind kind) => kind switch
    {
        BannerKind.Summon => "Summon ending in 5s: this is a test alert",
        BannerKind.Burst => "Burst ready: this is a test alert",
        _ => "Skill ready: this is a test alert",
    };

    /// <summary>This card's source: the summon or burst settings (the skill banner keeps the flat ones).</summary>
    private BannerSourceSettings SourceOf(AlertSettings s) => _kind == BannerKind.Burst ? s.BurstBanner : s.SummonBanner;

    private void SetPlacement(AlertSettings s, BannerPlacement value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerPlacement = value;
            return;
        }
        s.SplitBannerSources();
        SourceOf(s).Placement = value;
    }

    private void SetSeconds(AlertSettings s, double value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerSeconds = value;
            return;
        }
        s.SplitBannerSources();
        SourceOf(s).Seconds = value;
    }

    private void SetCombine(AlertSettings s, BannerCombine value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerCombine = value;
            return;
        }
        s.SplitBannerSources();
        SourceOf(s).Combine = value;
    }

    internal ComboBox Placement { get; }

    internal Button Edit { get; }

    private static string Seconds(double value) => value.ToString("0.0", CultureInfo.InvariantCulture) + " s";

    internal Slider BannerSeconds { get; }

    internal TextBlock BannerSecondsValue { get; }

    internal ComboBox CombineBox { get; }

    internal ComboBox RepeatBox { get; }

    internal Button TestSeveral { get; }

    internal Button TestRepeat { get; }

    internal Button Reset { get; }

    /// <summary>The placement shown: the source's pick, or where the banner sits until one is picked.</summary>
    private BannerPlacement PlacementOf(AlertSettings value) => _kind switch
    {
        BannerKind.Skill => value.BannerPlacement,
        BannerKind.Burst => value.BurstBanner.Placement ?? BannerPlacement.TopCenter,
        _ => value.SummonBanner.Placement ?? BannerPlacement.BelowCenter,
    };

    protected override void Load(AlertSettings value)
    {
        Placement.SelectedItem = PlacementOf(value);
        CombineBox.SelectedValue = _kind switch { BannerKind.Skill => value.BannerCombine, _ => SourceOf(value).Combine };
        RepeatBox.SelectedValue = value.BannerRepeat;
        BannerSeconds.Value = _kind switch { BannerKind.Skill => value.BannerSeconds, _ => SourceOf(value).Seconds };
    }

    protected override void Describe(AlertSettings value) =>
        Summary.Text = $"{Spaced(PlacementOf(value).ToString())}, {Seconds(_kind == BannerKind.Skill ? value.BannerSeconds : SourceOf(value).Seconds)}";

    /// <summary>"TopCenter" as "Top center".</summary>
    private static string Spaced(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>
    /// Three banners 0.5 s apart: for different (test) skills, to see how they combine, or the same test skill three
    /// times, to see how a repeat shows.
    /// </summary>
    private static void ShowSeveral(IBannerService banner, bool sameSkill)
    {
        var shown = 0;
        void Next()
        {
            shown++;
            if (sameSkill)
            {
                banner.Show("Test repeat", icon: null, key: "alerts-test-repeat");
            }
            else
            {
                banner.Show($"Test banner {shown}", icon: null, key: $"alerts-test-{shown}");
            }
        }
        Next();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) =>
        {
            Next();
            if (shown >= 3)
            {
                timer.Stop();
            }
        };
        timer.Start();
    }
}

internal sealed class GlowSettingsCard : AlertCard
{
    private int? _drawnSpeed;
    private DelayedRedraw? _speedRedraw;
    private readonly Canvas _preview = new() { Width = 120, Height = 90, HorizontalAlignment = HorizontalAlignment.Center };

    private readonly IGlowDefaultsChoice? _skillDefaults;
    private GlowValues? _opened;
    private Action? _showSkillDefaults;

    /// <param name="testTarget">The box (client-area pixels) the test glow goes around.</param>
    /// <param name="skillDefaults">The caller's own defaults: colour, when to glow and how to stop.</param>
    public GlowSettingsCard(ISettingsSection settings, IFlashService flash, Func<ClientRect> testTarget,
        IGlowDefaultsChoice? skillDefaults = null, Action<GlowSetting>? applyToAll = null)
        : base(settings, "Glow", () => flash.Flash(testTarget(), ColorOf(skillDefaults), settings.Get<AlertSettings>().GlowStyle))
    {
        ArgumentNullException.ThrowIfNull(testTarget);
        _skillDefaults = skillDefaults;

        GlowStyleBox = Choice<GlowStyle>(
            GlowStyles.All.Select(s => new KeyValuePair<GlowStyle, string>(s.Style, s.Label)).ToList(),
            "How the glow around a ready skill's quickslot cell looks.");
        GlowStyleBox.SelectionChanged += (_, _) => Save(s => s.GlowStyle = GlowStyleBox.SelectedValue is GlowStyle g ? g : s.GlowStyle);

        FlashMilliseconds = Slider(AlertSettings.MinFlashMilliseconds, AlertSettings.MaxFlashMilliseconds, 50, "How long a glow lasts.");
        FlashMilliseconds.Rested(() => Save(s => s.FlashMilliseconds = (int)FlashMilliseconds.Value), () => Loading);
        FlashIntensity = Slider(0.1, 1, 0.05, "How solid the glow is at its brightest.");
        FlashIntensity.Rested(() => Save(s => s.FlashIntensity = FlashIntensity.Value), () => Loading);

        const string stopFadeToolTip =
            "How fast a glow disappears when it is stopped early, above all when you use the skill. 0 is instant. "
            + "Noticing that you used the skill takes a couple of captured frames (about 0.13 s) on top of this.";
        GlowStopFade = Slider(0, AlertSettings.MaxGlowStopFadeMilliseconds, 10, stopFadeToolTip);
        GlowStopFade.Rested(() => Save(s => s.GlowStopFadeMilliseconds = (int)GlowStopFade.Value), () => Loading);

        GlowSpeed = Slider(AlertSettings.MinGlowSpeedPercent, AlertSettings.MaxGlowSpeedPercent, 5, "How fast the moving glow styles go. The soft glow does not move.");
        // Saved once the slider rests: every step would rewrite the settings file and redraw the page.
        GlowSpeed.Rested(() => Save(s => s.GlowSpeedPercent = (int)GlowSpeed.Value), () => Loading);

        var defaults = new AlertSettings();
        Reset = SettingsUi.Button(
            "Reset glow",
            () =>
            {
                if (_skillDefaults is { } own)
                {
                    (own.GlowColor, own.GlowOnSkipOnly, own.GlowUntilUsed, own.GlowUntilUsedLimitSeconds) =
                        (AlertColor.DefaultGlow.ToHex(), false, false, MapleOverlay.Features.SkillNotifier.SkillNotifierSettings.DefaultGlowUntilUsedLimitSeconds);
                }
                ResetTo(s =>
                {
                    s.FlashMilliseconds = defaults.FlashMilliseconds;
                    s.FlashIntensity = defaults.FlashIntensity;
                    s.GlowStyle = defaults.GlowStyle;
                    s.GlowStopFadeMilliseconds = defaults.GlowStopFadeMilliseconds;
                    s.GlowSpeedPercent = defaults.GlowSpeedPercent;
                });
            },
            "Back to the starting glow settings. Skills you already have keep their own.");

        Undo = SettingsUi.Button("Undo glow", UndoGlow, "Back to how these were when you opened them. Skills you already have keep their own.");

        var speedValue = new TextBlock { Text = $"{(int)GlowSpeed.Value}%", MinWidth = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        GlowSpeed.ValueChanged += (_, _) => speedValue.Text = $"{(int)GlowSpeed.Value}%";
        GlowSpeed.Width = 60;
        GlowSpeed.Margin = new Thickness(4, 0, 4, 0);
        var speedLabel = new TextBlock { Text = "Speed", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var styleRow = LabelRow("Style", new StackPanel { Orientation = Orientation.Horizontal, Children = { GlowStyleBox, speedLabel, GlowSpeed, speedValue } });
        var lengthRow = SliderRow("Length", FlashMilliseconds, v => (v / 1000).ToString("0.##", CultureInfo.InvariantCulture) + " s", out var lengthValue);
        var strengthRow = SliderRow("Strength", FlashIntensity, Percent, out var strengthValue);
        var fadeRow = SliderRow("Fade when used", GlowStopFade, v => $"{(int)v} ms", out var stopFadeValue);
        if (applyToAll is not null)
        {
            AddApplyButton(styleRow, GlowSetting.Style, applyToAll);
            AddApplyButton(lengthRow, GlowSetting.Length, applyToAll);
            AddApplyButton(strengthRow, GlowSetting.Strength, applyToAll);
            AddApplyButton(fadeRow, GlowSetting.FadeWhenUsed, applyToAll);
        }

        var rows = new StackPanel();
        rows.Children.Add(styleRow);
        if (skillDefaults is not null)
        {
            AddSkillRows(rows, skillDefaults, lengthRow, applyToAll);
        }
        else
        {
            rows.Children.Add(lengthRow);
        }

        Content = new StackPanel
        {
            Children =
            {
                new TextBlock
                {
                    Text = "'All' applies the setting to every skill.",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 8),
                    Opacity = 0.7,
                },
                PreviewBox(_preview),
                rows,
                strengthRow,
                fadeRow,
                SettingsUi.Buttons(Undo, Reset),
            },
        };
        GlowLengthValue = lengthValue;
        GlowStrengthValue = strengthValue;
        GlowStopFadeValue = stopFadeValue;
        GlowSpeedValue = speedValue;
        Reload();

        // What "Undo glow" goes back to: the values each time the card comes on screen.
        _opened = Read();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _opened = Read();
                ShowUndo();
                DrawPreview(Current);
            }
            else
            {
                // The preview's loops run for ever: stop them while the page is away.
                _speedRedraw?.Cancel();
                GlowPreview.Clear(_preview);
            }
        };
        ShowUndo();
    }

    private GlowValues Read()
    {
        var s = Current;
        return new(
            s.GlowStyle, s.FlashMilliseconds, s.FlashIntensity, s.GlowStopFadeMilliseconds, s.GlowSpeedPercent,
            _skillDefaults?.GlowColor, _skillDefaults?.GlowOnSkipOnly ?? false, _skillDefaults?.GlowUntilUsed ?? false,
            _skillDefaults?.GlowUntilUsedLimitSeconds ?? 0);
    }

    private void ShowUndo() => Undo.IsEnabled = _opened is not null && Read() != _opened;

    private void UndoGlow()
    {
        if (_opened is not { } then)
        {
            return;
        }
        if (_skillDefaults is { } own)
        {
            (own.GlowColor, own.GlowOnSkipOnly, own.GlowUntilUsed, own.GlowUntilUsedLimitSeconds) =
                (then.Color!, then.SkipOnly, then.UntilUsed, then.Limit);
        }
        ResetTo(s =>
        {
            s.GlowStyle = then.Style;
            s.FlashMilliseconds = then.Length;
            s.FlashIntensity = then.Strength;
            s.GlowStopFadeMilliseconds = then.Fade;
            s.GlowSpeedPercent = then.Speed;
        });
    }

    private sealed record GlowValues(
        GlowStyle Style, int Length, double Strength, int Fade, int Speed, string? Color, bool SkipOnly, bool UntilUsed, int Limit);

    // Colour, "When", "Lasts" and the slider that goes with it: as on a skill, in the same order.
    private void AddSkillRows(StackPanel rows, IGlowDefaultsChoice own, Grid lengthRow, Action<GlowSetting>? applyToAll)
    {
        var colour = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } } };
        colour.Children.Add(new ColorOptionsView(own, own, labelWidth: 78) { VerticalAlignment = VerticalAlignment.Center });
        var when = Choices("When", "Every time", "Skips only", v => own.GlowOnSkipOnly = v, out var whenOff, out var whenOn);
        var stops = Choices("Lasts", "Set time", "Until used", v => own.GlowUntilUsed = v, out var stopsOff, out var stopsOn);
        var limit = Slider(1, 60, 1, "Stops at the latest after this long, in case the use wasn't seen.");
        limit.Rested(() => own.GlowUntilUsedLimitSeconds = (int)limit.Value);
        var limitRow = SliderRow("At most", limit, v => $"{(int)v} s", out _);
        if (applyToAll is not null)
        {
            AddApplyButton(colour, GlowSetting.Color, applyToAll);
            AddApplyButton(when, GlowSetting.GlowWhen, applyToAll);
            AddApplyButton(stops, GlowSetting.Stops, applyToAll);
            AddApplyButton(limitRow, GlowSetting.Limit, applyToAll);
        }
        var note = new TextBlock { Text = "Using the skill always ends it.", Margin = new Thickness(78, 0, 0, 6) };
        note.SetResourceReference(FrameworkElement.StyleProperty, "Muted");
        foreach (var row in new UIElement[] { colour, when, stops, note, lengthRow, limitRow })
        {
            rows.Children.Add(row);
        }
        LimitSlider = limit;

        _showSkillDefaults = () =>
        {
            (whenOff.IsChecked, whenOn.IsChecked) = (!own.GlowOnSkipOnly, own.GlowOnSkipOnly);
            (stopsOff.IsChecked, stopsOn.IsChecked) = (!own.GlowUntilUsed, own.GlowUntilUsed);
            limit.Value = own.GlowUntilUsedLimitSeconds;
            lengthRow.Visibility = own.GlowUntilUsed ? Visibility.Collapsed : Visibility.Visible;
            limitRow.Visibility = own.GlowUntilUsed ? Visibility.Visible : Visibility.Collapsed;
            DrawPreview(Current);
            ShowUndo();
        };
        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => _showSkillDefaults();
        Loaded += (_, _) =>
        {
            own.PropertyChanged -= OnChanged;
            own.PropertyChanged += OnChanged;
            _showSkillDefaults();
        };
        Unloaded += (_, _) => own.PropertyChanged -= OnChanged;
    }

    private Grid Choices(string label, string off, string on, Action<bool> set, out RadioButton first, out RadioButton second)
    {
        RadioButton Segment(string text, bool value)
        {
            var button = new RadioButton { Content = text };
            button.SetResourceReference(StyleProperty, "Segment");
            button.Checked += (_, _) =>
            {
                if (!Loading)
                {
                    set(value);
                    _showSkillDefaults?.Invoke();
                }
            };
            return button;
        }
        first = Segment(off, false);
        second = Segment(on, true);
        return LabelRow(label, new WrapPanel { Children = { first, second } });
    }

    private static AlertColor ColorOf(IGlowColorChoice? choice) => AlertColor.ParseOr(choice?.GlowColor, AlertColor.DefaultGlow);

    /// <summary>"Apply to all" at the end of a row; it says "Applied" for a moment, as the skills' cards may be closed.</summary>
    private void AddApplyButton(Grid row, GlowSetting setting, Action<GlowSetting> applyToAll)
    {
        const string label = "All";
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        Button button = null!;
        button = SettingsUi.Button(
            label,
            () =>
            {
                applyToAll(setting);
                button.Content = "✓";
                timer.Stop();
                timer.Start();
            },
            "Apply to all: give every skill on this page this value.");
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            button.Content = label;
        };
        button.Margin = new Thickness(8, 0, 0, 0);
        button.Padding = new Thickness(8, 1, 8, 2);
        button.FontSize = 11;
        button.MinWidth = 40;
        button.VerticalAlignment = VerticalAlignment.Center;
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(button, row.ColumnDefinitions.Count - 1);
        row.Children.Add(button);
        ApplyButtons[setting] = button;
    }

    internal Slider? LimitSlider { get; private set; }

    internal Dictionary<GlowSetting, Button> ApplyButtons { get; } = [];

    internal ComboBox GlowStyleBox { get; }

    internal Slider FlashMilliseconds { get; }

    internal Slider FlashIntensity { get; }

    internal Slider GlowStopFade { get; }

    internal Slider GlowSpeed { get; }

    internal TextBlock GlowLengthValue { get; }

    internal TextBlock GlowStrengthValue { get; }

    internal TextBlock GlowStopFadeValue { get; }

    internal TextBlock GlowSpeedValue { get; }

    internal Button Undo { get; }

    internal Button Reset { get; }

    protected override void Load(AlertSettings value)
    {
        GlowStyleBox.SelectedValue = value.GlowStyle;
        FlashMilliseconds.Value = value.FlashMilliseconds;
        FlashIntensity.Value = value.FlashIntensity;
        GlowStopFade.Value = value.GlowStopFadeMilliseconds;
        GlowSpeed.Value = value.GlowSpeedPercent;
        _showSkillDefaults?.Invoke();
    }

    protected override void Describe(AlertSettings value)
    {
        var style = GlowStyles.All.First(s => s.Style == value.GlowStyle).Label;
        var seconds = (value.FlashMilliseconds / 1000.0).ToString("0.##", CultureInfo.InvariantCulture);
        Summary.Text = $"{style}, {seconds} s, {Percent(value.FlashIntensity)}";
        DrawPreview(value);
        ShowUndo();
    }

    private static string Percent(double value) => $"{(int)Math.Round(value * 100)}%";

    /// <summary>A sample cell with the chosen glow around it, at the chosen strength.</summary>
    private void DrawPreview(AlertSettings value)
    {
        // A speed change is drawn once the slider rests (or after a second of dragging): redrawing on every step costs CPU.
        if (_drawnSpeed is { } drawn && drawn != value.GlowSpeedPercent)
        {
            _speedRedraw ??= new DelayedRedraw(() => DrawPreview(Current, now: true));
            _speedRedraw.Request();
            return;
        }
        DrawPreview(value, now: true);
    }

    private void DrawPreview(AlertSettings value, bool now)
    {
        _speedRedraw?.Cancel();
        _drawnSpeed = value.GlowSpeedPercent;
        GlowPreview.Draw(_preview, value.GlowStyle, ColorOf(_skillDefaults), value.FlashIntensity, value.GlowSpeedPercent / 100.0);
    }
}

/// <summary>A sample cell with a glow around it, following one thing's own style, colour and strength.</summary>
internal sealed class GlowPreview : Canvas
{
    private readonly IGlowPreviewChoice _choice;
    private readonly DelayedRedraw _speedRedraw;

    public GlowPreview(IGlowPreviewChoice choice)
    {
        _choice = choice ?? throw new ArgumentNullException(nameof(choice));
        Width = 120;
        Height = 90;
        ClipToBounds = true;
        _speedRedraw = new DelayedRedraw(() =>
        {
            if (IsVisible)
            {
                Redraw();
            }
        });

        // Subscribed only while shown: what is edited outlives every copy of the preview.
        Loaded += (_, _) =>
        {
            _choice.PropertyChanged -= OnChanged;
            _choice.PropertyChanged += OnChanged;
            Redraw();
        };
        Unloaded += (_, _) =>
        {
            _choice.PropertyChanged -= OnChanged;
            _speedRedraw.Cancel();
            Clear(this);
        };
        // The animations loop for ever, so draw only while the preview can be seen (a collapsed tab or page is not).
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Redraw();
            }
            else
            {
                Clear(this);
            }
        };
    }

    /// <summary>Stops the preview's animations and removes what it drew.</summary>
    internal static void Clear(Canvas canvas)
    {
        AlertAnimations.Stop(canvas);
        canvas.Children.Clear();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IGlowPreviewChoice.GlowStyle) or nameof(IGlowPreviewChoice.GlowColor)
            or nameof(IGlowPreviewChoice.GlowIntensity))
        {
            Redraw();
        }
        else if (e.PropertyName is nameof(IGlowPreviewChoice.GlowSpeedPercent))
        {
            _speedRedraw.Request();
        }
    }

    private void Redraw()
    {
        _speedRedraw.Cancel();
        Draw(
        this, _choice.GlowStyle ?? Core.Alerts.GlowStyle.SoftGlow,
        AlertColor.ParseOr(_choice.GlowColor, AlertColor.DefaultGlow), _choice.GlowIntensity, _choice.GlowSpeedPercent / 100.0);
    }

    internal static void Draw(Canvas canvas, GlowStyle style, AlertColor color, double intensity, double speed = 1)
    {
        AlertAnimations.Stop(canvas);
        canvas.Children.Clear();
        var cell = new ClientRect(40, 25, 40, 40);
        var square = new Border
        {
            Width = cell.Width,
            Height = cell.Height,
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromRgb(0x6B, 0x5B, 0x95)),
        };
        Canvas.SetLeft(square, cell.X);
        Canvas.SetTop(square, cell.Y);
        canvas.Children.Add(square);
        if (GlowLayout.For(new PixelRect(0, 0, 120, 90), cell, style) is not { } glow)
        {
            return;
        }
        var visual = new Grid
        {
            Width = glow.Bounds.Width,
            Height = glow.Bounds.Height,
            Opacity = intensity,
            Children = { FlashService.BuildVisual(style, color, glow, cell, 1, speed) },
        };
        Canvas.SetLeft(visual, glow.Bounds.X);
        Canvas.SetTop(visual, glow.Bounds.Y);
        canvas.Children.Add(visual);
    }
}
