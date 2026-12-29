using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.BossBind;

/// <summary>
/// The Boss Bind page, laid out as the notifier pages: an Alerts tab (the times on a line, the countdown, the banner,
/// the sounds) and a Screen effect tab, each with its own box. Built in code to stay short.
/// DataContext is a <see cref="BossBindSettings"/>.
/// </summary>
public sealed class BossBindSettingsView : UserControl
{
    private readonly IModuleContext? _context;
    private readonly BossBindSettings _settings;
    private readonly Action _test;
    private readonly BossBindSettings _opened = new();
    private readonly AlertTimeline _timeline = new(0, BossBindSettings.MaxWarnSeconds, $"{BossBindSettings.MaxWarnSeconds} s before", "end")
    {
        DragMin = 1,
        Fixed = 0,
    };
    private readonly Border _missing = new();
    private readonly Button _undo = new() { Content = "Undo all", VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<string, CheckBox> _switches = [];
    private readonly ContentControl _soundHost = new();
    private readonly ContentControl _glowHost = new();
    private readonly ContentControl _tickHost = new() { Focusable = false };
    private readonly NumberBox _countdown = new()
    {
        Maximum = BossBindSettings.MaxCountdownSeconds, Unit = " s", OffAtZero = true, Label = "Countdown",
    };
    private readonly NumberBox _endDelay = new()
    {
        Maximum = BossBindSettings.MaxEndDelayMilliseconds, SmallChange = 50, DisplayScale = 0.001, NumberFormat = "0.00", Unit = " s",
        Label = "Delay",
    };
    private readonly TextBlock _glowOff = new() { Text = "Off. Click the box to turn it on.", Margin = new Thickness(0, 0, 0, 4) };
    private readonly StackPanel _soundBody = new();
    private readonly CheckBox _alertsBox = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0), ToolTip = "Banner and sound, both on or both off" };
    private FrameworkElement _countdownRow = null!;
    private bool Compact => _context?.Actions.CompactLayout == true;
    private readonly Dictionary<string, UIElement> _pages = [];
    private bool _filling;

    public BossBindSettingsView(IModuleContext? context, BossBindSettings settings, Action test)
    {
        _context = context;
        _settings = settings;
        _test = test;
        _opened.CopyFrom(settings);
        Content = Build();
        Loaded += (_, _) =>
        {
            _settings.PropertyChanged -= OnChanged;
            _settings.PropertyChanged += OnChanged;
            if (_context is not null)
            {
                _context.TemplateImages.Changed -= OnImagesChanged;
                _context.TemplateImages.Changed += OnImagesChanged;
            }
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            _settings.PropertyChanged -= OnChanged;
            if (_context is not null)
            {
                _context.TemplateImages.Changed -= OnImagesChanged;
            }
        };
        Refresh();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void OnImagesChanged(object? sender, EventArgs e) => Refresh();

    private UIElement Build()
    {
        var page = new StackPanel { Margin = new Thickness(4) };
        if (Compact)
        {
            page.MaxWidth = 760; // wider, and a row's label and control drift too far apart
        }

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        _undo.ToolTip = "This page back to how it was when you opened this window";
        _undo.Click += (_, _) =>
        {
            _settings.CopyFrom(_opened);
            Refresh();
        };
        DockPanel.SetDock(_undo, Dock.Right);
        var editLayout = new Button
        {
            Content = "Edit layout", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "Move the banner on the game",
        };
        editLayout.Click += (_, _) => _context?.Actions.EditLayout();
        DockPanel.SetDock(editLayout, Dock.Right);
        var title = new TextBlock { Text = "Boss Bind", Margin = new Thickness(0) };
        title.SetResourceReference(StyleProperty, "PageTitle");
        if (Compact)
        {
            title.FontSize = 16;
        }
        header.Children.Add(_undo);
        header.Children.Add(editLayout);
        header.Children.Add(title);
        page.Children.Add(header);

        // Warning when the icon isn't calibrated: nothing can be seen without it.
        var warn = new DockPanel();
        var calibrate = new Button { Content = "Calibrate", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        calibrate.SetResourceReference(StyleProperty, "Primary");
        calibrate.Click += (_, _) => _context?.Actions.Calibrate(BossBindModule.IconId, redraw: false);
        DockPanel.SetDock(calibrate, Dock.Right);
        var warnText = new TextBlock
        {
            Text = "The bind icon isn't calibrated for this game size, so the boss's bind can't be seen. Box it in the calibration while you have the boss bound.",
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        };
        warnText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        warn.Children.Add(calibrate);
        warn.Children.Add(warnText);
        _missing.Child = warn;
        _missing.SetResourceReference(StyleProperty, "Card");
        page.Children.Add(_missing);

        var card = new Border();
        card.SetResourceReference(StyleProperty, "Card");
        var body = new StackPanel();
        body.Children.Add(new TextBlock
        {
            Text = "Alerts when the boss's bind is almost off",
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8),
        });

        // Alerts (the times, the countdown, the banner and the sounds) and Screen effect, each tab with its own box.
        var timesPage = new StackPanel();
        var hint = new TextBlock { Text = "Double-click the timeline to add a time" };
        hint.SetResourceReference(StyleProperty, "Muted");
        var heading = new TextBlock { Text = "Alert times", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 10, 0) };
        timesPage.Children.Add(new WrapPanel { Margin = new Thickness(0, 0, 0, 4), Children = { heading, hint } });
        timesPage.Children.Add(_timeline);
        _timeline.AddRequested += seconds =>
        {
            if (seconds == 0)
            {
                _settings.AlertAtEnd = true;
            }
            else
            {
                _settings.AddWarning(seconds);
            }
            Refresh();
        };
        _timeline.RemoveRequested += time =>
        {
            _settings.BannerOffTimes = [.. _settings.BannerOffTimes.Where(t => t != time)];
            _settings.SoundOffTimes = [.. _settings.SoundOffTimes.Where(t => t != time)];
            if (time == 0)
            {
                _settings.AlertAtEnd = false;
            }
            else
            {
                _settings.RemoveWarning(time);
            }
        };
        _timeline.Moved += (from, to) =>
        {
            _settings.BannerOffTimes = [.. _settings.BannerOffTimes.Select(t => t == from ? to : t)];
            _settings.SoundOffTimes = [.. _settings.SoundOffTimes.Select(t => t == from ? to : t)];
            _settings.WarnSeconds = new System.Collections.ObjectModel.ObservableCollection<int>(_settings.WarnSeconds.Select(t => t == from ? to : t));
        };
        _timeline.BannerToggled += time => _settings.BannerOffTimes = _settings.BannerOffTimes.Contains(time)
            ? [.. _settings.BannerOffTimes.Where(t => t != time)] : [.. _settings.BannerOffTimes, time];
        _timeline.SoundToggled += time => _settings.SoundOffTimes = _settings.SoundOffTimes.Contains(time)
            ? [.. _settings.SoundOffTimes.Where(t => t != time)] : [.. _settings.SoundOffTimes, time];

        _countdown.ValueChanged += (_, e) =>
        {
            if (!_filling)
            {
                _settings.CountdownSeconds = (int)Math.Round(e.NewValue);
            }
        };
        var countdownRow = new DockPanel
        {
            Margin = new Thickness(0, 6, 0, 8),
            ToolTip = "For this long before the bind ends the banner counts down a second at a time. Off: no countdown.",
        };
        System.Windows.Automation.AutomationProperties.SetName(_countdown, "Countdown");
        countdownRow.Children.Add(new TextBlock { Text = "Countdown", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        countdownRow.Children.Add(_countdown);
        FrameworkElement countdown = countdownRow;
        if (Compact)
        {
            countdownRow.Children.Remove(_countdown);
            countdown = new SettingRow("Countdown", new SliderBox(_countdown)) { BorderThickness = new Thickness(0), ToolTip = countdownRow.ToolTip };
        }
        _countdownRow = countdown;
        _glowOff.SetResourceReference(StyleProperty, "Muted");

        _soundBody.Children.Add(_soundHost);

        _glowHost.Margin = new Thickness(0, 0, 0, 4);
        var screenPage = new StackPanel { Children = { _glowOff, _glowHost } };

        // Top to bottom: the times, the countdown, the banner, the sounds. The tick has its own box, so the sound's doesn't grey it.
        var banner = new Button
        {
            Content = "Banner defaults", HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Open the Banners page (under App): how banners look and behave",
        };
        banner.Click += (_, _) => _context?.Actions.OpenSettingsPage(AppPages.Banners);
        var alertsPage = new StackPanel { Children = { timesPage } };
        if (Compact)
        {
            // Banner and Countdown side by side, then Sound: each headed, its box to the left of its name.
            var columns = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            banner.HorizontalAlignment = HorizontalAlignment.Right;
            var bannerHead = Head("banner", "Banner", "Show a banner at each time", on => _settings.ShowBanner = on, banner);
            bannerHead.VerticalAlignment = VerticalAlignment.Top;
            columns.Children.Add(bannerHead);
            countdown.Margin = new Thickness(0);
            Grid.SetColumn(countdown, 2);
            columns.Children.Add(countdown);
            alertsPage.Children.Add(columns);
            var soundHead = Head("sound", "Sound", "Play a sound at each time", on => _settings.PlaySound = on, null);
            soundHead.Margin = new Thickness(0, 12, 0, 4);
            alertsPage.Children.Add(soundHead);
        }
        else
        {
            alertsPage.Children.Add(countdown);
            alertsPage.Children.Add(SwitchLine("banner", "Banner", "Show a banner at each time", on => _settings.ShowBanner = on, banner));
            alertsPage.Children.Add(SwitchLine("sound", "Sound", "Play a sound at each time", on => _settings.PlaySound = on, null));
        }
        alertsPage.Children.Add(_soundBody);
        alertsPage.Children.Add(_tickHost);

        _alertsBox.SetResourceReference(StyleProperty, "FillBox");
        _alertsBox.Click += (_, _) =>
        {
            var on = _alertsBox.IsChecked == true;
            (_settings.ShowBanner, _settings.PlaySound) = (on, on);
        };
        var glowBox = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0), ToolTip = "Screen effect on or off" };
        glowBox.SetResourceReference(StyleProperty, "FillBox");
        glowBox.Click += (_, _) => _settings.ScreenGlow = glowBox.IsChecked == true;
        _switches["glow"] = glowBox;

        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        var pages = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        AddTab(tabs, pages, "alerts", "Alerts", _alertsBox, alertsPage);
        AddTab(tabs, pages, "glow", "Screen effect", glowBox, screenPage);
        var rail = new Border { Child = tabs, BorderThickness = new Thickness(0, 0, 0, 1) };
        rail.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        var tabbed = new DockPanel();
        DockPanel.SetDock(rail, Dock.Top);
        tabbed.Children.Add(rail);
        tabbed.Children.Add(pages);
        body.Children.Add(tabbed);

        var test = new Button { Content = "Test", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        test.ToolTip = "Shows the alerts that are on, as if the bind were ending";
        test.Click += (_, _) => _test();
        var recalibrate = new Button
        {
            Content = "Recalibrate icon", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 8, 0, 0),
            ToolTip = "Box the bind icon again, while you have the boss bound",
        };
        recalibrate.Click += (_, _) => _context?.Actions.Calibrate(BossBindModule.IconId, redraw: true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { } };
        test.Margin = new Thickness(0, 8, 0, 0);
        buttons.Children.Add(test);
        buttons.Children.Add(recalibrate);
        body.Children.Add(buttons);
        card.Child = body;
        page.Children.Add(card);

        // How late "Boss bind ended" comes after the estimated end: its own card, as it is tuned by feel.
        var endCard = new Border();
        endCard.SetResourceReference(StyleProperty, "Card");
        var endBody = new StackPanel();
        endBody.Children.Add(new TextBlock { Text = "End alert timing", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        _endDelay.ValueChanged += (_, e) =>
        {
            if (!_filling)
            {
                _settings.EndDelayMilliseconds = (int)Math.Round(e.NewValue);
            }
        };
        var endRow = new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 4),
            ToolTip = "How long after the bind's estimated end \"Boss bind ended\" comes. Raise it if the alert comes early, lower it if it comes late.",
        };
        System.Windows.Automation.AutomationProperties.SetName(_endDelay, "Delay");
        endRow.Children.Add(new TextBlock { Text = "Delay", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        endRow.Children.Add(_endDelay);
        endBody.Children.Add(endRow);
        var endReset = new Button
        {
            Content = "Reset", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8),
            ToolTip = $"Back to {BossBindSettings.DefaultEndDelayMilliseconds / 1000.0:0.00} s",
        };
        endReset.Click += (_, _) => _settings.EndDelayMilliseconds = BossBindSettings.DefaultEndDelayMilliseconds;
        endBody.Children.Add(endReset);
        var endHint = new TextBlock
        {
            Text = "How long after the bind's estimated end \"Boss bind ended\" comes. Raise it if it comes early, lower it if late.",
            TextWrapping = TextWrapping.Wrap,
        };
        endHint.SetResourceReference(StyleProperty, "Muted");
        endBody.Children.Add(endHint);
        if (Compact)
        {
            endRow.Children.Remove(_endDelay);
            endBody.Children.Clear();
            endReset.Margin = new Thickness(8, 0, 0, 0);
            var delay = new DockPanel();
            DockPanel.SetDock(endReset, Dock.Right);
            delay.Children.Add(endReset);
            delay.Children.Add(new SliderBox(_endDelay));
            endBody.Children.Add(new SettingHeading("End alert timing"));
            endBody.Children.Add(new SettingRow("Delay", delay) { BorderThickness = new Thickness(0), ToolTip = endRow.ToolTip });
            delay.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        endCard.Child = endBody;
        page.Children.Add(endCard);

        _soundHost.Content = _context?.Alerts.CreateSoundOptions(_settings, "Warning");
        _tickHost.Content = _context?.Alerts.CreateSoundOptions(_settings.TickSoundOptions, "Countdown");
        _glowHost.Content = _context?.Alerts.CreateScreenGlowOptions(_settings, _settings);
        return page;
    }

    private void AddTab(Panel tabs, Grid pages, string name, string text, CheckBox box, UIElement page)
    {
        box.Margin = new Thickness(0, 0, 3, 0); // each box sits closer to its own name than to the tab before it
        var item = new DockPanel { Margin = new Thickness(0, 0, 22, 0) };
        var tab = new RadioButton { Content = text, GroupName = "boss-bind-tab", Tag = name, IsChecked = name == "alerts" };
        tab.SetResourceReference(StyleProperty, "MainTab");
        TabSwitch.SetBox(tab, box);
        tab.Checked += (_, _) => ShowPage(name);
        item.Children.Add(box);
        item.Children.Add(tab);
        tabs.Children.Add(item);
        page.Visibility = name == "alerts" ? Visibility.Visible : Visibility.Collapsed;
        _pages[name] = page;
        pages.Children.Add(page);
    }

    // One line of the Alerts tab: its own box and name, then what goes with it.
    private DockPanel SwitchLine(string key, string text, string tip, Action<bool> set, UIElement? rest)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0), ToolTip = tip };
        box.SetResourceReference(StyleProperty, "FillBox");
        box.Click += (_, _) => set(box.IsChecked == true);
        _switches[key] = box;
        var line = new DockPanel { Margin = new Thickness(0, 0, 0, rest is null ? 6 : 10) };
        line.Children.Add(box);
        line.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        line.Children.Add(rest ?? new Control { Focusable = false });
        return line;
    }

    // The Compact style's heading of a part: its box, then its name, and what goes with it at the right.
    private DockPanel Head(string key, string text, string tip, Action<bool> set, FrameworkElement? rest)
    {
        var line = SwitchLine(key, text, tip, set, null);
        line.Margin = new Thickness(0);
        var box = (CheckBox)line.Children[0];
        box.Margin = new Thickness(0, 0, 6, 0);
        System.Windows.Automation.AutomationProperties.SetName(box, text);
        line.Children.Clear();
        line.Children.Add(box);
        if (rest is not null)
        {
            DockPanel.SetDock(rest, Dock.Right);
            line.Children.Add(rest);
        }
        line.Children.Add(new SettingHeading(text) { BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    private void ShowPage(string name)
    {
        foreach (var (key, page) in _pages)
        {
            page.Visibility = key == name ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void Refresh()
    {
        _missing.Visibility = _context is not null && _context.TemplateImages.Get(BossBindModule.IconId) is null
            ? Visibility.Visible
            : Visibility.Collapsed;
        _undo.IsEnabled = !_settings.SameAs(_opened);
        _switches["banner"].IsChecked = _settings.ShowBanner;
        _switches["sound"].IsChecked = _settings.PlaySound;
        _switches["glow"].IsChecked = _settings.ScreenGlow;
        _alertsBox.IsChecked = _settings.ShowBanner || _settings.PlaySound;
        _countdownRow.IsEnabled = _settings.ShowBanner || _settings.TickSound;
        _soundBody.IsEnabled = _settings.PlaySound;
        _glowOff.Visibility = _settings.ScreenGlow ? Visibility.Collapsed : Visibility.Visible;
        _soundHost.Visibility = _soundHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        _glowHost.Visibility = _settings.ScreenGlow && _glowHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        _tickHost.Visibility = _tickHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        _filling = true;
        _countdown.Value = _settings.CountdownSeconds;
        _endDelay.Value = _settings.EndDelayMilliseconds;
        _filling = false;
        ShowTags();
    }

    private void ShowTags()
    {
        var times = _settings.WarnSeconds.ToList();
        if (_settings.AlertAtEnd)
        {
            times.Add(0);
        }
        _timeline.CanAdd = _settings.WarnSeconds.Count < BossBindSettings.MaxWarnings;
        _timeline.BannerOn = t => !_settings.BannerOffTimes.Contains(t);
        _timeline.SoundOn = t => !_settings.SoundOffTimes.Contains(t);
        _timeline.BannerEnabled = _settings.ShowBanner;
        _timeline.SoundEnabled = _settings.PlaySound;
        _timeline.Countdown = _settings.ShowBanner || _settings.TickSound ? _settings.CountdownSeconds : 0;
        _timeline.CountdownSound = _settings.TickSound;
        _timeline.SetTimes(times);
    }
}
