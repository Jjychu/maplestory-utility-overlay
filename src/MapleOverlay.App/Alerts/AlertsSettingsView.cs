using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using Microsoft.Win32;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The "Alerts" settings page, in Banner, Glow and Sound groups: banner placement and time; glow length, strength,
/// style and fade-out when stopped early; sound volume and custom file. Each group has buttons that fire its alert so
/// the player can see and hear their choices, and a reset to the defaults; "Test all" fires all three. Every change is
/// saved at once; the services read the settings each time they fire. The test glow goes around a sample box (by
/// default an icon-sized box in the middle of the game window) in the default glow colour.
/// </summary>
internal sealed class AlertsSettingsView : StackPanel
{
    /// <summary>The test glow's box when the caller gives none: 48 px in the middle of a 1280x720 client area.</summary>
    internal static readonly ClientRect DefaultTestTarget = new(616, 336, 48, 48);

    private readonly ISettingsSection _settings;
    private bool _loading = true;

    /// <param name="testTarget">The box (client-area pixels) the test glow goes around; null uses <see cref="DefaultTestTarget"/>.</param>
    public AlertsSettingsView(ISettingsSection settings, IAlertServices alerts, Func<ClientRect>? testTarget = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(alerts);
        _settings = settings;
        testTarget ??= () => DefaultTestTarget;
        Margin = new Thickness(4);

        Placement = new ComboBox
        {
            ItemsSource = Enum.GetValues<BannerPlacement>(),
            Width = 160,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Snap the banner to a spot in the game window, or drag it with the tray's Edit layout (Custom).",
        };
        Placement.SelectionChanged += (_, _) => Save(s => s.BannerPlacement = Placement.SelectedItem is BannerPlacement p ? p : s.BannerPlacement);
        // Dragging the banner in edit-layout mode switches to Custom while this page may be open: show the saved value.
        IsVisibleChanged += (_, _) => RefreshPlacement();

        CombineBox = Choice(CombineChoices, "What happens when a banner for another skill appears while one is showing.");
        CombineBox.SelectionChanged += (_, _) => Save(s => s.BannerCombine = CombineBox.SelectedValue is BannerCombine c ? c : s.BannerCombine);

        RepeatBox = Choice(
            RepeatChoices,
            "What a skill's banner does when the same skill is ready again while it still shows. Each repeat restarts the banner's time. "
            + "Sideways overlap and Counter are experimental: very quick skill resets can't be detected.");
        RepeatBox.SelectionChanged += (_, _) => Save(s => s.BannerRepeat = RepeatBox.SelectedValue is BannerRepeat r ? r : s.BannerRepeat);

        BannerSeconds = Slider(1, 15, 1, "How long a banner stays.");
        BannerSeconds.ValueChanged += (_, _) => Save(s => s.BannerSeconds = (int)BannerSeconds.Value);

        FlashMilliseconds = Slider(AlertSettings.MinFlashMilliseconds, AlertSettings.MaxFlashMilliseconds, 50, "How long a glow lasts.");
        FlashMilliseconds.ValueChanged += (_, _) => Save(s => s.FlashMilliseconds = (int)FlashMilliseconds.Value);

        FlashIntensity = Slider(0.1, 1, 0.05, "How solid the glow is at its brightest.");
        FlashIntensity.ValueChanged += (_, _) => Save(s => s.FlashIntensity = FlashIntensity.Value);

        GlowStyleBox = Choice<GlowStyle>(
            GlowStyles.All.Select(s => new KeyValuePair<GlowStyle, string>(s.Style, s.Label)).ToList(),
            "How the glow around a ready skill's quickslot cell looks. A skill can pick its own on the Skill notifier page, where its colour is set too.");
        GlowStyleBox.SelectionChanged += (_, _) => Save(s => s.GlowStyle = GlowStyleBox.SelectedValue is GlowStyle g ? g : s.GlowStyle);

        const string stopFadeToolTip =
            "How fast a glow disappears when it is stopped early, above all when you use the skill. 0 is instant. "
            + "Noticing that you used the skill takes a couple of captured frames (about 0.13 s) on top of this.";
        GlowStopFade = Slider(0, AlertSettings.MaxGlowStopFadeMilliseconds, 10, stopFadeToolTip);
        GlowStopFade.ValueChanged += (_, _) => Save(s => s.GlowStopFadeMilliseconds = (int)GlowStopFade.Value);
        var stopFadeLabel = SettingsUi.Label("Fade-out when stopped early (skill used)");
        stopFadeLabel.ToolTip = stopFadeToolTip;

        Volume = Slider(0, 1, 0.05, "0% is silent.");
        Volume.ValueChanged += (_, _) => Save(s => s.Volume = Volume.Value);

        SoundPath = new TextBox
        {
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "A .wav or .mp3 file. Leave empty for the built-in sound.",
        };
        SoundPath.TextChanged += (_, _) => Save(s => s.CustomSoundPath = string.IsNullOrWhiteSpace(SoundPath.Text) ? null : SoundPath.Text.Trim());

        // The values the sliders show, next to them.
        BannerSecondsValue = ValueLabel(BannerSeconds, v => $"{(int)v} s");
        GlowLengthValue = ValueLabel(FlashMilliseconds, v => (v / 1000).ToString("0.##", CultureInfo.InvariantCulture) + " s");
        GlowStrengthValue = ValueLabel(FlashIntensity, Percent);
        GlowStopFadeValue = ValueLabel(GlowStopFade, v => $"{(int)v} ms");
        VolumeValue = ValueLabel(Volume, Percent);
        Load(settings.Get<AlertSettings>());

        void TestGlow() => alerts.Flash.Flash(testTarget(), AlertColor.DefaultGlow, _settings.Get<AlertSettings>().GlowStyle);
        TestBanner = SettingsUi.Button("Test banner", () => alerts.Banner.Show("Skill ready: this is a test alert"));
        TestSeveralBanners = SettingsUi.Button("Test 3 banners", () => ShowSeveralBanners(alerts.Banner, sameSkill: false));
        TestRepeat = SettingsUi.Button("Test repeat", () => ShowSeveralBanners(alerts.Banner, sameSkill: true));
        TestFlash = SettingsUi.Button("Test glow", TestGlow);
        TestSound = SettingsUi.Button("Test sound", alerts.Sound.Play);
        TestAll = SettingsUi.Button("Test all alerts", () =>
        {
            alerts.Banner.Show("Skill ready: this is a test alert");
            TestGlow();
            alerts.Sound.Play();
        });

        var defaults = new AlertSettings();
        ResetBanner = SettingsUi.Button(
            "Reset banner settings (keeps dragged spot and size)",
            () => Reset(s =>
            {
                s.BannerPlacement = defaults.BannerPlacement;
                s.BannerCombine = defaults.BannerCombine;
                s.BannerRepeat = defaults.BannerRepeat;
                s.BannerSeconds = defaults.BannerSeconds;
            }),
            "Puts the choices in this group back to their defaults. The spot you dragged the banner to (Custom) and its size stay saved.");
        ResetGlow = SettingsUi.Button(
            "Reset glow",
            () => Reset(s =>
            {
                s.FlashMilliseconds = defaults.FlashMilliseconds;
                s.FlashIntensity = defaults.FlashIntensity;
                s.GlowStyle = defaults.GlowStyle;
                s.GlowStopFadeMilliseconds = defaults.GlowStopFadeMilliseconds;
            }),
            "Default glow length, strength, style and fade-out. Skills with their own style or colour keep them.");
        ResetSound = SettingsUi.Button(
            "Reset sound",
            () => Reset(s =>
            {
                s.Volume = defaults.Volume;
                s.CustomSoundPath = defaults.CustomSoundPath;
            }),
            "Default volume and the built-in sound.");

        BrowseSound = SettingsUi.Button("Browse...", Browse);
        UseBuiltInSound = SettingsUi.Button("Use built-in", () => SoundPath.Text = "");

        TestAll.Margin = new Thickness(0);
        Children.Add(TestAll);
        var intro = SettingsUi.Note("Alerts appear over the game window and never take focus or block clicks.");
        intro.Margin = new Thickness(0, 4, 0, 8);
        intro.ToolTip = "If the game isn't found they show on the main screen.";
        Children.Add(intro);

        Children.Add(SettingsUi.Section(
            "Banner",
            SettingsUi.Label("Position (or drag it with the tray's Edit layout)"), Placement,
            SettingsUi.Label("When several banners show"), CombineBox,
            SettingsUi.Label("When the same skill is ready again"), RepeatBox,
            SettingsUi.Label("Banner time"), SliderRow(BannerSeconds, BannerSecondsValue),
            SettingsUi.Buttons(TestBanner, TestSeveralBanners, TestRepeat, ResetBanner)));
        Children.Add(SettingsUi.Section(
            "Glow",
            SettingsUi.Label("Glow length"), SliderRow(FlashMilliseconds, GlowLengthValue),
            SettingsUi.Label("Glow strength"), SliderRow(FlashIntensity, GlowStrengthValue),
            SettingsUi.Label("Glow style"), GlowStyleBox,
            stopFadeLabel, SliderRow(GlowStopFade, GlowStopFadeValue),
            SettingsUi.Buttons(TestFlash, ResetGlow)));
        Children.Add(SettingsUi.Section(
            "Sound",
            SettingsUi.Label("Volume"), SliderRow(Volume, VolumeValue),
            SettingsUi.Label("Custom sound file"), SoundPath,
            SettingsUi.Buttons(BrowseSound, UseBuiltInSound),
            SettingsUi.Buttons(TestSound, ResetSound)));
        _loading = false;
    }

