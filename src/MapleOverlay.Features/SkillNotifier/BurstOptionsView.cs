using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// One burst's setup, shared by all of the character's skills: what starts it, what ends it and how long it lasts, then the
/// button's slot and the buff icon, each only while the start or the end needs it and amber while it is missing. The time
/// stays, greyed out with a note, where nothing uses it.
/// </summary>
internal sealed class BurstOptionsView : StackPanel
{
    private const double IconSide = 24;

    private readonly BurstSettings _burst;
    private readonly WatchedSkill _button;
    private readonly Func<string> _iconId; // each character has its own
    private readonly ICharacterData? _character;
    private readonly ITemplateImages? _icons;
    private readonly ComboBox _source = new() { MinWidth = 0 };
    private readonly ComboBox _lasts = new() { MinWidth = 0 };
    private readonly SettingRow _slotRow;
    private readonly SettingRow _iconRow;
    private readonly SettingRow _timeRow;
    private readonly TextBlock _slotState = State();
    private readonly TextBlock _iconState = State();
    private readonly Button _pick = new() { Padding = new Thickness(8, 2, 8, 3) };
    private readonly Button _calibrate = new() { Padding = new Thickness(8, 2, 8, 3) };
    private readonly Image _icon = new() { Width = IconSide, Height = IconSide, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _timeNote = new()
    {
        Text = "Not needed: the burst only starts once the icon is seen.", TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 4),
    };
    private bool _filling;

    /// <param name="button">The burst's entry, whose slot is the button.</param>
    /// <param name="pickSlot">Lets the player pick that slot.</param>
    public BurstOptionsView(
        string title, BurstSettings burst, WatchedSkill button, Func<string> iconId, ITemplateImages? icons, IAppActions actions,
        Func<WatchedSkill, Task> pickSlot, ICharacterData? character = null)
    {
        (_burst, _button, _iconId, _icons, _character) = (burst, button, iconId, icons, character);

        Children.Add(new TextBlock
        {
            Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), ToolTip = "Used by every skill of this character",
        });

        _source.Items.Add(new ComboBoxItem { Content = $"{title} Button", Tag = BurstSource.Slot });
        _source.Items.Add(new ComboBoxItem { Content = "Buff Icon", Tag = BurstSource.BuffIcon });
        _source.ToolTip = "What starts it: its button being used, or its buff icon showing";
        _source.SelectionChanged += (_, _) =>
        {
            if (!_filling && _source.SelectedItem is ComboBoxItem { Tag: BurstSource source })
            {
                _burst.Source = source;
            }
        };
        _lasts.Items.Add(new ComboBoxItem { Content = "After a Set Time", Tag = BurstLength.Timer });
        _lasts.Items.Add(new ComboBoxItem { Content = "When the Buff Icon Goes", Tag = BurstLength.WhileShown });
        _lasts.ToolTip = "What ends it, whatever started it";
        _lasts.SelectionChanged += (_, _) =>
        {
            if (!_filling && _lasts.SelectedItem is ComboBoxItem { Tag: BurstLength length })
            {
                _burst.Lasts = length;
            }
        };
        AutomationProperties.SetName(_source, $"{title} starts with");
        AutomationProperties.SetName(_lasts, $"{title} ends");

        var time = new NumberBox
        {
            Maximum = BurstSettings.MaxSeconds, Minimum = BurstSettings.MinSeconds, Unit = " s", NumberFormat = "0", Label = "Lasts",
        };
        AutomationProperties.SetName(time, $"{title} lasts");
        time.SetBinding(RangeBase.ValueProperty, new Binding(nameof(BurstSettings.Seconds)) { Source = burst, Mode = BindingMode.TwoWay });

