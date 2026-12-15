using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>One burst window: its buff icon and how long it lasts. Shared by all of the character's skills.</summary>
internal sealed class BurstOptionsView : StackPanel
{
    private const double LabelWidth = 64;

    private readonly BurstSettings _burst;
    private readonly string _iconId;
    private readonly ITemplateImages? _icons;
    private readonly IAppActions _actions;
    private readonly RadioButton _shown = Segment("While shown");
    private readonly RadioButton _timed = Segment("Timer");
    private readonly DockPanel _timerRow = new() { Margin = new Thickness(0, 0, 0, 4) };
    private readonly Button _calibrate = new();
    private readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };

    public BurstOptionsView(
        string title, BurstSettings burst, string iconId, ITemplateImages? icons, IAppActions actions)
    {
        (_burst, _iconId, _icons, _actions) = (burst, iconId, icons, actions);
        Margin = new Thickness(0, 4, 0, 4);
        Children.Add(new TextBlock
        {
            Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4),
            ToolTip = "Used by every skill of this character",
        });

        var buffRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var caption = Caption("Buff icon");
        DockPanel.SetDock(caption, Dock.Left);
        buffRow.Children.Add(caption);
        _calibrate.Click += (_, _) => _actions.Calibrate(_iconId, redraw: HasIcon);
        DockPanel.SetDock(_calibrate, Dock.Left);
        buffRow.Children.Add(_calibrate);
        buffRow.Children.Add(_state);
        Children.Add(buffRow);

        var lasts = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        lasts.Children.Add(Caption("Lasts"));
        lasts.Children.Add(_shown);
        lasts.Children.Add(_timed);
        _shown.ToolTip = "As long as the buff icon shows";
        _timed.ToolTip = "A set time from when the buff is first seen";
        _shown.Click += (_, _) => _burst.Lasts = BurstLength.WhileShown;
        _timed.Click += (_, _) => _burst.Lasts = BurstLength.Timer;
        Children.Add(lasts);

        var lengthCaption = Caption("Time");
        DockPanel.SetDock(lengthCaption, Dock.Left);
        _timerRow.Children.Add(lengthCaption);
        var seconds = new TextBlock { Width = 60, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        seconds.SetBinding(TextBlock.TextProperty, new Binding(nameof(BurstSettings.Seconds)) { Source = burst, StringFormat = "{0} s" });
        DockPanel.SetDock(seconds, Dock.Right);
        _timerRow.Children.Add(seconds);
        var slider = new Slider
        {
            Minimum = BurstSettings.MinSeconds, Maximum = BurstSettings.MaxSeconds, TickFrequency = 1,
            IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
        };
        slider.SetBinding(RangeBase.ValueProperty, new Binding(nameof(BurstSettings.Seconds)) { Source = burst, Mode = BindingMode.TwoWay });
        _timerRow.Children.Add(slider);
        Children.Add(_timerRow);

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
        var timed = _burst.Lasts == BurstLength.Timer;
        (_shown.IsChecked, _timed.IsChecked) = (!timed, timed);
        _timerRow.Visibility = timed ? Visibility.Visible : Visibility.Hidden; // keeps the block the same height
        _calibrate.Content = HasIcon ? "Recalibrate" : "Calibrate";
        _state.Text = HasIcon ? "" : "Not set";
    }

    private static TextBlock Caption(string text) =>
        new() { Text = text, Width = LabelWidth, VerticalAlignment = VerticalAlignment.Center };

    private static RadioButton Segment(string text)
    {
        var button = new RadioButton { Content = text };
        button.SetResourceReference(StyleProperty, "Segment");
        return button;
    }
}