    /// <summary>The choices of the "When several banners show" box, in order.</summary>
    internal static readonly IReadOnlyList<KeyValuePair<BannerCombine, string>> CombineChoices =
    [
        new(BannerCombine.Stacked, "Stacked (one under the other)"),
        new(BannerCombine.Overlap, "Slight overlap (earlier ones peek out)"),
        new(BannerCombine.OnTop, "On top (replaces the one before)"),
    ];

    internal ComboBox Placement { get; }

    internal ComboBox CombineBox { get; }

    /// <summary>The choices of the "When the same skill is ready again" box, in order.</summary>
    internal static readonly IReadOnlyList<KeyValuePair<BannerRepeat, string>> RepeatChoices =
    [
        new(BannerRepeat.SidewaysOverlap, "Sideways overlap (experimental)"),
        new(BannerRepeat.Counter, "Counter: 2x, 3x (experimental)"),
        new(BannerRepeat.Replace, "Replace (one banner)"),
    ];

    internal ComboBox RepeatBox { get; }

    internal Button TestRepeat { get; }

    internal Slider BannerSeconds { get; }

    internal Slider FlashMilliseconds { get; }

    internal Slider FlashIntensity { get; }

    internal ComboBox GlowStyleBox { get; }

    internal Slider Volume { get; }