        AutomationProperties.SetName(_pick, $"{title} slot");
        _pick.Click += async (_, _) =>
        {
            _pick.IsEnabled = false;
            try
            {
                await pickSlot(_button);
            }
            finally
            {
                _pick.IsEnabled = true;
            }
        };
        AutomationProperties.SetName(_icon, $"{title} icon");
        RenderOptions.SetBitmapScalingMode(_icon, BitmapScalingMode.HighQuality);
        _calibrate.Click += (_, _) => actions.Calibrate(_iconId(), redraw: Template is not null);

        Children.Add(new SettingRow("Starts With", _source));
        Children.Add(_slotRow = new SettingRow("Button", Line(_slotState, _pick)));
        Children.Add(new SettingRow("Ends", _lasts));
        Children.Add(_timeRow = new SettingRow("Lasts", new SliderBox(time)));
        _timeNote.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        Children.Add(_timeNote);
        Children.Add(_iconRow = new SettingRow("Buff Icon", Line(_iconState, _calibrate, _icon)));
        foreach (var row in Children.OfType<SettingRow>())
        {
            row.MinHeight = 36;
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

    private TemplateImageData? Template => _icons?.Get(_iconId());

    private static TextBlock State() => new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };

    private static StackPanel Line(params UIElement[] parts)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var part in parts.OrderBy(p => p is Button)) // the button last
        {
            line.Children.Add(part);
        }
        return line;
    }

    private void Subscribe(bool on)
    {
        if (on)
        {
            _burst.PropertyChanged += OnChanged;
            _button.PropertyChanged += OnButtonChanged;
            if (_character is not null)
            {
                _character.Changed += OnChanged;
            }
            if (_icons is not null)
            {
                _icons.Changed += OnChanged;
            }
        }
        else
        {
            _burst.PropertyChanged -= OnChanged;
            _button.PropertyChanged -= OnButtonChanged;
            if (_character is not null)
            {
                _character.Changed -= OnChanged;
            }
            if (_icons is not null)
            {
                _icons.Changed -= OnChanged;
            }
        }
    }

    private void OnButtonChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WatchedSkill.Slot))
        {
            Refresh();
        }
    }

    private void OnChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        _filling = true;
        _source.SelectedIndex = _burst.Source == BurstSource.Slot ? 0 : 1;
        _lasts.SelectedIndex = _burst.Lasts == BurstLength.Timer ? 0 : 1;
        _filling = false;

        Show(_slotRow, _burst.Source == BurstSource.Slot);
        Show(_iconRow, _burst.UsesIcon);
        _timeRow.IsEnabled = _burst.UsesSeconds;
        _timeRow.Opacity = _burst.UsesSeconds ? 1 : 0.45;
        Show(_timeNote, !_burst.UsesSeconds);
        var fallback = _burst.Lasts == BurstLength.WhileShown;
        _timeRow.Label = fallback ? "If Not Seen" : "Lasts";
        _timeRow.ToolTip = fallback ? "How long it goes on if the buff icon is never seen" : null;

        var slot = _button.Slot;
        _slotState.Text = slot is { } at ? $"Row {at.Row + 1} \u2022 Slot {at.Column + 1}" : "Not Set";
        Tint(_slotState, slot is null);
        _pick.Content = slot is null ? "Pick Slot" : "Change Slot";
        _pick.ToolTip = "The one quickslot button that runs the whole sequence. Its alerts can stay off.";

        var template = Template;
        _iconState.Text = template is null ? "Not Set" : "";
        Tint(_iconState, template is null);
        _calibrate.Content = template is null ? "Calibrate Icon" : "Recalibrate Icon";
        _icon.Source = template is null
            ? null
            : new SkillIconConverter().Convert(SkillIcon.From(template), typeof(ImageSource), null, CultureInfo.InvariantCulture) as ImageSource;
        Show(_icon, _icon.Source is not null);
    }

    private static void Show(UIElement part, bool on) => part.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

    private static void Tint(TextBlock text, bool missing) =>
        text.SetResourceReference(TextBlock.ForegroundProperty, missing ? "Theme.Warn" : "Theme.Text");
}
