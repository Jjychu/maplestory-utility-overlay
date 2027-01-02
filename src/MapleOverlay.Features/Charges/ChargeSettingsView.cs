using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Charges;

/// <summary>
/// The Charge Tracker page, laid out as the Summon Notifier's: the tracked skills on the left (a slim column of icons and the selected one's settings on the right. The look of the counts is on
/// a page of its own behind a button under the title, as Skill Notifier's Defaults is, so a long list can't push it away.
/// </summary>
public sealed class ChargeSettingsView : UserControl, ISectionedSettingsView
{
    private const double PreviewSize = 80;

    /// <summary>The icon in the editor's header, the size of the Skill and Summon Notifiers'.</summary>
    private const double EditorIconSize = 40;

    private readonly ChargeTrackerModule _module;
    private readonly IModuleContext? _context;

    private readonly StackPanel _list = new();
    private readonly Grid _detail = new();
    private UIElement _box = new Border();
    private UIElement? _editor; // the settings card, under the icons
    private ChargeSkill? _selected;
    private string _tab = "Alerts";
    private readonly TextBlock _character = Muted("");
    private readonly TextBlock _empty = Muted(
        "Nothing tracked yet. Add a skill or a buff to show the number in its icon's bottom-right corner, large, anywhere on your screen.");
    private readonly Button _addSkill = new() { Content = "+ Quickslot Skill", Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _addBuff = new() { Content = "+ Buff" };
    private readonly StackPanel _add = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _skills = new();
    private readonly StackPanel _look = new() { Visibility = Visibility.Collapsed };
    private readonly ChargeWidgetModel _preview = new();
    private readonly Button _undo = new()
    {
        Content = "Undo All", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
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
        if (_context?.Actions.Confirm("Undo All Changes",
            "Put every count and its look back as they were when you opened this window?", "Undo All Changes") != true)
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
        page.MaxWidth = 760; // wider, and a row's label and control drift too far apart

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var editLayout = new Button
        {
            Content = "Edit Layout", VerticalAlignment = VerticalAlignment.Center,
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
        title.FontSize = 16;
        var heading = new StackPanel();
        heading.Children.Add(title);
        heading.Children.Add(_character);
        header.Children.Add(heading);
        page.Children.Add(header);

        var look = new Button
        {
            Content = "Icon and Number",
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
        // The title's line holds the look, and the icons' card the two add buttons.
        look.Margin = new Thickness(0, 0, 8, 0);
        look.VerticalAlignment = VerticalAlignment.Center; // as tall as Edit layout, also beside a two-line title
        DockPanel.SetDock(look, Dock.Right);
        _box = BuildBox();
        header.Children.Insert(header.Children.IndexOf(heading), look);
        header.Margin = new Thickness(0, 0, 0, 6);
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
        var back = new Button { Content = "Back to Skills" };
        back.Click += (_, _) => ShowLook(false);
        DockPanel.SetDock(back, Dock.Right);
        header.Children.Add(back);
        header.Children.Add(new TextBlock
        {
            Text = "Icon and Number", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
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
        var reset = new Button { Content = "Reset", Margin = new Thickness(0, 0, 8, 0), ToolTip = "Back to the default digit size" };
        var size = new NumberBox
        {
            Minimum = ChargeSharedSettings.MinDigitSizePercent, Maximum = ChargeSharedSettings.MaxDigitSizePercent,
            SmallChange = 1, Unit = "%", Label = "Digit Size", Value = _module.DigitSizePercent,
        };
        System.Windows.Automation.AutomationProperties.SetName(size, "Digit Size");
        size.ValueChanged += (_, _) =>
        {
            if ((int)size.Value != _module.DigitSizePercent)
            {
                _module.DigitSizePercent = (int)size.Value;
            }
            _preview.DigitSizePercent = (int)size.Value;
        };
        reset.Click += (_, _) => size.Value = ChargeSharedSettings.DefaultDigitSizePercent;
        // Rows as on the Fatal page.
        body.Children.Add(StyleRow());
        var sizeLine = new DockPanel();
        sizeLine.Children.Add(reset); // left of the slider, so the number ends where the other controls do
        sizeLine.Children.Add(new SliderBox(size));
        body.Children.Add(new SettingRow("Digit Size", sizeLine));
        sizeLine.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (_context?.Alerts?.CreateColorOptions(_module, _module, [.. DigitColor.Presets.Select(c => c.Hex)]) is UIElement colors)
        {
            body.Children.Add(new SettingRow { Control = new ContentControl { Content = colors, Focusable = false } });
        }

        var card = new Border { Child = body };
        card.SetResourceReference(StyleProperty, "Card");
        _look.Children.Add(card);
    }

    private SettingRow StyleRow()
    {
        var box = new ComboBox
        {
            Width = 120, ItemsSource = DigitStyle.All,
            DisplayMemberPath = "Name", SelectedValuePath = "Id", SelectedValue = _module.DigitStyleId,
        };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedValue is string id)
            {
                _module.DigitStyleId = _preview.DigitStyleId = id;
            }
        };
        return new SettingRow("Digit Style", box);
    }

    /// <summary>The icons in a card across the top and the picked one's settings in a card below, as the Skill Notifier's page.</summary>
    private UIElement BuildBox()
    {
        var detail = new Border { Child = _detail };
        detail.SetResourceReference(StyleProperty, "Card");
        _list.Orientation = Orientation.Horizontal;
        _add.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_add, Dock.Right);
        var bar = new Border { Child = new DockPanel { Children = { _add, _list } } };
        bar.SetResourceReference(StyleProperty, "Card");
        bar.Margin = new Thickness(0, 0, 0, 8);
        bar.Padding = new Thickness(8, 4, 8, 4);
        _editor = detail;
        return new StackPanel { Children = { bar, detail } };
    }

    /// <summary>Opens the tracked skill or buff with this id.</summary>
    public void ShowSection(string section)
    {
        if (_module.Skills.FirstOrDefault(s => s.Id == section) is { } skill)
        {
            Select(skill);
        }
    }

    /// <summary>The one whose settings show, for tests.</summary>
    internal ChargeSkill? Selected => _selected;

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
        // The icons' card holds the add buttons, so only the settings below it go.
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
        !skill.IsBuff ? skill.Slot is { } slot ? $"Row {slot.Row + 1} \u2022 Slot {slot.Column + 1}" : "No slot"
        : Missing(skill) ? "Buff: its icon isn't boxed yet, so it can't be seen" : "Buff icon";

    /// <summary>The skill's icon and count at <paramref name="size"/>, also while the game one waits for a boss fight.</summary>
    private FrameworkElement Picture(ChargeSkill skill, double size) => new Viewbox
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Child = new ChargeWidget { DataContext = _module.Model(skill.Id), Visibility = Visibility.Visible },
    };

    /// <summary>One skill in the list: its icon.</summary>
    private Button Row(ChargeSkill skill)
    {
        var row = new Button
        {
            Width = 36, Height = 36, Padding = new Thickness(0), Margin = new Thickness(0, 2, 4, 2),
            ToolTip = skill.Name, Opacity = skill.Enabled ? 1 : 0.55, Content = Picture(skill, 30),
        };
        row.SetResourceReference(StyleProperty, "Plain");
        row.SetResourceReference(ForegroundProperty, "Theme.Text");
        row.SetResourceReference(BackgroundProperty, "Theme.Bg");
        row.SetResourceReference(BorderBrushProperty, skill == _selected ? "Theme.Accent" : "Theme.Line");
        row.BorderThickness = new Thickness(skill == _selected ? 2 : 1);
        System.Windows.Automation.AutomationProperties.SetName(row, skill.Name);
        row.Click += (_, _) => Select(skill);
        return row;
    }

    /// <summary>The selected skill's settings.</summary>
    private UIElement Detail(ChargeSkill skill)
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var picture = Picture(skill, EditorIconSize);
        picture.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(picture, Dock.Left);
        header.Children.Add(picture);
        var on = new CheckBox { IsChecked = skill.Enabled, ToolTip = "Show this count" };
        System.Windows.Automation.AutomationProperties.SetName(on, "On"); // the switch has no words beside it, as on the other pages
        on.SetResourceReference(StyleProperty, "Switch");
        on.Click += (_, _) => _module.SetEnabled(skill, on.IsChecked == true);
        on.VerticalAlignment = VerticalAlignment.Center;
        var test = new Button { Content = "Test", ToolTip = "Shows what is switched on, at full strength", Margin = new Thickness(0, 0, 10, 0) };
        test.Click += async (_, _) => await _module.Test(skill);
        var corner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { test, on } };
        DockPanel.SetDock(corner, Dock.Right);
        header.Children.Add(corner);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(NameLine(skill));
        var source = Muted(Source(skill));
        source.Margin = default;
        source.VerticalAlignment = VerticalAlignment.Center;
        if (Missing(skill))
        {
            source.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        }
        var sourceLine = new WrapPanel { Children = { source } };
        if (!skill.IsBuff)
        {
            sourceLine.Children.Add(SwapButton(skill));
        }
        text.Children.Add(sourceLine);
        header.Children.Add(text);

