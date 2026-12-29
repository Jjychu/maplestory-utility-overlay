using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Features.Common;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Settings;

/// <summary>
/// How often the screen is read and how often each group of detectors checks, saved in the global
/// <see cref="SectionKey"/> section. A missing, hand-edited or out-of-range value means its default, which is today's behaviour.
/// </summary>
internal sealed class ReadRateSettings
{
    public const string SectionKey = "read-rate";

    /// <summary>Checks per second that mean every captured frame.</summary>
    public const int EveryFrame = (int)ReadRate.Max;

    /// <summary>
    /// Checks a second a group starts with: 15, what the default read rate gave before. At fewer reads a second a group
    /// checks every read. A saved value that is out of range counts as <see cref="EveryFrame"/>, the whole read rate.
    /// </summary>
    public const int DefaultChecks = 15;

    public const double DefaultMissingBuffSearches = 2.5;
    public const double DefaultFatalSearches = ReadRate.Max; // every read
    public const double DefaultBindEndWait = 0.4;
    public const double MinSearches = 0.5;
    public const double MaxSearches = ReadRate.Max;
    public const double MinBindEndWait = 0.1;
    public const double MaxBindEndWait = 2;
    public const double DefaultNameCheck = 2;
    public const double MinNameCheck = 0.5;
    public const double MaxNameCheck = 5;

    /// <summary>Frames read per second.</summary>
    public int FramesPerSecond { get; set; } = (int)ReadRate.Default;

    /// <summary>Checks a second of the quickslot detectors (ready flash, used, burst cooldowns).</summary>
    public int QuickslotChecksPerSecond { get; set; } = DefaultChecks;

    /// <summary>Checks a second of the buff bar (buffs, Fatal, summon timers).</summary>
    public int BuffBarChecksPerSecond { get; set; } = DefaultChecks;

    /// <summary>Checks a second of the boss bar and the bind icon.</summary>
    public int BossBarChecksPerSecond { get; set; } = DefaultChecks;

    /// <summary>How often a buff that isn't showing is looked for, per second (the default is every 6th frame at 15 fps).</summary>
    public double MissingBuffSearchesPerSecond { get; set; } = DefaultMissingBuffSearches;

    /// <summary>The same for Fatal, whose first sighting starts its timer (every read by default).</summary>
    public double FatalSearchesPerSecond { get; set; } = DefaultFatalSearches;

    /// <summary>Seconds the bind icon may be missing before the bind counts as ended (6 frames at 15 fps).</summary>
    public double BindEndWaitSeconds { get; set; } = DefaultBindEndWait;

    /// <summary>Seconds between two looks for a changed character name (automatic character detection).</summary>
    public double NameCheckSeconds { get; set; } = DefaultNameCheck;

    /// <summary><see cref="FramesPerSecond"/> within <see cref="ReadRate.Min"/> and <see cref="ReadRate.Max"/>, else the default.</summary>
    public double Rate => ReadRate.Valid(FramesPerSecond);

    public double QuickslotChecks => Checks(QuickslotChecksPerSecond);

    public double BuffBarChecks => Checks(BuffBarChecksPerSecond);

    public double BossBarChecks => Checks(BossBarChecksPerSecond);

    public double MissingBuffSearches => InRange(MissingBuffSearchesPerSecond, MinSearches, MaxSearches, DefaultMissingBuffSearches);

    public double FatalSearches => InRange(FatalSearchesPerSecond, MinSearches, MaxSearches, DefaultFatalSearches);

    public double BindEndWait => InRange(BindEndWaitSeconds, MinBindEndWait, MaxBindEndWait, DefaultBindEndWait);

    public double NameCheck => InRange(NameCheckSeconds, MinNameCheck, MaxNameCheck, DefaultNameCheck);

    private static double Checks(int saved) => saved is >= (int)ReadRate.MinEffective and <= EveryFrame ? saved : EveryFrame;

    private static double InRange(double v, double min, double max, double fallback) =>
        !double.IsNaN(v) && v >= min && v <= max ? v : fallback;
}

