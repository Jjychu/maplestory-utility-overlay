using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Charges;

/// <summary>
/// The Charge Tracker page, laid out as the Summon Notifier's: the tracked skills on the left (a slim column of icons in
/// the Compact style) and the selected one's settings on the right. The look of the counts is on
/// a page of its own behind a button under the title, as Skill Notifier's Defaults is, so a long list can't push it away.
/// </summary>
public sealed class ChargeSettingsView : UserControl
{
    private const double PreviewSize = 80;

    private readonly ChargeTrackerModule _module;
    private readonly IModuleContext? _context;

    private readonly StackPanel _list = new();
    private readonly Grid _detail = new();
    private UIElement _box = new Border();
    private UIElement? _editor; // the Compact style's settings card, under the icons
    private ChargeSkill? _selected;
    private string _tab = "Alerts";
    private readonly TextBlock _character = Muted("");
    private readonly TextBlock _empty = Muted(
        "Nothing tracked yet. Add a skill or a buff to show the number in its icon's bottom-right corner, large, anywhere on your screen.");
    private readonly Button _addSkill = new() { Content = "+ Quickslot skill", Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _addBuff = new() { Content = "+ Buff" };
    private readonly StackPanel _add = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _skills = new();
    private readonly StackPanel _look = new() { Visibility = Visibility.Collapsed };
    private readonly ChargeWidgetModel _preview = new();
    private readonly Button _undo = new()
    {
        Content = "Undo all", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
        ToolTip = "Every count and its look back to how it was when you opened this window",
    };

    // What "Undo all" goes back to, and the character it was taken for.
    private string _opened = "";
    private string? _openedCharacter;

    public ChargeSettingsView(ChargeTrackerModule module, IModuleContext? context)
    {
        ArgumentNullException.ThrowIfNull(module);
        _module = module;
        _context = context;
        Remember();
        Content = Build();
        _module.PropertyChanged += (_, _) => _preview.DigitColorHex = _module.DigitColorHex;
        _module.Saved += (_, _) => ShowUndo();
        Loaded += (_, _) =>
        {
            _module.Changed -= OnChanged;
            _module.Changed += OnChanged;
            Refresh();
        };
        Unloaded += (_, _) => _module.Changed -= OnChanged;
        Refresh();
    }

    private IQuickslots Quickslots => _context?.Quickslots ?? NoQuickslots.Instance;

    private void OnChanged(object? sender, EventArgs e) => Refresh();

    private void Remember()
    {
        _opened = _module.Snapshot();
        _openedCharacter = _context?.Character?.Id;
    }

    private void ShowUndo()
    {
        // Another character's settings were loaded: undo must never put the earlier ones into them.
        if (_context?.Character?.Id != _openedCharacter)
        {
            Remember();
        }
        _undo.IsEnabled = _module.Snapshot() != _opened;
    }

    private void Undo()
    {
        if (_context?.Actions.Confirm("Undo all changes",
            "Put every count and its look back as they were when you opened this window?", "Undo all changes") != true)
        {
            return;
        }
        _module.Restore(_opened);
        _look.Children.Clear();
        BuildLook(); // its controls show the restored values
        RefreshPreview();
        Refresh();
    }

    private UIElement Build()
    {
        var page = new StackPanel { Margin = new Thickness(4) };
        if (Compact)
        {
            page.MaxWidth = 760; // wider, and a row's label and control drift too far apart
        }

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var editLayout = new Button
        {
            Content = "Edit layout", VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Move and resize the counts on the game",
        };
        editLayout.Click += (_, _) => _context?.Actions.EditLayout();
        System.Windows.Controls.ToolTipService.SetShowOnDisabled(_undo, true);
        _undo.Click += (_, _) => Undo();
        DockPanel.SetDock(_undo, Dock.Right);
        header.Children.Add(_undo);
        DockPanel.SetDock(editLayout, Dock.Right);
        header.Children.Add(editLayout);
        var title = new TextBlock { Text = "Charge Tracker", Margin = new Thickness(0) };
        title.SetResourceReference(StyleProperty, "PageTitle");
        if (Compact)
        {
            title.FontSize = 16;
        }
        var heading = new StackPanel();
        heading.Children.Add(title);
        heading.Children.Add(_character);
        header.Children.Add(heading);
        page.Children.Add(header);

        var look = new Button
        {
            Content = "Icon and number",
            ToolTip = "Digit size, style and colour, and when the counts show. Used by every count.",
        };
        look.Click += (_, _) => ShowLook(_look.Visibility != Visibility.Visible); // a second click goes back

        _addSkill.SetResourceReference(StyleProperty, "Primary");
        _addSkill.ToolTip = "Pick skills on your quickslot bar";
        _addSkill.Click += OnAddSkill;
        _addBuff.ToolTip = "A buff icon at the top of the screen: add it, then box its icon in calibration";
        _addBuff.Click += (_, _) =>
        {
            if (_module.AddBuff() is { } added)
            {
                Select(added);
            }
        };
        _add.Children.Add(_addSkill);
        _add.Children.Add(_addBuff);
        var toolbar = new DockPanel { Margin = new Thickness(0, 8, 0, 10), LastChildFill = false };
        DockPanel.SetDock(look, Dock.Right);
        _box = BuildBox();
        if (Compact)
        {
            // The title's line holds the look, and the icons' card the two add buttons.
            look.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(look, Dock.Right);
            header.Children.Insert(header.Children.IndexOf(heading), look);
            header.Margin = new Thickness(0, 0, 0, 6);
        }
        else
        {
            toolbar.Children.Add(look);
            toolbar.Children.Add(_add);
            page.Children.Add(toolbar);
        }
        _skills.Children.Add(_empty);
        _skills.Children.Add(_box);
        page.Children.Add(_skills);
        BuildLook();
        page.Children.Add(_look);
        return page;
    }

    /// <summary>The preview shows the first tracked skill that has an icon, with its count or a sample one.</summary>
    private void RefreshPreview()
    {
        var model = _module.Skills.Select(s => _module.Model(s.Id)).FirstOrDefault(m => m.Icon is not null);
        _preview.Icon = model?.Icon;
        _preview.Count = model?.Count ?? 3;
        _preview.DigitSizePercent = _module.DigitSizePercent;
        _preview.DigitStyleId = _module.DigitStyleId;
        _preview.DigitColorHex = _module.DigitColorHex;
    }

    private void ShowLook(bool look)
    {
        RefreshPreview();
        _look.Visibility = look ? Visibility.Visible : Visibility.Collapsed;
        _skills.Visibility = _add.Visibility = look ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The section with the look of all the counts.</summary>
    private void BuildLook()
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var back = new Button { Content = "Back to skills" };
        back.Click += (_, _) => ShowLook(false);
        DockPanel.SetDock(back, Dock.Right);
        header.Children.Add(back);
        header.Children.Add(new TextBlock
        {
            Text = "Icon and number", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
        });
        _look.Children.Add(header);

        var body = new StackPanel();
        body.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x46, 0x55)), CornerRadius = new CornerRadius(8), Height = 120,
            Margin = new Thickness(0, 0, 0, 10),
            Child = new Viewbox
            {
                Width = PreviewSize, Height = PreviewSize, Child = new ChargeWidget { DataContext = _preview },
            },
        });
        var reset = new Button { Content = "Reset", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Back to the default digit size" };
        var size = new NumberBox
        {
            Minimum = ChargeSharedSettings.MinDigitSizePercent, Maximum = ChargeSharedSettings.MaxDigitSizePercent,
            SmallChange = 1, Unit = "%", Label = "Digit size", Value = _module.DigitSizePercent,
        };
        System.Windows.Automation.AutomationProperties.SetName(size, "Digit size");
        size.ValueChanged += (_, _) =>
        {
            if ((int)size.Value != _module.DigitSizePercent)
            {
                _module.DigitSizePercent = (int)size.Value;
            }
            _preview.DigitSizePercent = (int)size.Value;
        };
        reset.Click += (_, _) => size.Value = ChargeSharedSettings.DefaultDigitSizePercent;
        var sizeRow = new StackPanel { Orientation = Orientation.Horizontal };
        sizeRow.Children.Add(new TextBlock { Text = "Digit size", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        sizeRow.Children.Add(size);
        sizeRow.Children.Add(reset);
        body.Children.Add(sizeRow);

        var digitsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        AddChoice(digitsRow, "Digit style", DigitStyle.All, _module.DigitStyleId, id => _module.DigitStyleId = _preview.DigitStyleId = id);
        body.Children.Add(digitsRow);
        if (_context?.Alerts?.CreateColorOptions(_module, _module, [.. DigitColor.Presets.Select(c => c.Hex)]) is UIElement colors)
        {
            body.Children.Add(new ContentControl { Content = colors, Focusable = false, Margin = new Thickness(0, 10, 0, 0) });
        }


        var card = new Border { Child = body };
        card.SetResourceReference(StyleProperty, "Card");
        _look.Children.Add(card);
    }

    private static void AddChoice(Panel row, string label, System.Collections.IEnumerable items, string selected, Action<string> choose)
    {
        row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        var box = new ComboBox
        {
            Width = 120, Margin = new Thickness(0, 0, 16, 0), ItemsSource = items,
            DisplayMemberPath = "Name", SelectedValuePath = "Id", SelectedValue = selected,
        };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedValue is string id)
            {
                choose(id);
            }
        };
        row.Children.Add(box);
    }

    private bool Compact => _context?.Actions.CompactLayout == true;

    /// <summary>
    /// The list and the selected skill's settings: side by side, or in the Compact style the icons in a card across the
    /// top and the settings' card below, as the Skill Notifier's page.
    /// </summary>
    private UIElement BuildBox()
    {
        var detail = new Border { Child = _detail, VerticalAlignment = VerticalAlignment.Top };
        detail.SetResourceReference(StyleProperty, "Card");
        if (Compact)
        {
            _list.Orientation = Orientation.Horizontal;
            DockPanel.SetDock(_add, Dock.Right);
            var bar = new Border { Child = new DockPanel { Children = { _add, _list } } };
            bar.SetResourceReference(StyleProperty, "Card");
            bar.Margin = new Thickness(0, 0, 0, 8);
            bar.Padding = new Thickness(8, 4, 8, 4);
            _editor = detail;
            return new StackPanel { Children = { bar, detail } };
        }
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var column = new Border { Child = _list, Margin = new Thickness(0, 0, 12, 0) };
        Grid.SetColumn(detail, 1);
        grid.Children.Add(column);
        grid.Children.Add(detail);
        return grid;
    }

    private void Select(ChargeSkill skill)
    {
        _selected = skill;
        Refresh();
    }

    private void Refresh()
    {
        ShowUndo();
        _character.Text = _context?.Character is { } character ? $"Charges of {character.Name}" : "";
        _character.Visibility = _character.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _addSkill.IsEnabled = _addBuff.IsEnabled = _module.Skills.Count < ChargeTrackerModule.MaxSkills;
        if (_selected is null || !_module.Skills.Contains(_selected))
        {
            _selected = _module.Skills.FirstOrDefault();
        }
        _list.Children.Clear();
        _detail.Children.Clear();
        // In the Compact style the icons' card holds the add buttons, so only the settings below it go.
        (_editor ?? _box).Visibility = _selected is null ? Visibility.Collapsed : Visibility.Visible;
        _empty.Visibility = _selected is null ? Visibility.Visible : Visibility.Collapsed;
        foreach (var skill in _module.Skills)
        {
            _list.Children.Add(Row(skill));
        }
        if (_selected is not null)
        {
            _detail.Children.Add(Detail(_selected));
        }
    }

    private bool Missing(ChargeSkill skill) => skill.IsBuff && _context?.TemplateImages.Get(skill.Id) is null;

    private string Source(ChargeSkill skill) =>
        !skill.IsBuff ? skill.Slot is { } slot ? $"Quickslot, row {slot.Row + 1}, slot {slot.Column + 1}" : "No slot"
        : Missing(skill) ? "Buff: its icon isn't boxed yet, so it can't be seen" : "Buff icon";

    /// <summary>The skill's icon and count at <paramref name="size"/>, also while the game one waits for a boss fight.</summary>
    private FrameworkElement Picture(ChargeSkill skill, double size) => new Viewbox
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Child = new ChargeWidget { DataContext = _module.Model(skill.Id), Visibility = Visibility.Visible },
    };

    /// <summary>One skill in the list: just its icon in the Compact style, else with its name and where it is.</summary>
    private Button Row(ChargeSkill skill)
    {
        var picture = Picture(skill, Compact ? 30 : 26);
        var row = new Button { Margin = new Thickness(0, 2, 0, 2), ToolTip = skill.Name, Opacity = skill.Enabled ? 1 : 0.55 };
        row.SetResourceReference(StyleProperty, "Plain");
        row.SetResourceReference(ForegroundProperty, "Theme.Text");
        row.SetResourceReference(BackgroundProperty, Compact ? "Theme.Bg" : "Theme.Card");
        row.SetResourceReference(BorderBrushProperty, skill == _selected ? "Theme.Accent" : "Theme.Line");
        row.BorderThickness = new Thickness(skill == _selected ? 2 : 1);
        System.Windows.Automation.AutomationProperties.SetName(row, skill.Name);
        row.Click += (_, _) => Select(skill);
        if (Compact)
        {
            row.Width = row.Height = 36;
            row.Margin = new Thickness(0, 0, 4, 0);
            row.Padding = new Thickness(0);
            row.Content = picture;
            return row;
        }

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0) };
        text.Children.Add(new TextBlock { Text = skill.Name, TextTrimming = TextTrimming.CharacterEllipsis });
        var status = new TextBlock
        {
            Text = !skill.IsBuff ? "Quickslot" : Missing(skill) ? "Icon not boxed" : "Buff", FontSize = 11,
        };
        status.SetResourceReference(TextBlock.ForegroundProperty, Missing(skill) ? "Theme.Warn" : "Theme.Muted");
        text.Children.Add(status);
        DockPanel.SetDock(picture, Dock.Left);
        var content = new DockPanel();
        content.Children.Add(picture);
        content.Children.Add(text);
        row.Content = content;
        row.Padding = new Thickness(7, 5, 7, 5);
        row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        return row;
    }

    /// <summary>The selected skill's settings.</summary>
    private UIElement Detail(ChargeSkill skill)
    {
        var header = new DockPanel();
        var picture = Picture(skill, ChargeWidget.IconSize);
        picture.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(picture, Dock.Left);
        header.Children.Add(picture);
        var on = new CheckBox { Content = "On", IsChecked = skill.Enabled, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Show this count" };
        on.SetResourceReference(StyleProperty, "Switch");
        on.Click += (_, _) => _module.SetEnabled(skill, on.IsChecked == true);
        DockPanel.SetDock(on, Dock.Right);
        header.Children.Add(on);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBox { Text = skill.Name, MaxLength = 30, Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        name.LostFocus += (_, _) => _module.Rename(skill, name.Text);
        name.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                _module.Rename(skill, name.Text);
            }
        };
        text.Children.Add(name);
        var source = Muted(Source(skill));
        if (Missing(skill))
        {
            source.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        }
        text.Children.Add(source);
        header.Children.Add(text);

        var boss = new CheckBox
        {
            Content = "Only in boss fights", IsChecked = skill.BossFightsOnly, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 14, 0, 0),
        };
        boss.SetResourceReference(StyleProperty, "Switch");
        boss.Click += (_, _) => _module.SetBossFightsOnly(skill, boss.IsChecked == true);

        var change = Action(skill.IsBuff ? "Box its icon" : "Change slot");
        change.Click += async (_, _) =>
        {
            if (skill.IsBuff)
            {
                _context?.Actions.Calibrate(skill.Id, redraw: !Missing(skill));
            }
            else
            {
                await PickSlot(skill);
            }
        };
        var clean = Action("Box a cleaner icon");
        clean.ToolTip = "An icon without the key label or number, e.g. from the skill menu";
        clean.Click += (_, _) => _context?.Actions.Calibrate(
            skill.CleanIconId, redraw: _context.TemplateImages.Get(skill.CleanIconId) is not null);
        var delete = Action("Delete");
        delete.SetResourceReference(StyleProperty, "DangerButton");
        delete.Click += (_, _) =>
        {
            if (_context?.Actions.Confirm("Delete", $"Stop tracking \"{skill.Name}\"?", "Delete") == true)
            {
                _module.Remove(skill);
            }
        };
        var others = new WrapPanel();
        others.Children.Add(change);
        others.Children.Add(clean);
        delete.Margin = new Thickness(0, 12, 0, 0);
        var buttons = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
        DockPanel.SetDock(delete, Dock.Right);
        delete.VerticalAlignment = VerticalAlignment.Bottom;
        buttons.Children.Add(delete);
        buttons.Children.Add(others);

        var top = new StackPanel();
        top.Children.Add(header);
        top.Children.Add(boss);
        top.Children.Add(Alerts(skill));
        var detail = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        detail.Children.Add(top);
        detail.Children.Add(buttons);
        return detail;

        static Button Action(string label) => new() { Content = label, Margin = new Thickness(0, 12, 8, 0) };
    }

    /// <summary>The number that sets things off, then what goes off: banner and sound on one tab, an icon glow on the other.</summary>
    private UIElement Alerts(ChargeSkill skill)
    {
        var alert = skill.Alert;
        var page = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };

        var when = new WrapPanel();
        when.Children.Add(Label("Alert when the count reaches"));
        when.Children.Add(Number(alert.At, n => alert.At = n));
        page.Children.Add(when);

        var build = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var on = Box("Build up", alert.BuildUp, "The glow starts faint and grows stronger as the count gets closer");
        on.Margin = new Thickness(0, 0, 12, 0);
        build.Children.Add(on);
        var range = new StackPanel { Orientation = Orientation.Horizontal, IsEnabled = alert.BuildUp };
        range.Children.Add(Label("from"));
        range.Children.Add(Number(alert.From, n => alert.From = n));
        range.Children.Add(Label("  to full strength at"));
        range.Children.Add(Number(alert.Peak ?? alert.At, n => alert.Peak = n == alert.At ? null : n));
        build.Children.Add(range);

        var opacity = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        opacity.Children.Add(Label("Glow opacity (%)"));
        var start = new StackPanel { Orientation = Orientation.Horizontal, IsEnabled = alert.BuildUp };
        start.Children.Add(Label("from"));
        start.Children.Add(Number(alert.FromPercent, n => alert.FromPercent = n));
        opacity.Children.Add(start);
        opacity.Children.Add(Label("  to"));
        opacity.Children.Add(Number(alert.ToPercent, n => alert.ToPercent = n));
        on.Click += (_, _) => start.IsEnabled = range.IsEnabled = alert.BuildUp = on.IsChecked == true;

        var alertsBox = TabBox("Banner and sound, both on or both off");
        var glowBox = TabBox("Glow an icon while the count is in range");
        var banner = LineBox(alert.Banner, "Show a banner when the number is reached", "Banner");
        var sound = LineBox(alert.Sound, "Play a sound when the number is reached", "Sound");
        var soundOptions = Host(_context?.Alerts?.CreateSoundOptions(alert, "Alert"), true);
        void Show()
        {
            banner.IsChecked = alert.Banner;
            sound.IsChecked = soundOptions.IsEnabled = alert.Sound;
            alertsBox.IsChecked = alert.Banner || alert.Sound;
            glowBox.IsChecked = alert.Glow;
        }
        Show();
        banner.Click += (_, _) =>
        {
            alert.Banner = banner.IsChecked == true;
            Show();
        };
        sound.Click += (_, _) =>
        {
            alert.Sound = sound.IsChecked == true;
            Show();
        };
        alertsBox.Click += (_, _) =>
        {
            alert.Banner = alert.Sound = alertsBox.IsChecked == true;
            Show();
        };
        glowBox.Click += (_, _) => alert.Glow = glowBox.IsChecked == true;

        var defaults = new Button
        {
            Name = "BannerDefaultsButton", Content = "Banner defaults", HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Open the Banners page (under App): how banners look and behave",
        };
        defaults.Click += (_, _) => _context?.Actions.OpenSettingsPage(AppPages.Banners);
        var alerts = Compact
            ? new StackPanel { Children = { Head(banner, "Banner", defaults), Head(sound, "Sound", null), soundOptions } }
            : new StackPanel { Children = { Line(banner, "Banner", defaults), Line(sound, "Sound", null), soundOptions } };

        var glow = new StackPanel();
        var where = Choice(
            [("Tracker icon", (true, false)), (skill.IsBuff ? "Buff icon" : "Quickslot icon", (false, true)), ("Both", (true, true))],
            (alert.GlowTracker, alert.GlowGame), v => (alert.GlowTracker, alert.GlowGame) = v);
        var styles = GlowStyles.All.Where(s => !HiddenEffects.IsHidden(s.Style) || s.Style == alert.GlowStyle)
            .Select(s => (s.Label, (GlowStyle?)s.Style));
        var style = Choice([("Default", null), .. styles], alert.GlowStyle, v => alert.GlowStyle = v);
        var colors = _context?.Alerts?.CreateColorOptions(alert, _module) as UIElement;
        var preview = _context?.Alerts?.CreateGlowPreview(alert) as UIElement;
        if (Compact)
        {
            // Appearance on the left, when and how strongly on the right, with the preview centred under them.
            var look = new StackPanel
            {
                Children = { new SettingHeading("Appearance"), new SettingRow("Where", where), new SettingRow("Style", style) },
            };
            if (colors is not null)
            {
                look.Children.Add(Host(colors, true));
            }
            var timing = new StackPanel { Children = { new SettingHeading("Timing and trigger") } };
            build.Margin = opacity.Margin = new Thickness(0, 6, 0, 0);
            timing.Children.Add(build);
            timing.Children.Add(opacity);
            if (preview is not null)
            {
                timing.Children.Add(new Viewbox { Child = preview, Width = 180, Height = 135, Margin = new Thickness(0, 8, 0, 0) });
            }
            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(timing, 2);
            columns.Children.Add(look);
            columns.Children.Add(timing);
            glow.Children.Add(columns);
        }
        else
        {
            glow.Children.Add(build);
            glow.Children.Add(opacity);
            glow.Children.Add(Row("Where", where));
            glow.Children.Add(Row("Style", style));
            // The preview sits beside the colours, as on the other Glow tabs.
            if (preview is not null)
            {
                var beside = new PreviewBeside();
                beside.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Top, Children = { Host(colors, true) } });
                beside.Children.Add(preview);
                glow.Children.Add(beside);
            }
            else if (colors is not null)
            {
                glow.Children.Add(Host(colors, true));
            }
        }

        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        var pages = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (name, content, box) in new (string, UIElement, CheckBox)[] { ("Alerts", alerts, alertsBox), ("Glow", glow, glowBox) })
        {
            var tab = new RadioButton { Content = name, GroupName = "charge-tab", IsChecked = name == _tab };
            tab.SetResourceReference(StyleProperty, "MainTab");
            TabSwitch.SetBox(tab, box);
            box.Margin = new Thickness(0, 0, 3, 0);
            content.Visibility = name == _tab ? Visibility.Visible : Visibility.Collapsed;
            tab.Checked += (_, _) =>
            {
                _tab = name;
                foreach (UIElement other in pages.Children)
                {
                    other.Visibility = other == content ? Visibility.Visible : Visibility.Collapsed;
                }
            };
            tabs.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 22, 0), Children = { box, tab } });
            pages.Children.Add(content);
        }
        var rail = new Border { Child = tabs, BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 12, 0, 0) };
        rail.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        page.Children.Add(rail);
        page.Children.Add(pages);

        var test = new Button { Content = "Test", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0), ToolTip = "Shows what is switched on, at full strength" };
        test.Click += (_, _) => _module.Test(skill);
        page.Children.Add(test);
        return page;

        static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };

        static TextBox Number(int value, Action<int> set)
        {
            var box = new TextBox { Text = $"{value}", Width = 48, MaxLength = 3, TextAlignment = TextAlignment.Center };
            void Take()
            {
                if (int.TryParse(box.Text, out var n) && n >= 0)
                {
                    set(n);
                }
                else
                {
                    box.Text = $"{value}";
                }
            }
            box.LostFocus += (_, _) => Take();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    Take();
                }
            };
            return box;
        }

        static CheckBox Box(string text, bool value, string tip)
        {
            var box = new CheckBox { Content = text, IsChecked = value, ToolTip = tip, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            box.SetResourceReference(StyleProperty, "Switch");
            return box;
        }

        static CheckBox TabBox(string tip)
        {
            var box = new CheckBox { ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            box.SetResourceReference(StyleProperty, "FillBox");
            return box;
        }

        static CheckBox LineBox(bool value, string tip, string name)
        {
            var box = TabBox(tip);
            box.IsChecked = value;
            box.Margin = new Thickness(0, 0, 3, 0);
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            return box;
        }

        // One line of the Alerts tab: its own box and name, then what goes with it.
        static DockPanel Line(CheckBox box, string text, UIElement? rest)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, rest is null ? 4 : 10) };
            line.Children.Add(box);
            line.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            line.Children.Add(rest ?? new Control { Focusable = false });
            return line;
        }

        // The Compact style's heading of a part: its box, then its name, and what goes with it at the right.
        static DockPanel Head(CheckBox box, string text, FrameworkElement? rest)
        {
            box.Margin = new Thickness(0, 0, 6, 0);
            var line = new DockPanel { Margin = new Thickness(0, 4, 0, 4), Children = { box } };
            if (rest is not null)
            {
                DockPanel.SetDock(rest, Dock.Right);
                line.Children.Add(rest);
            }
            line.Children.Add(new SettingHeading(text) { BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
            return line;
        }

        static ContentControl Host(object? content, bool visible) => new()
        {
            Content = content, Focusable = false, Margin = new Thickness(0, 4, 0, 6),
            Visibility = visible && content is not null ? Visibility.Visible : Visibility.Collapsed,
        };

        static StackPanel Row(string label, UIElement control)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(control);
            return row;
        }

        static ComboBox Choice<T>(IEnumerable<(string Name, T Value)> items, T selected, Action<T> set)
        {
            var box = new ComboBox { Width = 180 };
            foreach (var (name, value) in items)
            {
                var item = new ComboBoxItem { Content = name, Tag = value };
                box.Items.Add(item);
                if (EqualityComparer<T>.Default.Equals(value, selected))
                {
                    box.SelectedItem = item;
                }
            }
            box.SelectionChanged += (_, _) =>
            {
                if (box.SelectedItem is ComboBoxItem item)
                {
                    set((T)item.Tag!);
                }
            };
            return box;
        }
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return block;
    }

    private HashSet<QuickslotSlot> Taken() => [.. _module.Skills.Where(s => s.Slot is not null).Select(s => s.Slot!.Value)];

    private async void OnAddSkill(object sender, RoutedEventArgs e)
    {
        if (!Quickslots.IsSetUp)
        {
            Quickslots.ShowSetup(); // the grid has to be known first
            return;
        }
        var picked = await Quickslots.PickSlotsAsync(new SlotPickRequest(
            "Pick the skills to track", "Click each skill that shows a number in its bottom-right corner.",
            Taken(), Current: null, Multiple: true, Room: ChargeTrackerModule.MaxSkills - _module.Skills.Count));
        foreach (var slot in picked)
        {
            _selected = _module.AddQuickslotSkill(slot.Slot, slot.Picture) ?? _selected;
        }
        Refresh();
    }

    private async Task PickSlot(ChargeSkill skill)
    {
        if (!Quickslots.IsSetUp)
        {
            Quickslots.ShowSetup();
            return;
        }
        var taken = Taken();
        if (skill.Slot is { } own)
        {
            taken.Remove(own);
        }
        if (await Quickslots.PickSlotsAsync(new SlotPickRequest(
            $"Pick the slot of \"{skill.Name}\"", "Click the skill's slot.", taken, skill.Slot, Multiple: false, Room: 1))
            is [var picked, ..])
        {
            _module.SetSlot(skill, picked.Slot, picked.Picture);
        }
    }
}
