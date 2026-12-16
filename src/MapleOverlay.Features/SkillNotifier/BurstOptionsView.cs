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
    private readonly ComboBox _source = new() { MinWidth = 120, ToolTip = "How the app tells this burst has started" };
    private readonly ComboBox _lasts = new() { MinWidth = 0, ToolTip = "As long as the buff icon shows, or a set time from when it is first seen" };
    // One row that shares its width, so nothing is cut off at the narrowest window and the row stays one line tall.
    private readonly Grid _iconRow = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _calibrateText = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DockPanel _timeRow = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly Button _calibrate = new() { Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private bool _filling;

    public BurstOptionsView(
        string title, BurstSettings burst, string iconId, ITemplateImages? icons, IAppActions actions)
    {
        (_burst, _iconId, _icons, _actions) = (burst, iconId, icons, actions);
        Margin = new Thickness(0, 4, 0, 4);

        var head = new DockPanel();
        var name = new TextBlock
        {
            Text = title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0), ToolTip = "Used by every skill of this character",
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
        _iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 40 });
        _iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _iconRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 40 });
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
        Grid.SetColumn(_state, 1);
        Grid.SetColumn(_lasts, 2);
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
        _timeRow.Visibility = fromSlot || _burst.Lasts == BurstLength.Timer ? Visibility.Visible : Visibility.Collapsed;
        _calibrateText.Text = HasIcon ? "Recalibrate icon" : "Calibrate icon";
        _state.Text = HasIcon ? "" : "Not set";
    }
}
