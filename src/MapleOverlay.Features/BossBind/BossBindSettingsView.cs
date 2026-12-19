using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Core;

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
    private readonly WrapPanel _tags = new();
    private readonly DockPanel _editor = new() { Margin = new Thickness(0, 2, 0, 4), Visibility = Visibility.Collapsed };
    private readonly Slider _slider = new()
    {
        Minimum = 1, Maximum = BossBindSettings.MaxWarnSeconds, TickFrequency = 1, IsSnapToTickEnabled = true,
        SmallChange = 1, LargeChange = 1, IsDirectionReversed = true, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _sliderText = new() { Width = 76, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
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
    private readonly TextBlock _bannerOff = new() { Text = "Off. Click the box to turn it on.", Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock _soundOff = new() { Text = "Off. Click the box to turn it on.", Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock _glowOff = new() { Text = "Off. Click the box to turn it on.", Margin = new Thickness(0, 0, 0, 4) };
    private readonly StackPanel _bannerBody = new();
    private readonly Dictionary<string, UIElement> _pages = [];
    private int? _editing;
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
            _editing = null;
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
        _slider.ValueChanged += OnSliderChanged;
        DockPanel.SetDock(_sliderText, Dock.Right);
        _editor.Children.Add(_sliderText);
        _editor.Children.Add(_slider);

        // The times first, then one tab for each alert with its own box: banner, sound and screen glow.
        var timesPage = new StackPanel();
        timesPage.Children.Add(new TextBlock { Text = "Times", Margin = new Thickness(0, 0, 0, 4) });
        timesPage.Children.Add(_tags);
        timesPage.Children.Add(_editor);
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
        var muted = (Style)Application.Current.FindResource("Muted");
        _bannerBody.Children.Add(countdownRow);
        _bannerBody.Children.Add(new TextBlock
        {
            Text = "Move the banner in Edit layout, and style it on the Banners page.", Style = muted, TextWrapping = TextWrapping.Wrap,
        });
        _bannerOff.Style = muted;
        _soundOff.Style = muted;
        _glowOff.Style = muted;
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
        AddTab(tabs, pages, "glow", "Screen glow", "glow", screenPage, on => _settings.ScreenGlow = on);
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

    private static string TimeName(int seconds) => $"{seconds} s before";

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
        _filling = false;
        _countdownText.Text = _settings.CountdownSeconds == 0 ? "Off" : $"{_settings.CountdownSeconds} s";
        ShowTags();
    }

    private void ShowTags()
    {
        var times = _settings.WarnSeconds.ToList();
        if (_editing is { } open && !times.Contains(open))
        {
            _editing = null;
        }
        _tags.Children.Clear();
        foreach (var seconds in times)
        {
            var tag = new Button { Content = TimeName(seconds), Padding = new Thickness(10, 2, 10, 3), ToolTip = "Change this time" };
            if (seconds == _editing)
            {
                tag.SetResourceReference(StyleProperty, "Primary");
                tag.Padding = new Thickness(10, 2, 10, 3);
            }
            var at = seconds;
            tag.Click += (_, _) =>
            {
                _editing = _editing == at ? null : at;
                Refresh();
            };
            var remove = new Button { Content = "×", ToolTip = "Remove this time", Margin = new Thickness(2, 0, 0, 0) };
            remove.SetResourceReference(StyleProperty, "Plain");
            remove.Click += (_, _) => _settings.RemoveWarning(at);
            _tags.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 4), Children = { tag, remove },
            });
        }
        var add = new Button
        {
            Content = "+ Time", Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 8, 4),
            IsEnabled = times.Count < BossBindSettings.MaxWarnings,
        };
        add.Click += (_, _) =>
        {
            var free = new[] { 5, 10, 3, 2, 1, 15, 20, 30 }.Where(s => !times.Contains(s)).Cast<int?>().FirstOrDefault();
            if (free is { } seconds && _settings.AddWarning(seconds))
            {
                _editing = seconds;
                Refresh();
            }
        };
        _tags.Children.Add(add);

        // The end of the bind is a timing of its own, with no time to move: a tag to remove, or a button to bring it back.
        if (_settings.AlertAtEnd)
        {
            var endTag = new Button { Content = "At the end", Padding = new Thickness(10, 2, 10, 3), ToolTip = "Alerts when the bind ends" };
            var endRemove = new Button { Content = "×", ToolTip = "Remove this time", Margin = new Thickness(2, 0, 0, 0) };
            endRemove.SetResourceReference(StyleProperty, "Plain");
            endRemove.Click += (_, _) => _settings.AlertAtEnd = false;
            _tags.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Children = { endTag, endRemove },
            });
        }
        else
        {
            var endAdd = new Button
            {
                Content = "+ At the end", Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 0, 4),
                ToolTip = "Also alert when the bind ends",
            };
            endAdd.Click += (_, _) => _settings.AlertAtEnd = true;
            _tags.Children.Add(endAdd);
        }

        _editor.Visibility = _editing is null ? Visibility.Collapsed : Visibility.Visible;
        if (_editing is { } value)
        {
            _filling = true;
            _slider.Value = value;
            _filling = false;
            _sliderText.Text = TimeName(value);
        }
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_filling || _editing is not { } from)
        {
            return;
        }
        var to = (int)Math.Round(e.NewValue);
        // Dragging past another tag leaves this one where it was, so two never merge into one.
        if (to == from || _settings.WarnSeconds.Contains(to))
        {
            return;
        }
        _editing = to;
        _settings.AddWarning(to);
        _settings.RemoveWarning(from);
        Refresh();
    }
}