/// <summary>The "Screen Reading" card on the Detection page: sliders for how often the screen is read and each detector checks, applied at once.</summary>
internal sealed class ReadRateSettingsView : StackPanel
{
    public ReadRateSettingsView(ISettingsSection settings, Action<ReadRateSettings>? changed = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var now = settings.Get<ReadRateSettings>();

        var defaults = new ReadRateSettings();
        var resets = new List<Action>();
        var refreshers = new List<Action>();

        NumberBox Add(Panel into, string label, double min, double max, double step, double value, Func<double, string> text,
            Action<ReadRateSettings, double> set, string toolTip, double defaultValue, bool shortestOnRight = false,
            string? warning = null)
        {
            var slider = new NumberBox
            {
                Minimum = min, Maximum = max, SmallChange = step, Value = value, Describe = text,
                IsDirectionReversed = shortestOnRight, Label = label,
            };
            System.Windows.Automation.AutomationProperties.SetName(slider, label);
            slider.ValueChanged += (_, e) =>
            {
                var saved = settings.Get<ReadRateSettings>();
                set(saved, e.NewValue);
                settings.Set(saved);
                changed?.Invoke(saved);
            };
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            // In the two-column groups the labels share a width and end against their boxes.
            var paired = into != this;
            var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            if (paired)
            {
                (name.Width, name.TextAlignment) = (LabelWidth, TextAlignment.Right);
                row.Width = CellWidth;
            }
            DockPanel.SetDock(name, Dock.Left);
            row.Children.Add(name);
            DockPanel.SetDock(slider, Dock.Left);
            row.Children.Add(slider);
            var reset = SettingsUi.Button("\uE7A7", () => slider.Value = defaultValue, $"Back to the default, {text(defaultValue)}");
            System.Windows.Automation.AutomationProperties.SetName(reset, "Reset " + label);
            reset.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            reset.FontSize = 11;
            reset.Margin = new Thickness(3, 0, 0, 0);
            reset.Padding = new Thickness(4, 2, 4, 2);
            reset.MinWidth = 0;
            reset.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            DockPanel.SetDock(reset, Dock.Left);
            row.Children.Add(reset);
            resets.Add(() => slider.Value = defaultValue);
            refreshers.Add(slider.Show);
            if (warning is not null)
            {
                var mark = new TextBlock
                {
                    Text = "!", FontWeight = FontWeights.Bold, Foreground = Brushes.Red, MinWidth = 12, TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Margin = new Thickness(4, 0, 0, 0), Cursor = Cursors.Help, ToolTip = warning,
                };
                ToolTipService.SetInitialShowDelay(mark, 0);
                ToolTipService.SetShowDuration(mark, 30000);
                row.Children.Add(mark);
                MissingBuffWarning = mark;
            }
            else
            {
                row.Children.Add(new FrameworkElement()); // takes the rest, so the reset stays by its box
            }
            row.ToolTip = toolTip;
            into.Children.Add(row);
            return slider;
        }

        // A group's heading, with what it is about on hover, and its rows in two columns where the window has room.
        WrapPanel Group(string heading, string about)
        {
            var title = new TextBlock
            {
                Text = heading, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left, ToolTip = about, Cursor = Cursors.Help,
            };
            ToolTipService.SetShowDuration(title, 30000);
            Children.Add(title);
            var rows = new WrapPanel { MaxWidth = 2 * CellWidth, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            Children.Add(rows);
            return rows;
        }

        Rate = Add(this, "Reads per second", ReadRate.Min, ReadRate.Max, 1, now.Rate, v => Fps(v, "reads/s"),
            (s, v) => s.FramesPerSecond = (int)Math.Round(v), ToolTipText, ReadRate.Default);

        var tip = SettingsUi.Note("");
        Children.Add(tip);
        var checks = Group("Checks by part", "How often each part checks a read picture. Set below Reads per second, a part skips some reads; set at or above it, a part checks every read, since it can never check more often than the screen is read.");
        Quickslots = Add(checks, "Quickslots", ReadRate.MinEffective, ReadRateSettings.EveryFrame, 1, now.QuickslotChecks, Checks,
            (s, v) => s.QuickslotChecksPerSecond = (int)Math.Round(v),
            "Skill ready flashes, uses and the burst cooldowns. Fewer checks save CPU but can miss a short flash.", ReadRateSettings.DefaultChecks);
        BuffBar = Add(checks, "Buff bar", ReadRate.MinEffective, ReadRateSettings.EveryFrame, 1, now.BuffBarChecks, Checks,
            (s, v) => s.BuffBarChecksPerSecond = (int)Math.Round(v),
            "Buff icons and countdowns, for Fatal and the summon timers. Fewer checks save CPU and read countdowns later.", ReadRateSettings.DefaultChecks);
        BossBar = Add(checks, "Boss bar and bind", ReadRate.MinEffective, ReadRateSettings.EveryFrame, 1, now.BossBarChecks, Checks,
            (s, v) => s.BossBarChecksPerSecond = (int)Math.Round(v),
            "The boss HP bar (boss fights) and the bind icon. Fewer checks save CPU and tell the end of a bind later.", ReadRateSettings.DefaultChecks);
        ChargeSpeed = SettingsUi.Note("");
        Children.Add(ChargeSpeed);

        var searches = Group("Searches", "Timing of a few searches. They can't go above the checks the buff bar gets, so a value at or over that means every check.");
        MissingBuff = Add(searches, "Missing buff", ReadRateSettings.MinSearches, ReadRateSettings.MaxSearches, 0.5, now.MissingBuffSearches, Searches,
            (s, v) => s.MissingBuffSearchesPerSecond = v,
            "How often a buff that isn't showing is looked for (default 2.5 a second). Higher shows a new buff sooner but is most of the CPU use.", ReadRateSettings.DefaultMissingBuffSearches,
            warning: MissingBuffWarningText);
        Fatal = Add(searches, "Fatal", ReadRateSettings.MinSearches, ReadRateSettings.MaxSearches, 0.5, now.FatalSearches, Searches,
            (s, v) => s.FatalSearchesPerSecond = v,
            "How often the Fatal icon is looked for (default every read), since seeing it starts its 30 s timer.", ReadRateSettings.DefaultFatalSearches);
        BindWait = Add(searches, "Bind end wait", ReadRateSettings.MinBindEndWait, ReadRateSettings.MaxBindEndWait, 0.05, now.BindEndWait,
            v => string.Create(CultureInfo.InvariantCulture, $"{v:0.00} s"),
            (s, v) => s.BindEndWaitSeconds = Math.Round(v, 2),
            "How long the bind icon may be missing before the bind counts as ended (default 0.4 s). The icon blinks in its last second, so too short may end the bind early. Right is the shortest wait, left the longest.", ReadRateSettings.DefaultBindEndWait,
            shortestOnRight: true);

        var detection = Group("Character detection", "Automatic character detection (General > Character Detection), when it is on.");
        NameCheck = Add(detection, "Name check every", ReadRateSettings.MinNameCheck, ReadRateSettings.MaxNameCheck, 0.5, now.NameCheck,
            v => string.Create(CultureInfo.InvariantCulture, $"{v:0.#} s"),
            (s, v) => s.NameCheckSeconds = v,
            "How often the character's name is looked at for a change (default 2 s). A switch happens on the third look after the change, "
            + "so longer is slower to switch and uses a little less CPU.", ReadRateSettings.DefaultNameCheck);

        Rate.ValueChanged += (_, _) => refreshers.ForEach(r => r());
        // The charge counts have no rate of their own: they are read when their part checks.
        refreshers.Add(() => ChargeSpeed.Text =
            $"Charge Tracker counts: quickslot skills are checked at the Quickslots speed ({Checks(Quickslots.Value)}), "
            + $"buffs at the Buff bar speed ({Checks(BuffBar.Value)}). A clear new number shows at the next check; zero shows after two checks without one.");
        // Reads that no part uses cost CPU for the screen grab: say so when the reads are above what every part checks.
        refreshers.Add(() =>
        {
            var most = (int)Math.Ceiling(Math.Max(Quickslots.Value, Math.Max(BuffBar.Value, BossBar.Value)));
            var lowest = Math.Max((int)ReadRate.Min, most);
            tip.Visibility = Rate.Value > lowest ? Visibility.Visible : Visibility.Collapsed;
            tip.Text = string.Create(CultureInfo.InvariantCulture,
                $"Tip: nothing checks more than {most} times a second, so reads above {lowest} a second only cost CPU. Lowering Reads per second to {lowest} saves it.");
        });
        Quickslots.ValueChanged += (_, _) => refreshers.ForEach(r => r());
        BossBar.ValueChanged += (_, _) => refreshers.ForEach(r => r());
        refreshers.ForEach(r => r());
        BuffBar.ValueChanged += (_, _) => refreshers.ForEach(r => r());
        var all = SettingsUi.Button("Reset all", () => { foreach (var reset in resets) { reset(); } },
            "Puts every Screen Reading setting back to its default");
        all.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        Children.Add(all);
    }

    private const double LabelWidth = 112;
    private const double CellWidth = 248;

    public const string ToolTipText =
        "How often the game picture is read. 15 is the default. Higher catches short flashes and the ends of countdowns "
        + "sooner but uses more CPU; lower saves CPU and reacts later. Applies at once.";

    public const string MissingBuffWarningText =
        "Uses a lot of CPU. Looking for a buff that isn't showing is the costliest part of the buff bar, and most of the app's CPU use. "
        + "The higher this is, the more CPU the app takes.";

    internal TextBlock? MissingBuffWarning { get; private set; }

    internal NumberBox Rate { get; }
    internal NumberBox Quickslots { get; }
    internal NumberBox BuffBar { get; }
    internal NumberBox BossBar { get; }
    internal NumberBox MissingBuff { get; }
    internal NumberBox Fatal { get; }
    internal NumberBox BindWait { get; }
    internal NumberBox NameCheck { get; }

    /// <summary>The line saying how fast the Charge Tracker's counts are checked.</summary>
    internal TextBlock ChargeSpeed { get; }

    // The most a search can happen: once for every check the buff bar gets, which is at most the reads per second.
    private string Searches(double v) =>
        Rate is null || BuffBar is null || v < Math.Min(Rate.Value, BuffBar.Value)
            ? Fps(v, "/s")
            : BuffBar.Value >= Rate.Value ? "every read" : "every check";

    private static string Fps(double v, string unit) => string.Create(CultureInfo.InvariantCulture, $"{v:0.#} {unit}");

    // A group can't check more often than the screen is read: at or above the reads per second it is every read.
    private string Checks(double v) =>
        v >= ReadRateSettings.EveryFrame || (Rate is not null && v >= Rate.Value)
            ? "every read"
            : string.Create(CultureInfo.InvariantCulture, $"{v:0} /s");
}