    internal TextBox SoundPath { get; }

    internal Button TestAll { get; }

    internal Button TestBanner { get; }

    internal Button TestSeveralBanners { get; }

    internal Button TestFlash { get; }

    internal Button TestSound { get; }

    internal Button ResetBanner { get; }

    internal Button ResetGlow { get; }

    internal Button ResetSound { get; }

    internal Button BrowseSound { get; }

    internal Button UseBuiltInSound { get; }

    internal Slider GlowStopFade { get; }

    internal TextBlock BannerSecondsValue { get; }

    internal TextBlock GlowLengthValue { get; }

    internal TextBlock GlowStrengthValue { get; }

    internal TextBlock GlowStopFadeValue { get; }

    internal TextBlock VolumeValue { get; }

    private static ComboBox Choice<T>(IReadOnlyList<KeyValuePair<T, string>> choices, string toolTip) => new()
    {
        ItemsSource = choices,
        DisplayMemberPath = "Value",
        SelectedValuePath = "Key",
        Width = 260,
        HorizontalAlignment = HorizontalAlignment.Left,
        ToolTip = toolTip,
    };

    private static Slider Slider(double min, double max, double step, string toolTip) => new()
    {
        Minimum = min,
        Maximum = max,
        SmallChange = step,
        TickFrequency = step,
        IsSnapToTickEnabled = true,
        VerticalAlignment = VerticalAlignment.Center,
        ToolTip = toolTip,
    };

    private static TextBlock ValueLabel(Slider slider, Func<double, string> format)
    {
        var label = new TextBlock
        {
            Text = format(slider.Value),
            MinWidth = 52,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.ValueChanged += (_, _) => label.Text = format(slider.Value);
        return label;
    }

    /// <summary>A slider (at most 260 wide, narrower if the window is) with its value right after it.</summary>
    private static Grid SliderRow(Slider slider, TextBlock value)
    {
        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 260 },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { slider, value },
        };
        Grid.SetColumn(value, 1);
        return row;
    }

    private static string Percent(double value) => $"{(int)Math.Round(value * 100)}%";

    /// <summary>Shows <paramref name="value"/> in the controls (without saving).</summary>
    private void Load(AlertSettings value)
    {
        var wasLoading = _loading;
        _loading = true;
        Placement.SelectedItem = value.BannerPlacement;
        CombineBox.SelectedValue = value.BannerCombine;
        RepeatBox.SelectedValue = value.BannerRepeat;
        BannerSeconds.Value = value.BannerSeconds;
        FlashMilliseconds.Value = value.FlashMilliseconds;
        FlashIntensity.Value = value.FlashIntensity;
        GlowStyleBox.SelectedValue = value.GlowStyle;
        GlowStopFade.Value = value.GlowStopFadeMilliseconds;
        Volume.Value = value.Volume;
        SoundPath.Text = value.CustomSoundPath ?? "";
        _loading = wasLoading;
    }

    /// <summary>Saves a group's defaults and shows the result.</summary>
    private void Reset(Action<AlertSettings> toDefaults)
    {
        Save(toDefaults);
        Load(_settings.Get<AlertSettings>());
    }

    private void Browse()
    {
        var dialog = new OpenFileDialog { Filter = "Sound files (*.wav;*.mp3)|*.wav;*.mp3|All files|*.*", Title = "Choose an alert sound" };
        if (dialog.ShowDialog() == true)
        {
            SoundPath.Text = dialog.FileName;
        }
    }

    /// <summary>
    /// Three banners 0.5 s apart: for different (test) skills, to see how they combine, or the same test skill three
    /// times, to see how a repeat shows.
    /// </summary>
    private void ShowSeveralBanners(IBannerService banner, bool sameSkill)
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
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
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

    private void RefreshPlacement()
    {
        var saved = _settings.Get<AlertSettings>().BannerPlacement;
        if (!Equals(Placement.SelectedItem, saved))
        {
            _loading = true;
            Placement.SelectedItem = saved;
            _loading = false;
        }
    }

    private void Save(Action<AlertSettings> change)
    {
        if (_loading)
        {
            return;
        }
        var value = _settings.Get<AlertSettings>();
        change(value);
        _settings.Set(value);
    }
}
