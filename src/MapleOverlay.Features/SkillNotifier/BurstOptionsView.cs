using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// One burst window, kept short: its title and how it is told (the buff icon, or its own button), then for the buff icon
/// its calibration and whether it lasts while shown or a set time, and the time itself only when one is used.
/// Shared by all of the character's skills.
/// </summary>
internal sealed class BurstOptionsView : StackPanel
{
    private readonly BurstSettings _burst;
    private readonly string _iconId;
    private readonly ITemplateImages? _icons;
    private readonly IAppActions _actions;
    private readonly ComboBox _source = new() { MinWidth = 0, ToolTip = "How the app tells this burst has started" };
    private readonly ComboBox _lasts = new() { MinWidth = 0, ToolTip = "As long as the buff icon shows, or a set time from when it is first seen" };
    // Two lines (the calibrate button and its state, then how long it lasts) so nothing is cut off or wraps at the narrowest window.
    private readonly Grid _iconRow = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _calibrateText = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DockPanel _timeRow = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly Button _calibrate = new() { Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0) };
    private const double NameWidth = 62;
    private bool _filling;
    private readonly bool _compact;

    public BurstOptionsView(
        string title, BurstSettings burst, string iconId, ITemplateImages? icons, IAppActions actions, bool compact = false, string? flagPath = null)
    {
        _compact = compact;
        (_burst, _iconId, _icons, _actions) = (burst, iconId, icons, actions);
        Margin = new Thickness(0, 4, 0, 4);

        var head = new DockPanel();
        var name = new TextBlock
        {
            Text = title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Width = NameWidth, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Used by every skill of this character",
        };
        DockPanel.SetDock(name, Dock.Left);
        head.Children.Add(name);
        _source.Items.Add(new ComboBoxItem { Content = "Buff icon", Tag = BurstSource.BuffIcon });
        _source.Items.Add(new ComboBoxItem { Content = $"{title} button", Tag = BurstSource.Slot });
        _source.SelectionChanged += (_, _) =>
        {
            if (!_filling && _source.SelectedItem is ComboBoxItem { Tag: BurstSource source })
            {
                _burst.Source = source;
            }
        };
        head.Children.Add(_source);
        Children.Add(head);

        _calibrate.Click += (_, _) => _actions.Calibrate(_iconId, redraw: HasIcon);
        _calibrate.Content = _calibrateText;
        // Under the name: "Not set" where the name is; the calibrate button and "While shown / Timer" lined up under the box above.
        _iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NameWidth + 8) });
        _iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _iconRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _iconRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(_calibrate, 1);
        _calibrate.HorizontalAlignment = HorizontalAlignment.Stretch;
        _lasts.HorizontalAlignment = HorizontalAlignment.Stretch;
        _lasts.Margin = new Thickness(0, 4, 0, 0);
        _iconRow.Children.Add(_calibrate);
        _lasts.Items.Add(new ComboBoxItem { Content = "While shown", Tag = BurstLength.WhileShown });
        _lasts.Items.Add(new ComboBoxItem { Content = "Timer", Tag = BurstLength.Timer });
        _lasts.SelectionChanged += (_, _) =>
        {
            if (!_filling && _lasts.SelectedItem is ComboBoxItem { Tag: BurstLength length })
            {
                _burst.Lasts = length;
            }
        };
        Grid.SetRow(_lasts, 1);
        Grid.SetColumn(_lasts, 1);
        _state.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn"); // as the other calibration warnings
        _state.ToolTip = "No picture of this buff icon yet, so the app can't tell when this burst starts";
        _iconRow.Children.Add(_state);
        _iconRow.Children.Add(_lasts);
        Children.Add(_iconRow);

        var seconds = new TextBlock { Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        seconds.SetBinding(TextBlock.TextProperty, new Binding(nameof(BurstSettings.Seconds)) { Source = burst, StringFormat = "{0} s" });
        DockPanel.SetDock(seconds, Dock.Right);
        _timeRow.Children.Add(seconds);
        var slider = new Slider
        {
            Minimum = BurstSettings.MinSeconds, Maximum = BurstSettings.MaxSeconds, TickFrequency = 1,
            IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
        };
        slider.SetBinding(RangeBase.ValueProperty, new Binding(nameof(BurstSettings.Seconds)) { Source = burst, Mode = BindingMode.TwoWay });
        _timeRow.Children.Add(slider);
        Children.Add(_timeRow);

        if (compact)
        {
            BuildCompactRow(title, flagPath, head, name);
        }

        // Subscribed only while shown: the settings and the calibration outlive this view.
        Loaded += (_, _) =>
        {
            Subscribe(false);
            Subscribe(true);
            Refresh();
        };
        Unloaded += (_, _) => Subscribe(false);
        Refresh();
    }

    // One line: the tick box (does this skill glow only during it) as the name, where the icon comes from, how long it lasts,
    // and a small calibrate button that turns amber while there is no picture of the icon yet.
    private void BuildCompactRow(string title, string? flagPath, DockPanel head, TextBlock name)
    {
        head.Children.Remove(_source);
        _iconRow.Children.Clear();
        Children.Clear();
        Margin = new Thickness(0, 2, 0, 2);
        var box = new CheckBox
        {
            Content = title == "Mini burst" ? "Mini" : title,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
            ToolTip = $"Glow only while {title.ToLowerInvariant()} is on. Where the icon comes from is shared by every skill.",
        };
        if (flagPath is not null)
        {
            box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(flagPath));
        }
        var row = new Grid();
        // Short choices so the whole line fits in half a card; the tooltips say what each means.
        foreach (var item in _source.Items.OfType<ComboBoxItem>())
        {
            item.ToolTip = item.Content as string;
            item.Content = item.Tag is BurstSource.BuffIcon ? "Icon" : "Button";
        }
        foreach (var item in _lasts.Items.OfType<ComboBoxItem>())
        {
            item.ToolTip = item.Content as string;
            item.Content = item.Tag is BurstLength.WhileShown ? "Shown" : "Timer";
        }
        _source.ToolTip = "How the app tells this has started: Icon is the buff icon showing; Button is the quickslot button";
        _lasts.ToolTip = "Shown lasts as long as the buff icon shows; Timer is a set time from when it is first seen";
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _source.HorizontalAlignment = HorizontalAlignment.Stretch;
        _lasts.HorizontalAlignment = HorizontalAlignment.Stretch;
        _lasts.Margin = new Thickness(4, 0, 0, 0);
        _source.Margin = new Thickness(0);
        _calibrate.Margin = new Thickness(4, 0, 0, 0);
        _calibrate.Padding = new Thickness(7, 2, 7, 3);
        _calibrate.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(_source, 1);
        Grid.SetColumn(_lasts, 2);
        Grid.SetColumn(_calibrate, 3);
        row.Children.Add(box);
        row.Children.Add(_source);
        row.Children.Add(_lasts);
        row.Children.Add(_calibrate);
        _timeRow.Margin = new Thickness(68, 4, 0, 0);
        Children.Add(row);
        Children.Add(_timeRow);
    }

    private bool HasIcon => _icons?.Get(_iconId) is not null;

    private void Subscribe(bool on)
    {
        if (on)
        {
            _burst.PropertyChanged += OnChanged;
            if (_icons is not null)
            {
                _icons.Changed += OnChanged;
            }
        }
        else
        {
            _burst.PropertyChanged -= OnChanged;
            if (_icons is not null)
            {
                _icons.Changed -= OnChanged;
            }
        }
    }

    private void OnChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        _filling = true;
        var fromSlot = _burst.Source == BurstSource.Slot;
        _source.SelectedIndex = fromSlot ? 1 : 0;
        _lasts.SelectedIndex = _burst.Lasts == BurstLength.Timer ? 1 : 0;
        _filling = false;
        _iconRow.Visibility = fromSlot ? Visibility.Collapsed : Visibility.Visible;
        if (_compact)
        {
            _lasts.Visibility = fromSlot ? Visibility.Collapsed : Visibility.Visible;
            _calibrate.Visibility = fromSlot ? Visibility.Collapsed : Visibility.Visible;
            _calibrateText.Text = "⌖";
            _calibrate.ToolTip = HasIcon ? "Recalibrate the icon" : "Calibrate the icon: no picture of it yet, so the app can't tell when this starts";
            if (HasIcon)
            {
                _calibrate.ClearValue(Control.ForegroundProperty);
            }
            else
            {
                _calibrate.SetResourceReference(Control.ForegroundProperty, "Theme.Warn");
            }
        }
        _timeRow.Visibility = fromSlot || _burst.Lasts == BurstLength.Timer ? Visibility.Visible : Visibility.Collapsed;
        if (!_compact)
        {
            _calibrateText.Text = HasIcon ? "Recalibrate icon" : "Calibrate icon";
        }
        _state.Text = HasIcon ? "" : "Not set";
    }
}
