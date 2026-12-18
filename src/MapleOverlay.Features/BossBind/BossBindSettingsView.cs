using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Core;

namespace MapleOverlay.Features.BossBind;

/// <summary>
/// The Boss Bind page: the times as tags with a slider for the open one, then one row per alert (banner, sound, screen
/// glow) with its own switch, the sound and colour options under the switches that are on. Built in code to stay short.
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
    private readonly ContentControl _colourHost = new();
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
        var title = new TextBlock { Text = "Boss Bind", Margin = new Thickness(0) };
        title.SetResourceReference(StyleProperty, "PageTitle");
        header.Children.Add(_undo);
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
        body.Children.Add(new TextBlock { Text = "Times", Margin = new Thickness(0, 0, 0, 4) });
        body.Children.Add(_tags);
        _slider.ValueChanged += OnSliderChanged;
        DockPanel.SetDock(_sliderText, Dock.Right);
        _editor.Children.Add(_sliderText);
        _editor.Children.Add(_slider);
        body.Children.Add(_editor);

        body.Children.Add(Row("banner", "Banner", on => _settings.ShowBanner = on, "A banner with the time left (move it in Edit layout, style it on the Banners page)"));
        body.Children.Add(Row("sound", "Sound", on => _settings.PlaySound = on, "A sound at each time"));
        _soundHost.Margin = new Thickness(0, 0, 0, 4);
        body.Children.Add(_soundHost);
        body.Children.Add(Row("glow", "Screen glow", on => _settings.ScreenGlow = on, "A glow around the edges of the game screen at each time"));
        _colourHost.Margin = new Thickness(0, 0, 0, 4);
        body.Children.Add(_colourHost);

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
        _colourHost.Content = _context?.Alerts.CreateColorOptions(_settings, _settings);
        return page;
    }

    private UIElement Row(string key, string label, Action<bool> set, string tip)
    {
        var box = new CheckBox { ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
        box.SetResourceReference(StyleProperty, "Switch");
        box.Click += (_, _) => set(box.IsChecked == true);
        _switches[key] = box;
        DockPanel.SetDock(box, Dock.Right);
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        return row;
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
        _soundHost.Visibility = _settings.PlaySound && _soundHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        _colourHost.Visibility = _settings.ScreenGlow && _colourHost.Content is not null ? Visibility.Visible : Visibility.Collapsed;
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