        var clean = Action("Box a Cleaner Icon");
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
        if (skill.IsBuff)
        {
            var box = Action("Box Its Icon");
            box.Click += (_, _) => _context?.Actions.Calibrate(skill.Id, redraw: !Missing(skill));
            others.Children.Add(box);
        }
        others.Children.Add(clean);
        delete.Margin = new Thickness(0, 12, 0, 0);
        var buttons = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
        DockPanel.SetDock(delete, Dock.Right);
        delete.VerticalAlignment = VerticalAlignment.Bottom;
        buttons.Children.Add(delete);
        buttons.Children.Add(others);

        var rows = new StackPanel();
        rows.Children.Add(header);
        var alerts = Alerts(skill, out var rail, out var glow);
        rows.Children.Add(alerts);
        var top = new Grid { Children = { rows } };
        if (_context?.Alerts?.CreateGlowPreview(skill.Alert) is UIElement preview)
        {
            // In the header's space, while the Glow tab is open.
            var shown = new Grid { Children = { preview } };
            shown.SetBinding(VisibilityProperty, new Binding(nameof(IsVisible)) { Source = glow, Converter = new BooleanToVisibilityConverter() });
            top.Children.Add(new HeaderPreview { Header = header, Rail = rail, Children = { shown } });
        }
        var detail = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        detail.Children.Add(top);
        detail.Children.Add(buttons);
        return detail;

