using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using Microsoft.Win32;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The "Alerts" settings page: banner placement and time, glow length and strength, sound volume and
/// custom file, and buttons that fire each alert so the player can see and hear their choices. Every change
/// is saved at once; the services read the settings each time they fire. The test glow goes around a sample
/// box (by default an icon-sized box in the middle of the game window) in the default glow colour.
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
        var current = settings.Get<AlertSettings>();

        Placement = new ComboBox
        {
            ItemsSource = Enum.GetValues<BannerPlacement>(),
            SelectedItem = current.BannerPlacement,
            Width = 160,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Snap the banner to a spot in the game window. Custom is where you dragged it with the tray's Edit layout.",
        };
        Placement.SelectionChanged += (_, _) => Save(s => s.BannerPlacement = Placement.SelectedItem is BannerPlacement p ? p : s.BannerPlacement);
        AddRow("Banner position (or drag it with the tray's Edit layout)", Placement);
        // Dragging the banner in edit-layout mode switches to Custom while this page may be open: show the saved value.
        IsVisibleChanged += (_, _) => RefreshPlacement();

        CombineBox = new ComboBox
        {
            ItemsSource = CombineChoices,
            DisplayMemberPath = "Value",
            SelectedValuePath = "Key",
            SelectedValue = current.BannerCombine,
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "What happens when a banner for another skill appears while one is showing.",
        };
        CombineBox.SelectionChanged += (_, _) => Save(s => s.BannerCombine = CombineBox.SelectedValue is BannerCombine c ? c : s.BannerCombine);
        AddRow("When several banners show", CombineBox);

        RepeatBox = new ComboBox
        {
            ItemsSource = RepeatChoices,
            DisplayMemberPath = "Value",
            SelectedValuePath = "Key",
            SelectedValue = current.BannerRepeat,
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "What a skill's banner does when the same skill is ready again while it still shows. Each repeat restarts the banner's time. Sideways overlap and Counter are experimental: very quick skill resets can't be detected.",
        };
        RepeatBox.SelectionChanged += (_, _) => Save(s => s.BannerRepeat = RepeatBox.SelectedValue is BannerRepeat r ? r : s.BannerRepeat);
        AddRow("When the same skill is ready again", RepeatBox);

        BannerSeconds = Slider(1, 15, current.BannerSeconds, 1);
        BannerSeconds.ValueChanged += (_, _) => Save(s => s.BannerSeconds = (int)BannerSeconds.Value);
        AddRow("Banner time (seconds)", BannerSeconds);

        FlashMilliseconds = Slider(AlertSettings.MinFlashMilliseconds, AlertSettings.MaxFlashMilliseconds, current.FlashMilliseconds, 50);
        FlashMilliseconds.ValueChanged += (_, _) => Save(s => s.FlashMilliseconds = (int)FlashMilliseconds.Value);
        AddRow("Glow length (ms)", FlashMilliseconds);

        FlashIntensity = Slider(0.1, 1, current.FlashIntensity, 0.05);
        FlashIntensity.ValueChanged += (_, _) => Save(s => s.FlashIntensity = FlashIntensity.Value);
        AddRow("Glow strength", FlashIntensity);

        GlowStyleBox = new ComboBox
        {
            ItemsSource = GlowStyles.All.Select(s => new KeyValuePair<GlowStyle, string>(s.Style, s.Label)).ToList(),
            DisplayMemberPath = "Value",
            SelectedValuePath = "Key",
            SelectedValue = current.GlowStyle,
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "How the glow around a ready skill's quickslot cell looks. A skill can pick its own on the Skill notifier page.",
        };
        GlowStyleBox.SelectionChanged += (_, _) => Save(s => s.GlowStyle = GlowStyleBox.SelectedValue is GlowStyle g ? g : s.GlowStyle);
        AddRow("Glow style", GlowStyleBox);

        Volume = Slider(0, 1, current.Volume, 0.05);
        Volume.ValueChanged += (_, _) => Save(s => s.Volume = Volume.Value);
        AddRow("Sound volume (0 = silent)", Volume);

        SoundPath = new TextBox { Text = current.CustomSoundPath ?? "", Width = 320, ToolTip = "A .wav or .mp3 file. Leave empty for the built-in sound." };
        SoundPath.TextChanged += (_, _) => Save(s => s.CustomSoundPath = string.IsNullOrWhiteSpace(SoundPath.Text) ? null : SoundPath.Text.Trim());
        var browse = new Button { Content = "Browse...", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        browse.Click += (_, _) => Browse();
        var clear = new Button { Content = "Use built-in", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        clear.Click += (_, _) => SoundPath.Text = "";
        AddRow("Custom sound file", new StackPanel { Orientation = Orientation.Horizontal, Children = { SoundPath, browse, clear } });

        TestBanner = Button("Test banner", () => alerts.Banner.Show("Skill ready: this is a test alert"));
        void TestGlow() => alerts.Flash.Flash(testTarget(), AlertColor.DefaultGlow, _settings.Get<AlertSettings>().GlowStyle);
        TestSeveralBanners = Button("Test 3 banners", () => ShowSeveralBanners(alerts.Banner, sameSkill: false));
        TestRepeat = Button("Test repeat", () => ShowSeveralBanners(alerts.Banner, sameSkill: true));
        TestFlash = Button("Test glow", TestGlow);
        TestSound = Button("Test sound", alerts.Sound.Play);
        TestAll = Button("Test all alerts", () =>
        {
            alerts.Banner.Show("Skill ready: this is a test alert");
            TestGlow();
            alerts.Sound.Play();
        });
        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { TestAll, TestBanner, TestSeveralBanners, TestRepeat, TestFlash, TestSound },
        });
        Children.Add(new TextBlock
        {
            Text = "Alerts appear over the game window (or the main screen if the game isn't found). "
                + "They never take focus and clicks pass through them. The glow goes around a watched skill's "
                + "quickslot cell (its colour is set per skill); the test glow uses a box in the middle of the game window.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        });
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

    private void AddRow(string label, UIElement control)
    {
        Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 10, 0, 2) });
        Children.Add(control);
    }

    private static Slider Slider(double min, double max, double value, double step) => new()
    {
        Minimum = min,
        Maximum = max,
        Value = value,
        SmallChange = step,
        TickFrequency = step,
        IsSnapToTickEnabled = true,
        Width = 260,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    private static Button Button(string text, Action onClick)
    {
        var button = new Button { Content = text, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
        button.Click += (_, _) => onClick();
        return button;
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
