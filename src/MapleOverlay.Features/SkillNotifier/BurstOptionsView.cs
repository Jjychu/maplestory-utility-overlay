using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>How one burst window is told: a buff icon or a skill and a length. Shared by all of the character's skills.</summary>
internal sealed class BurstOptionsView : StackPanel
{
    private const double LabelWidth = 90;

    private readonly BurstSettings _burst;
    private readonly string _iconId;
    private readonly ITemplateImages? _icons;
    private readonly IAppActions _actions;
    private readonly RadioButton _buff = Segment("Buff icon");
    private readonly RadioButton _skill = Segment("Skill");
    private readonly DockPanel _buffRow = new() { Margin = new Thickness(0, 0, 0, 4) };
    private readonly StackPanel _skillRows = new();
    private readonly Button _calibrate = new();
    private readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };

    public BurstOptionsView(
        string title, BurstSettings burst, IEnumerable<WatchedSkill> skills, string iconId, ITemplateImages? icons, IAppActions actions)
    {
        (_burst, _iconId, _icons, _actions) = (burst, iconId, icons, actions);
        Margin = new Thickness(0, 4, 0, 4);
        Children.Add(new TextBlock
        {
            Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4),
            ToolTip = "Used by every skill of this character",
        });

        var source = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        source.Children.Add(Caption("Starts with"));
        source.Children.Add(_skill);
        source.Children.Add(_buff);
        _buff.Click += (_, _) => _burst.Source = BurstSource.Buff;
        _skill.Click += (_, _) => _burst.Source = BurstSource.Skill;
        Children.Add(source);

        var caption = Caption("Icon");
        DockPanel.SetDock(caption, Dock.Left);
        _buffRow.Children.Add(caption);
        _calibrate.Click += (_, _) => _actions.Calibrate(_iconId, redraw: HasIcon);
        DockPanel.SetDock(_calibrate, Dock.Left);
        _buffRow.Children.Add(_calibrate);
        _buffRow.Children.Add(_state);
        _buffRow.LastChildFill = true;
        Children.Add(_buffRow);

        var pick = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var skillCaption = Caption("Skill");
        DockPanel.SetDock(skillCaption, Dock.Left);
        pick.Children.Add(skillCaption);
        var box = new ComboBox
        {
            Width = 230, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = skills,
            DisplayMemberPath = nameof(WatchedSkill.Name), SelectedValuePath = nameof(WatchedSkill.Id),
        };
        box.SetBinding(Selector.SelectedValueProperty, new Binding(nameof(BurstSettings.SkillId)) { Source = burst, Mode = BindingMode.TwoWay });
        pick.Children.Add(box);
        _skillRows.Children.Add(pick);

        var length = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var lengthCaption = Caption("Lasts");
        DockPanel.SetDock(lengthCaption, Dock.Left);
        length.Children.Add(lengthCaption);
        var seconds = new TextBlock { Width = 60, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        seconds.SetBinding(TextBlock.TextProperty, new Binding(nameof(BurstSettings.Seconds)) { Source = burst, StringFormat = "{0} s" });
        DockPanel.SetDock(seconds, Dock.Right);
        length.Children.Add(seconds);
        var slider = new Slider
        {
            Minimum = BurstSettings.MinSeconds, Maximum = BurstSettings.MaxSeconds, TickFrequency = 1,
            IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center,
        };
        slider.SetBinding(RangeBase.ValueProperty, new Binding(nameof(BurstSettings.Seconds)) { Source = burst, Mode = BindingMode.TwoWay });
        length.Children.Add(slider);
        _skillRows.Children.Add(length);
        Children.Add(_skillRows);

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
        var buff = _burst.Source == BurstSource.Buff;
        (_buff.IsChecked, _skill.IsChecked) = (buff, !buff);
        _buffRow.Visibility = buff ? Visibility.Visible : Visibility.Collapsed;
        _skillRows.Visibility = buff ? Visibility.Collapsed : Visibility.Visible;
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