        static Button Action(string label) => new() { Content = label, Margin = new Thickness(0, 12, 8, 0) };
    }

    /// <summary>On the tabs' line, outside both, as it holds the count itself back and not only its alerts.</summary>
    private SettingRow BossRow(ChargeSkill skill)
    {
        var boss = new CheckBox { IsChecked = skill.BossFightsOnly };
        boss.SetResourceReference(StyleProperty, "Switch");
        System.Windows.Automation.AutomationProperties.SetName(boss, "Only in Boss Fights");
        boss.Click += (_, _) => _module.SetBossFightsOnly(skill, boss.IsChecked == true);
        return new SettingRow("Only in Boss Fights", boss)
        {
            BorderThickness = new Thickness(0),
            ToolTip = "Outside boss fights the count is hidden and its alerts don't go off. What counts as a boss fight: App > Boss Fights.",
        };
    }

    /// <summary>The small button after the slot: picks another one.</summary>
    private Button SwapButton(ChargeSkill skill)
    {
        var swap = new Button
        {
            Content = new SwapIcon(), ToolTip = "Change slot", Height = 17, MinHeight = 0, Padding = new Thickness(5, 0, 5, 0),
            Margin = new Thickness(5, -1, 0, -1), VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        swap.SetResourceReference(StyleProperty, "Plain");
        System.Windows.Automation.AutomationProperties.SetName(swap, "Change Slot");
        swap.Click += async (_, _) => await PickSlot(skill);
        return swap;
    }

    /// <summary>The name with a pencil beside it; the pencil opens the name for editing, as on the other pages.</summary>
    private StackPanel NameLine(ChargeSkill skill)
    {
        var title = new TextBlock
        {
            Text = skill.Name, FontWeight = FontWeights.SemiBold, MaxWidth = 220,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        var name = new TextBox { Text = skill.Name, MaxLength = 30, Width = 220, Visibility = Visibility.Collapsed };
        var pencil = new Button { Content = "✎", ToolTip = "Rename", Margin = new Thickness(6, 0, 0, 0) };
        pencil.SetResourceReference(StyleProperty, "Plain");
        System.Windows.Automation.AutomationProperties.SetName(pencil, "Rename");
        void End()
        {
            _module.Rename(skill, name.Text);
            title.Text = name.Text = skill.Name;
            title.Visibility = Visibility.Visible;
            name.Visibility = Visibility.Collapsed;
        }
        pencil.Click += (_, _) =>
        {
            title.Visibility = Visibility.Collapsed;
            name.Visibility = Visibility.Visible;
            name.Focus();
            name.SelectAll();
        };
        name.LostKeyboardFocus += (_, _) => End();
        name.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                End();
                e.Handled = true;
            }
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { title, name, pencil } };
    }

    /// <summary>The number that sets things off, then what goes off: banner and sound on one tab, an icon glow on the other.</summary>
    private UIElement Alerts(ChargeSkill skill, out FrameworkElement tabRail, out FrameworkElement glowTab)
    {
        var alert = skill.Alert;
        var page = new StackPanel();

        var on = new CheckBox { IsChecked = alert.BuildUp, ToolTip = "The glow starts faint and grows stronger as the count gets closer" };
        on.SetResourceReference(StyleProperty, "Switch");
        System.Windows.Automation.AutomationProperties.SetName(on, "Build Up");
        var from = new SettingRow("From Count", Number(alert.From, n => alert.From = n)) { IsEnabled = alert.BuildUp };
        var peak = new SettingRow("Full Strength At", Number(alert.Peak ?? alert.At, n => alert.Peak = n == alert.At ? null : n)) { IsEnabled = alert.BuildUp };
        var first = Opacity("Opacity at First", alert.FromPercent, n => alert.FromPercent = n);
        first.IsEnabled = alert.BuildUp;
        var last = Opacity("Opacity at Full", alert.ToPercent, n => alert.ToPercent = n);
        on.Click += (_, _) => from.IsEnabled = peak.IsEnabled = first.IsEnabled = alert.BuildUp = on.IsChecked == true;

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
            Name = "BannerDefaultsButton", Content = "Banner Defaults", HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Open the Banners page (under App): how banners look and behave",
        };
        defaults.Click += (_, _) => _context?.Actions.OpenSettingsPage(AppPages.Banners);
        var ticksDown = new CheckBox { IsChecked = skill.TicksDown };
        ticksDown.SetResourceReference(StyleProperty, "Switch");
        System.Windows.Automation.AutomationProperties.SetName(ticksDown, "Each Use Takes 1 Off");
        ticksDown.Click += (_, _) => _module.SetTicksDown(skill, ticksDown.IsChecked == true);
        var alerts = new StackPanel
        {
            Children =
            {
                new SettingRow("Alert When the Count Reaches", Number(alert.At, n => alert.At = n)) { BorderThickness = new Thickness(0) },
                Head(banner, "Banner", defaults), Head(sound, "Sound", null), soundOptions,
                new SettingHeading("Damage Graph"),
                new SettingRow("Each Use Takes 1 Off", ticksDown) { BorderThickness = new Thickness(0), ToolTip = "Each time the count goes down by 1 is logged as a use. Without this, the skill is not in the Damage Graph." },
            },
        };

        var glow = new StackPanel();
        var where = Choice(
            [("Tracker Icon", (true, false)), (skill.IsBuff ? "Buff Icon" : "Quickslot Icon", (false, true)), ("Both", (true, true))],
            (alert.GlowTracker, alert.GlowGame), v => (alert.GlowTracker, alert.GlowGame) = v);
        var styles = GlowStyles.All.Where(s => !HiddenEffects.IsHidden(s.Style) || s.Style == alert.GlowStyle)
            .Select(s => (s.Label, (GlowStyle?)s.Style));
        var animation = new SettingRow("Animation", Choice([("Loop", false), ("Play Once", true)], alert.GlowPlayOnce, v => alert.GlowPlayOnce = v))
        {
            ToolTip = "Loop starts the animation over and over. Play Once runs it once, then holds how it ends, mostly the glow round the edge.",
        };
        void ShowAnimation() => animation.Visibility = GlowStyles.CanPlayOnce(alert.GlowStyle) ? Visibility.Visible : Visibility.Collapsed;
        ShowAnimation();
        var style = Choice([("Default", null), .. styles], alert.GlowStyle, v =>
        {
            alert.GlowStyle = v;
            ShowAnimation();
        });
        var speed = new NumberBox
        {
            Minimum = AlertSettings.MinGlowSpeedPercent, Maximum = AlertSettings.MaxGlowSpeedPercent, SmallChange = 1, Unit = "%",
            Label = "Speed", Value = alert.GlowSpeed ?? _context?.Alerts?.GlowDefaults.SpeedPercent ?? AlertSettings.DefaultGlowSpeedPercent,
        };
        System.Windows.Automation.AutomationProperties.SetName(speed, "Speed");
        speed.ValueChanged += (_, _) => alert.GlowSpeed = (int)Math.Round(speed.Value);
        var colors = _context?.Alerts?.CreateColorOptions(alert, _module, icon: _module.Model(skill.Id)) as UIElement;
        // Appearance on the left, when and how strongly on the right.
        var look = new StackPanel
        {
            Children = { new SettingHeading("Appearance"), new SettingRow("Where", where), new SettingRow("Style", style),
                new SettingRow("Speed", new SliderBox(speed)) { ToolTip = "How fast the moving glow styles go. The soft glow does not move." },
                animation,
            },
        };
        if (colors is not null)
        {
            look.Children.Add(new SettingRow { Control = Host(colors, true) });
        }
        var timing = new StackPanel { Children = { new SettingHeading("Timing and Trigger") } };
        timing.Children.Add(new SettingRow("Build Up", on));
        foreach (var row in new[] { from, peak, first, last })
        {
            timing.Children.Add(row);
        }
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(timing, 2);
        columns.Children.Add(look);
        columns.Children.Add(timing);
        glow.Children.Add(columns);

        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        // The tabs share one cell and the closed one is hidden, not collapsed: the page is as tall as the taller one
        // whichever is open, so it doesn't jump between them.
        var pages = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (name, content, box) in new (string, UIElement, CheckBox)[] { ("Alerts", alerts, alertsBox), ("Glow", glow, glowBox) })
        {
            var tab = new RadioButton { Content = name, GroupName = "charge-tab", IsChecked = name == _tab };
            tab.SetResourceReference(StyleProperty, "MainTab");
            TabSwitch.SetBox(tab, box);
            box.Margin = new Thickness(0, 0, 3, 0);
            content.Visibility = name == _tab ? Visibility.Visible : Visibility.Hidden;
            tab.Checked += (_, _) =>
            {
                _tab = name;
                foreach (UIElement other in pages.Children)
                {
                    other.Visibility = other == content ? Visibility.Visible : Visibility.Hidden;
                }
            };
            tabs.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 22, 0), Children = { box, tab } });
            pages.Children.Add(content);
        }
        var boss = BossRow(skill);
        boss.VerticalAlignment = VerticalAlignment.Center;
        boss.Margin = new Thickness(0, 0, 0, 3); // level with the tabs' words, which have their underline below
        DockPanel.SetDock(boss, Dock.Right);
        var line = new DockPanel { LastChildFill = false, Children = { boss, tabs } };
        var rail = new Border { Child = line, BorderThickness = new Thickness(0, 0, 0, 1) };
        rail.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        page.Children.Add(rail);
        page.Children.Add(pages);
        (tabRail, glowTab) = (rail, glow);

        return page;

        static SettingRow Opacity(string label, int value, Action<int> set)
        {
            var box = new NumberBox
            {
                Minimum = ChargeAlert.MinOpacityPercent, Maximum = ChargeAlert.MaxOpacityPercent, SmallChange = 1, Unit = "%",
                Label = label, Value = value,
            };
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            box.ValueChanged += (_, _) => set((int)Math.Round(box.Value));
            return new SettingRow(label, new SliderBox(box));
        }

        // Counts go up to 999 but most are small, so a slider would skip over the ones wanted: these are typed.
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

        // The heading of a part: its box, then its name, and what goes with it at the right.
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
            "Pick the Skills to Track", "Click each skill that shows a number in its bottom-right corner.",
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
            $"Pick the Slot of \"{skill.Name}\"", "Click the skill's slot.", taken, skill.Slot, Multiple: false, Room: 1))
            is [var picked, ..])
        {
            _module.SetSlot(skill, picked.Slot, picked.Picture);
        }
    }
}
