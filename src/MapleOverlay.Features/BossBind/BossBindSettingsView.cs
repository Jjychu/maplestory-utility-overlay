using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.BossBind;

/// <summary>
/// The Boss Bind page: the times as tags with a slider for the open one, then one row per alert (banner, sound, screen
/// glow) with its own switch, the sound and screen glow options under the switches that are on. Built in code to stay short.
/// DataContext is a <see cref="BossBindSettings"/>.
/// </summary>
public sealed class BossBindSettingsView : UserControl
{
    private readonly IModuleContext? _context;
    private readonly BossBindSettings _settings;
    private readonly Action _test;
    private readonly BossBindSettings _opened = new();
    private readonly TimelineEditor _timeline = new(0, BossBindSettings.MaxWarnSeconds, t => t == 0 ? "End" : $"{t}s", $"{BossBindSettings.MaxWarnSeconds} s before", "")
    {
        IsFixed = t => t == 0, DragMin = 1,
    };
    private readonly Button _endAdd = new()
    {
        Content = "+ At the end", Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 0, 4),
        HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Also alert when the bind ends",
    };
    private readonly Border _missing = new();
    private readonly Button _undo = new() { Content = "Undo all", VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<string, CheckBox> _switches = [];
    private readonly ContentControl _soundHost = new();
    private readonly ContentControl _glowHost = new();
    private readonly ContentControl _tickHost = new() { Margin = new Thickness(0, 4, 0, 0), Focusable = false };
    private readonly CheckBox _tickBox = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Slider _countdown = new()
    {
        Minimum = 0, Maximum = BossBindSettings.MaxCountdownSeconds, TickFrequency = 1, IsSnapToTickEnabled = true,
        SmallChange = 1, LargeChange = 5, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _countdownText = new() { Width = 60, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _endDelay = new()
    {
        Minimum = 0, Maximum = BossBindSettings.MaxEndDelayMilliseconds, TickFrequency = 50, IsSnapToTickEnabled = true,
        SmallChange = 50, LargeChange = 100, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _endDelayText = new() { Width = 60, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _bannerOff = new() { Text = "Off. Click the box to turn it on.", Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock _soundOff = new() { Text = "Off. Click the box to turn it on.", Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock _glowOff = new() { Text = "Off. Click the box to turn it on.", Margin = new Thickness(0, 0, 0, 4) };
    private readonly StackPanel _bannerBody = new();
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

        // The times first, then one tab for each alert with its own box: banner, sound and screen glow.
        var timesPage = new StackPanel();
        timesPage.Children.Add(new TextBlock { Text = "Times", Margin = new Thickness(0, 0, 0, 4) });
        timesPage.Children.Add(_timeline);
        timesPage.Children.Add(_endAdd);
        _timeline.AddRequested += () =>
        {
            var free = new[] { 5, 10, 3, 2, 1, 15, 20, 30 }.Where(t => !_settings.WarnSeconds.Contains(t)).Cast<int?>().FirstOrDefault();
            if (free is { } seconds && _settings.AddWarning(seconds))
            {
                Refresh();
                _timeline.Select(seconds);
            }
        };
        _timeline.RemoveRequested += time =>
        {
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
            _settings.WarnSeconds = new System.Collections.ObjectModel.ObservableCollection<int>(_settings.WarnSeconds.Select(t => t == from ? to : t));
        _endAdd.Click += (_, _) => _settings.AlertAtEnd = true;
        UIElement times = timesPage;

        _countdown.ValueChanged += (_, e) =>
        {
            if (!_filling)
            {
                _settings.CountdownSeconds = (int)Math.Round(e.NewValue);
            }
        };
        var countdownRow = new DockPanel
        {
            Margin = new Thickness(0, 0, 0, 8),
            ToolTip = "For this long before the bind ends the banner counts down a second at a time. Off: no countdown.",
        };
        DockPanel.SetDock(_countdownText, Dock.Right);
        countdownRow.Children.Add(new TextBlock { Text = "Countdown", Width = 76, VerticalAlignment = VerticalAlignment.Center });
        countdownRow.Children.Add(_countdownText);
        countdownRow.Children.Add(_countdown);
        _bannerBody.Children.Add(countdownRow);
        _bannerBody.Children.Add(new TextBlock
        {
            Text = "Move the banner in Edit layout, and style it on the Banners page.", TextWrapping = TextWrapping.Wrap,
        });
        ((TextBlock)_bannerBody.Children[1]).SetResourceReference(StyleProperty, "Muted");
        _bannerOff.SetResourceReference(StyleProperty, "Muted");
        _soundOff.SetResourceReference(StyleProperty, "Muted");
        _glowOff.SetResourceReference(StyleProperty, "Muted");
        var bannerPage = new StackPanel { Children = { _bannerOff, _bannerBody } };

        _soundHost.Margin = new Thickness(0, 0, 0, 4);
        _tickBox.SetResourceReference(StyleProperty, "FillBox");
        _tickBox.Click += (_, _) => _settings.TickSound = _tickBox.IsChecked == true;
        var tickRow = new DockPanel();
        tickRow.Children.Add(_tickBox);
        tickRow.Children.Add(new TextBlock { Text = "Tick at each second of the countdown", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var tickSection = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        tickSection.Children.Add(new TextBlock { Text = "Countdown Tick", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        tickSection.Children.Add(tickRow);
        tickSection.Children.Add(_tickHost);
        var soundPage = new StackPanel { Children = { _soundOff, _soundHost, tickSection } };

        _glowHost.Margin = new Thickness(0, 0, 0, 4);
        var screenPage = new StackPanel { Children = { _glowOff, _glowHost } };

        var tabs = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
        var pages = new Grid();
        AddTab(tabs, pages, "times", "Times", null, times, null);
        AddTab(tabs, pages, "banner", "Banner", "banner", bannerPage, on => _settings.ShowBanner = on);
        AddTab(tabs, pages, "sound", "Sound", "sound", soundPage, on => _settings.PlaySound = on);
        AddTab(tabs, pages, "glow", "Screen effect", "glow", screenPage, on => _settings.ScreenGlow = on);
        body.Children.Add(tabs);
        body.Children.Add(pages);
        ShowPage("times");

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
        DockPanel.SetDock(_endDelayText, Dock.Right);
        endRow.Children.Add(new TextBlock { Text = "Delay", Width = 76, VerticalAlignment = VerticalAlignment.Center });
        endRow.Children.Add(_endDelayText);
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
        endCard.Child = endBody;
        page.Children.Add(endCard);

        _soundHost.Content = _context?.Alerts.CreateSoundOptions(_settings);
        _tickHost.Content = _context?.Alerts.CreateSoundOptions(_settings.TickSoundOptions);
        _glowHost.Content = _context?.Alerts.CreateScreenGlowOptions(_settings, _settings);
        return page;
    }

    private void AddTab(WrapPanel tabs, Grid pages, string name, string text, string? switchKey, UIElement page, Action<bool>? set)
    {
        var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 4) };
        if (switchKey is not null && set is not null)
        {
            var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = $"{text} on or off" };
            box.SetResourceReference(StyleProperty, "FillBox");
            box.Click += (_, _) => set(box.IsChecked == true);
            _switches[switchKey] = box;
            item.Children.Add(box);
        }
        var tab = new RadioButton { Content = text, GroupName = "boss-bind-tab", Tag = name };
        tab.SetResourceReference(StyleProperty, "AlertTab");
        tab.Checked += (_, _) => ShowPage(name);
        item.Children.Add(tab);
        tabs.Children.Add(item);
        page.Visibility = Visibility.Collapsed;
        _pages[name] = page;
        pages.Children.Add(page);
        if (name == "times")
        {
            tab.IsChecked = true;
        }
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
        _bannerOff.Visibility = _settings.ShowBanner ? Visibility.Collapsed : Visibility.Visible;
        _bannerBody.Visibility = _settings.ShowBanner ? Visibility.Visible : Visibility.Collapsed;
        _soundOff.Visibility = _settings.PlaySound ? Visibility.Collapsed : Visibility.Visible;
        _glowOff.Visibility = _settings.ScreenGlow ? Visibility.Collapsed : Visibility.Visible;
        _soundHost.Visibility = _settings.PlaySound && _soundHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        _glowHost.Visibility = _settings.ScreenGlow && _glowHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        _tickBox.IsChecked = _settings.TickSound;
        _tickHost.Visibility = _settings.TickSound && _tickHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        _filling = true;
        _countdown.Value = _settings.CountdownSeconds;
        _endDelay.Value = _settings.EndDelayMilliseconds;
        _filling = false;
        _endDelayText.Text = $"{_settings.EndDelayMilliseconds / 1000.0:0.00} s";
        _countdownText.Text = _settings.CountdownSeconds == 0 ? "Off" : $"{_settings.CountdownSeconds} s";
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
        _timeline.SetTimes(times);
        _endAdd.Visibility = _settings.AlertAtEnd ? Visibility.Collapsed : Visibility.Visible;
    }
}
