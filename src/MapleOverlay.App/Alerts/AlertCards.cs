using MapleOverlay.App.Theme;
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
using MapleOverlay.Features.Common;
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

    protected static NumberBox Number(double min, double max, double step, string toolTip) => new()
    {
        Minimum = min,
        Maximum = max,
        SmallChange = step,
        ToolTip = toolTip,
    };

    /// <summary>"Label  [value]".</summary>
    protected static Grid NumberRow(string label, NumberBox box)
    {
        box.Label = label;
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        return LabelRow(label, box);
    }

    protected static Grid LabelRow(string label, FrameworkElement control)
    {
        var text = new TextBlock { Text = label, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        control.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid
        {
            Margin = new Thickness(0, 3, 0, 3),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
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
        BannerKind.Burst => "Burst / Mini Burst",
        BannerKind.BossBind => "Boss Bind",
        BannerKind.Fight => "Damage Graph",
        BannerKind.Character => "Character Detection",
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
        Edit.Margin = new Thickness(8, 3, 16, 3);
        Placement.Width = 140;

        BannerSeconds = Number(AlertSettings.MinBannerSeconds, AlertSettings.MaxBannerSeconds, 0.1, "How long a banner stays.");
        (BannerSeconds.NumberFormat, BannerSeconds.Unit) = ("0.0", " s");
        BannerSeconds.Rested(() => Save(s => SetSeconds(s, BannerSeconds.Value)), () => Loading);

        BannerOpacity = Number(AlertSettings.MinBannerOpacity, AlertSettings.MaxBannerOpacity, 5, "How solid the banner is: lower lets more of the game through.");
        (BannerOpacity.Unit, BannerOpacity.Label) = ("%", "Opacity");
        System.Windows.Automation.AutomationProperties.SetName(BannerOpacity, "Opacity");
        BannerOpacity.Rested(() => Save(s => SetOpacity(s, (int)Math.Round(BannerOpacity.Value))), () => Loading);
        // The preview follows while the slider moves.
        _preview.SetBinding(OpacityProperty, new System.Windows.Data.Binding(nameof(NumberBox.Value)) { Source = BannerOpacity, Converter = new Percent() });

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

        StyleBox = Choice(BannerLooks.Choices, "How the banner looks. The colour works with every style.");
        StyleBox.Width = 140;
        StyleBox.HorizontalAlignment = HorizontalAlignment.Left;
        StyleBox.SelectionChanged += (_, _) =>
        {
            if (StyleBox.SelectedValue is BannerStyle style && !Loading)
            {
                Save(s => SetStyle(s, style));
                ShowLook(LookOf(Current));
            }
        };

        EntryAnimation = SettingsUi.Switch("Entry Animation", isChecked: true, on =>
        {
            if (!Loading)
            {
                Save(s => SetSkipEntry(s, !on));
                ShowLook(LookOf(Current)); // plays it, or not
            }
        });
        EntryAnimation.ToolTip = "Off: the banner appears at once in its full look. It still fades out.";

        var defaults = new AlertSettings();
        TestSeveral = SettingsUi.Button("Test 3 Skill Banners", () => ShowSeveral(banner, sameSkill: false), "Shows three test banners to see how they combine.");
        TestRepeat = SettingsUi.Button("Test Skill Repeat", () => ShowSeveral(banner, sameSkill: true), "Shows the same test skill three times, to see how a repeat shows.");
        if (!skill)
        {
            TestSeveral.Content = "Test 3 Banners";
        }
        Reset = SettingsUi.Button(
            "Reset Banner",
            () => ResetTo(s =>
            {
                if (skill)
                {
                    s.BannerPlacement = defaults.BannerPlacement;
                    s.BannerCombine = defaults.BannerCombine;
                    s.BannerRepeat = defaults.BannerRepeat;
                    s.BannerSeconds = defaults.BannerSeconds;
                    s.BannerOpacity = defaults.BannerOpacity;
                    s.BannerColor = null;
                    s.BannerStyle = BannerStyle.Classic;
                    s.BannerSkipEntry = false;
                }
                else
                {
                    EditSource(s, source =>
                    {
                        source.Placement = null;
                        source.Combine = kind is BannerKind.Burst or BannerKind.BossBind or BannerKind.Fight ? BannerCombine.OnTop : BannerCombine.Stacked;
                        source.Seconds = defaults.BannerSeconds;
                        source.Opacity = defaults.BannerOpacity;
                        source.Color = null;
                        source.Style = BannerStyle.Classic;
                        source.SkipEntry = false;
                    });
                }
            }),
            "The choices here go back to their defaults. The spot you dragged the banner to (Custom) and its size stay saved.");

        ColorButton = new Button
        {
            Width = 44, Height = 22, Padding = new Thickness(3), Content = _swatch, ToolTip = "Pick the banner's colour.",
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        ColorButton.Click += (_, _) => OpenColor();
        DefaultColor = SettingsUi.Button("Default", () => ResetTo(s => SetColor(s, null)), "Back to the style's own colour.");
        DefaultColor.Margin = new Thickness(6, 0, 0, 0);
        var children = new List<UIElement>
        {
            PreviewBox(new Viewbox { Child = _preview, Margin = new Thickness(10), StretchDirection = StretchDirection.DownOnly }),
        };
        children.Add(Columns(skill));
        // Reset at the right, the test buttons before it.
        Reset.Margin = new Thickness(0, 6, 0, 0); // level with the test buttons
        DockPanel.SetDock(Reset, Dock.Right);
        Reset.VerticalAlignment = VerticalAlignment.Top;
        children.Add(new DockPanel
        {
            Children = { Reset, SettingsUi.Buttons(skill ? [TestSeveral, TestRepeat] : [TestSeveral]) },
        });
        var content = new StackPanel();
        foreach (var child in children)
        {
            content.Children.Add(child);
        }
        Content = content;
        Reload();
    }

    /// <summary>The look, where and how long on the left, what several banners do on the right.</summary>
    private Grid Columns(bool skill)
    {
        BannerSeconds.Label = "Time";
        System.Windows.Automation.AutomationProperties.SetName(BannerSeconds, "Time");
        System.Windows.Automation.AutomationProperties.SetName(StyleBox, "Style");
        System.Windows.Automation.AutomationProperties.SetName(Placement, "Position");
        System.Windows.Automation.AutomationProperties.SetName(CombineBox, "Several Banners");
        System.Windows.Automation.AutomationProperties.SetName(RepeatBox, "Same Skill Again");
        Edit.Margin = new Thickness(6, 0, 0, 0);
        var where = new StackPanel
        {
            Children =
            {
                new SettingHeading("Look"),
                new SettingRow("Style", StyleBox),
                new SettingRow { Control = EntryAnimation },
                new SettingRow("Colour", new StackPanel { Orientation = Orientation.Horizontal, Children = { ColorButton, DefaultColor } }),
                new SettingHeading("Placement"),
                new SettingRow("Position", new StackPanel { Orientation = Orientation.Horizontal, Children = { Placement, Edit } }),
                new SettingRow("Time", new SliderBox(BannerSeconds)),
                new SettingRow("Opacity", new SliderBox(BannerOpacity)),
            },
        };
        // The choices' texts are long, so each sits under its name.
        var several = new StackPanel { Children = { new SettingHeading("Several Banners"), CombineBox } };
        CombineBox.Margin = new Thickness(0, 4, 0, 6);
        if (skill)
        {
            RepeatBox.Margin = new Thickness(0, 4, 0, 0);
            several.Children.Add(new SettingHeading("Same Skill Again"));
            several.Children.Add(RepeatBox);
        }
        var columns = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(several, 2);
        columns.Children.Add(where);
        columns.Children.Add(several);
        return columns;
    }

    private readonly ContentControl _preview = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsTabStop = false };

    private readonly Border _swatch = new() { Width = 34, Height = 14, CornerRadius = new CornerRadius(3) };

    private BannerLook _look;

    internal ComboBox StyleBox { get; }

    /// <summary>On by default: the banner comes in with its style's animation.</summary>
    internal CheckBox EntryAnimation { get; }

    internal Button ColorButton { get; }

    internal Button DefaultColor { get; }

    private BannerLook LookOf(AlertSettings s) => BannerLook.Of(s, _kind);

    private void SetStyle(AlertSettings s, BannerStyle value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerStyle = value;
            return;
        }
        EditSource(s, source => source.Style = value);
    }

    private void SetSkipEntry(AlertSettings s, bool value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerSkipEntry = value;
            return;
        }
        EditSource(s, source => source.SkipEntry = value);
    }

    private void SetColor(AlertSettings s, string? value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerColor = value;
            return;
        }
        EditSource(s, source => source.Color = value);
    }

    private void ShowLook(BannerLook look)
    {
        _look = look;
        var metrics = BannerMetrics.For(720);
        // The other styles at the size they show in the game; the classic one is the same either way.
        _preview.Content = look.Style == BannerStyle.Classic
            ? BannerService.BuildPreview(metrics, look: look)
            : BannerService.BuildBanner("Available", BannerEditItem.PlaceholderIcon(), metrics, 1, 1, out _, out _, look: look);
        _swatch.Background = new SolidColorBrush(AlertColor.TryParse(look.Color, out var c) ? Color.FromRgb(c.R, c.G, c.B) : BannerLooks.DefaultColor(look.Style));
    }

    // The picker under the button; each pick is saved and shown at once.
    private void OpenColor()
    {
        var picker = new ColorPicker();
        if (AlertColor.TryParse(_look.Color, out var current))
        {
            picker.Show(current);
        }
        picker.Picked += color =>
        {
            Save(s => SetColor(s, color));
            ShowLook(LookOf(Current));
        };
        var box = new Border { Child = picker, Padding = new Thickness(10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        box.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        box.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = ColorButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = box,
        };
        picker.Done += () => popup.IsOpen = false;
        OpenToggle.Toggle(ColorButton, popup);
    }

    /// <summary>The source this card sets.</summary>
    internal BannerKind Kind => _kind;

    private TextBlock? _combinedNote;

    /// <summary>
    /// Shows that this banner is combined with others: with <paramref name="followsOther"/>, its spot is another one's
    /// and can't be picked here. An empty <paramref name="with"/>: on its own.
    /// </summary>
    internal void ShowCombined(string with, bool followsOther)
    {
        if (_combinedNote is null)
        {
            _combinedNote = SettingsUi.Note("");
            ((StackPanel)Content).Children.Insert(1, _combinedNote);
        }
        _combinedNote.Visibility = with.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _combinedNote.Text = $"Combined with {with}: they share one place and size.";
        Placement.IsEnabled = !followsOther;
    }

    internal static string TestTextFor(BannerKind kind) => kind switch
    {
        BannerKind.Summon => "Summon ending in 5s: this is a test alert",
        BannerKind.Burst => "Burst ready: this is a test alert",
        BannerKind.BossBind => "Boss bind ending in 3s: this is a test alert",
        BannerKind.Fight => "Logging this fight: this is a test",
        BannerKind.Character => "Switched to your character: this is a test",
        _ => "Skill ready: this is a test alert",
    };

    /// <summary>This card's source: the summon or burst settings (the skill banner keeps the flat ones).</summary>
    private BannerSourceSettings SourceOf(AlertSettings s) => _kind switch
    {
        BannerKind.Burst => s.BurstBanner,
        BannerKind.BossBind => s.BossBindBanner,
        BannerKind.Fight => s.FightBanner,
        _ => s.SummonBanner,
    };

    /// <summary>Changes this card's (non-skill) source and keeps the change; the Boss bind and Damage Graph banners' defaults are only saved once changed.</summary>
    private void EditSource(AlertSettings s, Action<BannerSourceSettings> change)
    {
        s.SplitBannerSources();
        var source = SourceOf(s);
        change(source);
        if (_kind == BannerKind.BossBind)
        {
            s.BossBindBanner = source;
        }
        else if (_kind == BannerKind.Fight)
        {
            s.FightBanner = source;
        }
    }

    private void SetPlacement(AlertSettings s, BannerPlacement value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerPlacement = value;
            return;
        }
        EditSource(s, source => source.Placement = value);
    }

    private void SetSeconds(AlertSettings s, double value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerSeconds = value;
            return;
        }
        EditSource(s, source => source.Seconds = value);
    }

    private void SetOpacity(AlertSettings s, int value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerOpacity = value;
            return;
        }
        EditSource(s, source => source.Opacity = value);
    }

    private sealed class Percent : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => (double)value / 100;

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }

    private void SetCombine(AlertSettings s, BannerCombine value)
    {
        if (_kind == BannerKind.Skill)
        {
            s.BannerCombine = value;
            return;
        }
        EditSource(s, source => source.Combine = value);
    }

    internal ComboBox Placement { get; }

    internal Button Edit { get; }


    internal NumberBox BannerSeconds { get; }

    internal NumberBox BannerOpacity { get; }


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
        BannerKind.BossBind => value.BossBindBanner.Placement ?? BannerPlacement.TopCenter,
        BannerKind.Fight => value.FightBanner.Placement ?? BannerPlacement.TopRight,
        _ => value.SummonBanner.Placement ?? BannerPlacement.BelowCenter,
    };

    protected override void Load(AlertSettings value)
    {
        Placement.SelectedItem = PlacementOf(value);
        BannerOpacity.Value = Math.Round(BannerService.OpacityOf(value, _kind) * 100);
        CombineBox.SelectedValue = _kind switch { BannerKind.Skill => value.BannerCombine, _ => SourceOf(value).Combine };
        RepeatBox.SelectedValue = value.BannerRepeat;
        BannerSeconds.Value = _kind switch { BannerKind.Skill => value.BannerSeconds, _ => SourceOf(value).Seconds };
        StyleBox.SelectedValue = LookOf(value).Style;
        EntryAnimation.IsChecked = !LookOf(value).SkipEntry;
        ShowLook(LookOf(value));
    }

    protected override void Describe(AlertSettings value) =>
        Summary.Text = $"{Spaced(PlacementOf(value).ToString())}, {BannerSeconds.Text}";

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
        EffectFilter.Attach(GlowStyleBox, item => item is KeyValuePair<GlowStyle, string> choice && HiddenEffects.IsHidden(choice.Key),
            item => item is KeyValuePair<GlowStyle, string> choice ? GlowStyles.Group(choice.Key) : "");
        GlowStyleBox.SelectionChanged += (_, _) => Save(s => s.GlowStyle = GlowStyleBox.SelectedValue is GlowStyle g ? g : s.GlowStyle);

        FlashMilliseconds = Number(AlertSettings.GlowDurationStepMilliseconds, AlertSettings.MaxFlashMilliseconds, AlertSettings.GlowDurationStepMilliseconds, "How long a glow lasts.");
        FlashMilliseconds.Rested(() => Save(s => s.FlashMilliseconds = (int)FlashMilliseconds.Value), () => Loading);
        FlashIntensity = Number(0.1, 1, 0.01, "How solid the glow is at its brightest.");
        FlashIntensity.Rested(() => Save(s => s.FlashIntensity = FlashIntensity.Value), () => Loading);

        const string stopFadeToolTip =
            "How fast a glow disappears when it is stopped early, above all when you use the skill. 0 is instant. "
            + "Noticing that you used the skill takes a couple of captured frames (about 0.13 s) on top of this.";
        GlowStopFade = Number(0, AlertSettings.MaxGlowStopFadeMilliseconds, 10, stopFadeToolTip);
        GlowStopFade.Rested(() => Save(s => s.GlowStopFadeMilliseconds = (int)GlowStopFade.Value), () => Loading);

        GlowSpeed = Number(AlertSettings.MinGlowSpeedPercent, AlertSettings.MaxGlowSpeedPercent, 1, "How fast the moving glow styles go. The soft glow does not move.");
        // Saved once the slider rests: every step would rewrite the settings file and redraw the page.
        GlowSpeed.Rested(() => Save(s => s.GlowSpeedPercent = (int)GlowSpeed.Value), () => Loading);

        var defaults = new AlertSettings();
        Reset = SettingsUi.Button(
            "Reset Glow",
            () =>
            {
                if (_skillDefaults is { } own)
                {
                    (own.GlowColor, own.GlowOnSkipOnly) = (AlertColor.DefaultGlow.ToHex(), false);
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

        Undo = SettingsUi.Button("Undo Glow", UndoGlow, "Back to how these were when you opened them. Skills you already have keep their own.");

        (GlowSpeed.Unit, GlowSpeed.Label) = ("%", "Speed");
        System.Windows.Automation.AutomationProperties.SetName(GlowSpeed, "Speed");
        (FlashMilliseconds.DisplayScale, FlashMilliseconds.Unit) = (0.001, " s");
        (FlashIntensity.DisplayScale, FlashIntensity.Unit) = (100, "%");
        GlowStopFade.Unit = " ms";
        System.Windows.Automation.AutomationProperties.SetName(FlashIntensity, "Strength");
        FlashIntensity.Label = "Strength";
        GlowStyleBox.Width = 140;
        var styleRow = Pair("Style", GlowStyleBox);
        var speedRow = Pair("Speed", GlowSpeed);
        var strengthRow = Pair("Strength", FlashIntensity);
        foreach (var (box, name) in new[] { (FlashMilliseconds, "Max Duration"), (GlowStopFade, "Fade") })
        {
            box.Label = name;
            System.Windows.Automation.AutomationProperties.SetName(box, name);
        }
        if (skillDefaults is not null)
        {
            FlashMilliseconds.ToolTip += " Using the skill always ends it.";
        }
        var lengthRow = Pair("Max Duration", FlashMilliseconds);
        var fadeRow = Pair("Fade", GlowStopFade);
        if (applyToAll is not null)
        {
            AddApplyButton(styleRow, GlowSetting.Style, applyToAll);
            AddApplyButton(lengthRow, GlowSetting.Length, applyToAll);
            AddApplyButton(strengthRow, GlowSetting.Strength, applyToAll);
            AddApplyButton(fadeRow, GlowSetting.FadeWhenUsed, applyToAll);
        }

        // Colour, then how long it lasts and fades, with the preview in the space beside them.
        var middle = new StackPanel();
        UIElement? when = skillDefaults is null ? null : AddSkillRows(middle, skillDefaults, applyToAll);
        middle.Children.Add(new WrapPanel { Children = { lengthRow, fadeRow } });
        var preview = PreviewBox(_preview);
        (preview.Width, preview.Margin) = (150, default);

        var rows = new StackPanel
        {
            Children =
            {
                new WrapPanel { Children = { styleRow, speedRow, strengthRow } },
                new PreviewBeside { Children = { middle, preview } },
            },
        };
        if (when is not null)
        {
            rows.Children.Add(when);
        }

        var note = new TextBlock
        {
            Text = "'All' applies the setting to every skill", TextWrapping = TextWrapping.Wrap, Opacity = 0.7,
            TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 6, 0, 0),
        };
        var buttons = SettingsUi.Buttons(Undo, Reset);
        DockPanel.SetDock(buttons, Dock.Left);
        Content = new StackPanel { Children = { rows, new DockPanel { Children = { buttons, note } } } };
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

    // A label close to its control, with room at the end for an "All" button.
    private static Grid Pair(string label, FrameworkElement control)
    {
        var text = new TextBlock { Text = label, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        return new Grid
        {
            Margin = new Thickness(0, 3, 16, 3),
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { text, control },
        };
    }

    private GlowValues Read()
    {
        var s = Current;
        return new(
            s.GlowStyle, s.FlashMilliseconds, s.FlashIntensity, s.GlowStopFadeMilliseconds, s.GlowSpeedPercent,
            _skillDefaults?.GlowColor, _skillDefaults?.GlowOnSkipOnly ?? false);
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
            (own.GlowColor, own.GlowOnSkipOnly) = (then.Color!, then.SkipOnly);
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
        GlowStyle Style, int Length, double Strength, int Fade, int Speed, string? Color, bool SkipOnly);

    // Colour goes into the given rows; "When" is returned to go under them.
    private UIElement AddSkillRows(StackPanel rows, IGlowDefaultsChoice own, Action<GlowSetting>? applyToAll)
    {
        var colour = new Grid
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
        };
        colour.Children.Add(new ColorOptionsView(own, own) { VerticalAlignment = VerticalAlignment.Center });
        var when = Choices("When", "Every Time", "Skips Only", v => own.GlowOnSkipOnly = v, out var whenOff, out var whenOn);
        when.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        if (applyToAll is not null)
        {
            AddApplyButton(colour, GlowSetting.Color, applyToAll);
            AddApplyButton(when, GlowSetting.GlowWhen, applyToAll);
        }
        rows.Children.Add(colour);

        _showSkillDefaults = () =>
        {
            (whenOff.IsChecked, whenOn.IsChecked) = (!own.GlowOnSkipOnly, own.GlowOnSkipOnly);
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
        return when;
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
        button.Margin = new Thickness(4, 0, 0, 0); // right after its own setting
        button.Padding = new Thickness(6, 0, 6, 1);
        button.FontSize = 11;
        button.MinWidth = 30;
        button.VerticalAlignment = VerticalAlignment.Center;
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(button, row.ColumnDefinitions.Count - 1);
        row.Children.Add(button);
        ApplyButtons[setting] = button;
    }


    internal Dictionary<GlowSetting, Button> ApplyButtons { get; } = [];

    internal ComboBox GlowStyleBox { get; }

    internal NumberBox FlashMilliseconds { get; }

    internal NumberBox FlashIntensity { get; }

    internal NumberBox GlowStopFade { get; }

    internal NumberBox GlowSpeed { get; }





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
            Children = { FlashService.BuildVisual(style, color, glow with { Detail = VisualTreeHelper.GetDpi(canvas).DpiScaleX }, cell, 1, speed) },
        };
        Canvas.SetLeft(visual, glow.Bounds.X);
        Canvas.SetTop(visual, glow.Bounds.Y);
        canvas.Children.Add(visual);
    }
}
