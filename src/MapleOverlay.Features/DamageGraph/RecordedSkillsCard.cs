using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>
/// The "Recorded skills" card of the Damage Graph page: the module's own list, a row for each skill, and under it what is
/// recorded already because another feature watches it.
/// </summary>
internal sealed class RecordedSkillsCard : Border
{
    private const double IconSize = 32;

    private readonly DamageGraphModule _module;
    private readonly IModuleContext? _context;
    private readonly StackPanel _rows = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _others = new();
    private readonly TextBlock _empty = Muted("None yet.");
    private readonly Button _add = new()
    {
        Content = "+ Add skill", VerticalAlignment = VerticalAlignment.Center, ToolTip = "Pick skills on your quickslot bar",
    };

    // A change made in a row, which shows it already: drawing the rows again would take away what is being clicked.
    private bool _ownChange;

    public RecordedSkillsCard(DamageGraphModule module, IModuleContext? context)
    {
        _module = module;
        _context = context;
        SetResourceReference(StyleProperty, "Card");
        _add.SetResourceReference(StyleProperty, "Primary");
        _add.Click += async (_, _) => await Add();
        DockPanel.SetDock(_add, Dock.Right);
        Child = new StackPanel
        {
            Children =
            {
                new DockPanel
                {
                    Children =
                    {
                        _add,
                        new TextBlock { Text = "Recorded skills", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
                Muted("Skills to record in fights without an alert. Each character has its own list. Turn on \"Has charges\" for a skill that "
                    + "shows how many uses it has left in its icon's corner, such as an ascent: each time that number goes down is a use."),
                _empty, _rows,
                new SettingHeading("Recorded already") { Margin = new Thickness(0, 10, 0, 0) },
                Muted("Skills, buffs and summons you set up in the Skill Notifier, Summon Notifier and Charge Tracker (its buffs) are "
                    + "recorded too, while that feature is on. They don't need to be added here."),
                _others,
            },
        };
        Loaded += (_, _) =>
        {
            _module.SkillsChanged -= OnSkillsChanged;
            _module.SkillsChanged += OnSkillsChanged;
            Refresh();
        };
        Unloaded += (_, _) => _module.SkillsChanged -= OnSkillsChanged;
        IsVisibleChanged += (_, _) => Refresh(); // the other features may have changed meanwhile
        Refresh();
    }

    private IQuickslots Quickslots => _context?.Quickslots ?? NoQuickslots.Instance;

    private void OnSkillsChanged(object? sender, EventArgs e)
    {
        if (!_ownChange)
        {
            Refresh();
        }
    }

    private void Change(Action change)
    {
        _ownChange = true;
        try
        {
            change();
        }
        finally
        {
            _ownChange = false;
        }
    }

    private void Refresh()
    {
        _add.IsEnabled = _module.Skills.Count < DamageGraphModule.MaxSkills;
        _empty.Visibility = _module.Skills.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _rows.Children.Clear();
        foreach (var skill in _module.Skills)
        {
            _rows.Children.Add(Row(skill));
        }
        _others.Children.Clear();
        foreach (var feature in _module.OtherFeatures.Where(f => f.IsOn))
        {
            var names = feature.Items.Where(i => i.IsOn).Select(i => i.Name).Distinct().ToList();
            if (names.Count > 0)
            {
                _others.Children.Add(new TextBlock
                {
                    Text = $"{feature.Name}: {string.Join(", ", names)}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
                });
            }
        }
    }

    private Border Row(RecordedSkill skill)
    {
        var delete = new Button { Content = "Delete", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        delete.SetResourceReference(StyleProperty, "DangerButton");
        delete.Click += (_, _) =>
        {
            if (_context?.Actions.Confirm("Delete", $"Stop recording \"{skill.Name}\"? Saved fights keep it.", "Delete") == true)
            {
                _module.RemoveSkill(skill);
                Refresh();
            }
        };
        var charges = new CheckBox
        {
            Content = "Has charges", IsChecked = skill.HasCharges, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Record a use each time the number in the icon's bottom-right corner goes down",
        };
        charges.SetResourceReference(StyleProperty, "Switch");
        charges.Click += (_, _) => Change(() => _module.SetHasCharges(skill, charges.IsChecked == true));

        var picture = Picture(skill);
        var line = new DockPanel();
        DockPanel.SetDock(picture, Dock.Left);
        DockPanel.SetDock(delete, Dock.Right);
        DockPanel.SetDock(charges, Dock.Right);
        line.Children.Add(picture);
        line.Children.Add(delete);
        line.Children.Add(charges);
        line.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { NameLine(skill), SlotLine(skill) } });
        var row = new Border { Child = line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 0, 6) };
        row.SetResourceReference(BorderBrushProperty, "Theme.Line");
        return row;
    }

    private static Border Picture(RecordedSkill skill)
    {
        var box = new Border
        {
            Width = IconSize, Height = IconSize, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        box.SetResourceReference(BackgroundProperty, "Theme.Bg");
        if (skill.Picture?.ToImage() is { } image)
        {
            var source = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Bgra.ToArray(), image.Width * 4);
            source.Freeze();
            box.Child = new Image { Source = source };
        }
        return box;
    }

    /// <summary>The name with a pencil beside it; the pencil opens the name for editing, as on the other pages.</summary>
    private DockPanel NameLine(RecordedSkill skill)
    {
        var title = new TextBlock
        {
            Text = skill.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var name = new TextBox { Text = skill.Name, MaxLength = 30, Width = 160, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(name, "Name");
        var pencil = new Button { Content = "✎", ToolTip = "Rename", Margin = new Thickness(6, 0, 0, 0) };
        pencil.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(pencil, "Rename");
        void End()
        {
            Change(() => _module.RenameSkill(skill, name.Text));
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
            if (e.Key == Key.Enter)
            {
                End();
                e.Handled = true;
            }
        };
        DockPanel.SetDock(pencil, Dock.Right);
        // As wide as the name, so the pencil sits beside it; a name too long for the row is cut off before the pencil.
        return new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { pencil, new Grid { Children = { title, name } } } };
    }

    /// <summary>Where the skill is, the button that picks another slot, and whether another feature watches that slot too.</summary>
    private WrapPanel SlotLine(RecordedSkill skill)
    {
        var where = Muted(skill.Slot is { } slot ? $"Row {slot.Row + 1} • Slot {slot.Column + 1}" : "No slot");
        where.Margin = default;
        var swap = new Button
        {
            Content = new SwapIcon(), ToolTip = "Change slot", Height = 17, MinHeight = 0, Padding = new Thickness(5, 0, 5, 0),
            Margin = new Thickness(5, -1, 5, -1), VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        swap.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(swap, "Change slot");
        swap.Click += async (_, _) => await PickSlot(skill);
        var line = new WrapPanel { Children = { where, swap } };
        if (skill.Slot is not null && _module.OtherFeatures.FirstOrDefault(f => f.IsOn && f.Items.Any(i => i.Slot == skill.Slot)) is { } also)
        {
            var note = Muted($"Also in {also.Name}, recorded once");
            note.Margin = default;
            line.Children.Add(note);
        }
        return line;
    }

    private HashSet<QuickslotSlot> Taken() => [.. _module.Skills.Where(s => s.Slot is not null).Select(s => s.Slot!.Value)];

    private async Task Add()
    {
        if (!Quickslots.IsSetUp)
        {
            Quickslots.ShowSetup(); // the grid has to be known first
            return;
        }
        var picked = await Quickslots.PickSlotsAsync(new SlotPickRequest(
            "Pick the skills to record", "Click each skill to record in fights. Nothing will alert for them.",
            Taken(), Current: null, Multiple: true, Room: DamageGraphModule.MaxSkills - _module.Skills.Count, TakenNote: "already recorded"));
        foreach (var slot in picked)
        {
            _module.AddSkill(slot.Slot, slot.Picture);
        }
        Refresh();
    }

    private async Task PickSlot(RecordedSkill skill)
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
            $"Pick the slot of \"{skill.Name}\"", "Click the skill's slot.", taken, skill.Slot, Multiple: false, Room: 1, TakenNote: "already recorded"))
            is [var picked, ..])
        {
            _module.SetSkillSlot(skill, picked.Slot, picked.Picture);
            Refresh();
        }
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return block;
    }
}
