using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>
/// "What gets recorded" on the Damage Graph page: skills, buffs and summons, and what isn't recorded, each in a list
/// that folds. The module's own can be changed here; what another feature has set up is listed with that feature's name, and
/// can be taken into the own list where it is off.
/// </summary>
internal sealed class RecordedListCard : Border
{
    // Saved in the settings as open or not: never change them. Heading is what they say.
    internal const string Skills = "Skills", Buffs = "Buffs and summons", Unused = "Unused";
    private const double IconSize = 28;

    private readonly DamageGraphModule _module;
    private readonly IModuleContext? _context;
    private readonly StackPanel _skills = new(), _buffs = new(), _unused = new(), _bursts = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly Dictionary<string, (Expander List, TextBlock Count)> _lists = [];
    private readonly Button _addSkill = Add("+ Skill", "Pick skills on your quickslot bar");
    private readonly Button _addBuff = Add("+ Buff or Summon", "Box a buff's or summon's icon");

    // A change made in a row, which shows it already: drawing the rows again would take away what is being clicked.
    private bool _ownChange;

    public RecordedListCard(DamageGraphModule module, IModuleContext? context)
    {
        _module = module;
        _context = context;
        SetResourceReference(StyleProperty, "Card");
        _addSkill.Click += async (_, _) => await AddSkills();
        _addBuff.Click += (_, _) =>
        {
            if (_module.AddBuff() is { } buff)
            {
                _context?.Actions.Calibrate(buff.Id, redraw: false);
            }
        };
        var always = Muted("Your damage, the boss's HP and its bind are always logged. What you add here is only logged, it never alerts you. What your other features watch is logged too, unless you leave it out.");
        always.Margin = new Thickness(0, 4, 0, 0);
        Child = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = "What Gets Logged", FontWeight = FontWeights.SemiBold },
                always,
                new TextBlock { Text = "Bursts/Ascent/Oz", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) },
                _bursts,
                List(Skills, _skills, _addSkill), List(Buffs, _buffs, _addBuff), List(Unused, _unused, null),
            },
        };
        Loaded += (_, _) =>
        {
            Unhook();
            _module.SkillsChanged += OnChanged;
            if (_context is not null)
            {
                _context.TemplateImages.Changed += OnChanged; // an icon was boxed
            }
            Refresh();
        };
        Unloaded += (_, _) => Unhook();
        IsVisibleChanged += (_, _) => Refresh(); // the other features may have changed meanwhile
        Refresh();
    }

    private void Unhook()
    {
        _module.SkillsChanged -= OnChanged;
        if (_context is not null)
        {
            _context.TemplateImages.Changed -= OnChanged;
        }
    }

    private static Button Add(string text, string tip)
    {
        var button = new Button { Content = text, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(StyleProperty, "Primary");
        return button;
    }

    private static string Heading(string list) => list == Buffs ? "Buffs and Summons" : list;

    // A list under its heading, with the button that adds to it at the right, there also while it is folded.
    private Grid List(string name, StackPanel rows, Button? add)
    {
        var count = Muted("");
        count.Margin = new Thickness(8, 0, 0, 0);
        rows.Margin = new Thickness(0, 6, 0, 0);
        var list = new Expander
        {
            Header = new StackPanel { Orientation = Orientation.Horizontal, MinHeight = 24, Children = { new TextBlock { Text = Heading(name), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, count } },
            Content = rows, IsExpanded = _module.IsListOpen(name), Margin = default,
        };
        count.VerticalAlignment = VerticalAlignment.Center;
        list.SetResourceReference(StyleProperty, "SubExpander");
        AutomationProperties.SetName(list, Heading(name));
        list.Expanded += (_, _) => _module.SetListOpen(name, true);
        list.Collapsed += (_, _) => _module.SetListOpen(name, false);
        _lists[name] = (list, count);
        var whole = new Grid { Margin = new Thickness(0, 12, 0, 0), Children = { list } };
        if (add is not null)
        {
            (add.HorizontalAlignment, add.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);
            add.Click += (_, _) => list.IsExpanded = true;
            whole.Children.Add(add);
        }
        return whole;
    }

    private IQuickslots Quickslots => _context?.Quickslots ?? NoQuickslots.Instance;

    private void OnChanged(object? sender, EventArgs e)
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
        _addSkill.IsEnabled = _module.Skills.Count < DamageGraphModule.MaxSkills;
        _addBuff.IsEnabled = _module.Buffs.Count < DamageGraphModule.MaxBuffs;
        var others = OtherRecording.Find(_module.OtherFeatures, _module.Skills, _module.Buffs, _module.LeftOut);
        var moved = new HashSet<string>(StringComparer.Ordinal); // shown above, not among the skills and buffs
        var taken = new HashSet<QuickslotSlot>(); // Origin's and Ascent's: a skill there drops off the lists
        bool Listed(QuickslotSlot? slot) => slot is not { } s || !taken.Contains(s);
        _bursts.Children.Clear();
        foreach (var id in new[] { RecordedSkill.BurstId, RecordedSkill.MiniBurstId, RecordedSkill.OriginId, RecordedSkill.AscentId })
        {
            _bursts.Children.Add(BurstRow(id, moved, taken));
        }
        foreach (var ring in OzRing.Rings)
        {
            _bursts.Children.Add(RingRow(ring, moved));
        }
        Fill(Skills, _skills, [.. _module.Skills.Where(s => !moved.Contains(s.Id) && Listed(s.Slot)).Select(Row), .. others.Where(o => o.IsRecorded && !o.Item.IsBuff && !moved.Contains(o.Item.Id) && Listed(o.Item.Slot)).Select(Row)], "No skills yet.");
        var pots = OzRing.Pots.Select(p => RingRow(p, moved)).ToList(); // first, and they take theirs from the lines below
        Fill(Buffs, _buffs, [.. pots, .. _module.Buffs.Where(b => !moved.Contains(b.Id)).Select(Row), .. others.Where(o => o.IsRecorded && o.Item.IsBuff && !moved.Contains(o.Item.Id)).Select(Row)], "");
        bool HasOwnRow(WatchedItem item) => item.IsBuff && OzRing.All.Any(r => r.Says(item.Name));
        Fill(Unused, _unused, [.. others.Where(o => !o.IsRecorded && !HasOwnRow(o.Item) && (o.Item.IsBuff || Listed(o.Item.Slot ?? o.Item.OffSlot))).OrderBy(o => o.Item.IsBuff).Select(Row)], "");
    }

    private void Fill(string name, StackPanel panel, IReadOnlyList<Border> rows, string none)
    {
        panel.Children.Clear();
        foreach (var row in rows)
        {
            panel.Children.Add(row);
        }
        if (rows.Count == 0)
        {
            panel.Children.Add(Muted(none));
        }
        var (list, count) = _lists[name];
        count.Text = rows.Count.ToString(CultureInfo.CurrentCulture);
        if (name == Unused)
        {
            ((Grid)list.Parent).Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // Always there, so that it can be seen what is missing.
    private Border BurstRow(string id, HashSet<string> moved, HashSet<QuickslotSlot> taken)
    {
        var name = DamageGraphModule.NameOfBurst(id);
        var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var isBurst = id is RecordedSkill.BurstId or RecordedSkill.MiniBurstId;
        bool Is(WatchedItem item) => item is { IsOn: true, IsBuff: false }
            && (isBurst ? item.Id == RecordedSkill.IdInFight(id) : item.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
        // One already among the skills is shown here as it is: its id is in saved fights and in how the graph is arranged.
        var own = _module.InRowOf(id);
        var isSkill = own is not null && own.Id != id;
        if (isSkill)
        {
            moved.Add(own!.Id);
        }
        // The bursts have how long they last on their line, beside the buttons.
        FrameworkElement[] With(params FrameworkElement[] buttons) => isBurst ? [Duration(id), .. buttons] : buttons;
        // A burst set up there is taken from there; an Origin or Ascent picked here counts.
        if ((isBurst || own is null) && _module.FeaturesInFights.FirstOrDefault(f => f.IsOn && f.Items.Any(Is)) is { } feature)
        {
            var item = feature.Items.First(Is);
            moved.Add(item.Id);
            if (!isBurst && item.Slot is { } theirs)
            {
                taken.Add(theirs);
            }
            return Line(Picture(PictureOf(item)), title, isBurst ? With(From($"From {feature.Name}")) : [From($"From {feature.Name}"), LeaveOut(item, feature.Name)]);
        }
        if (own?.Slot is not { } slot)
        {
            var pick = new Button { Content = "Pick Slot", VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(pick, $"Pick the slot of {name}");
            pick.ToolTip = isBurst ? "The button that runs the whole sequence" : null;
            pick.Click += async (_, _) => await PickBurst(id, null);
            return Line(Picture(null), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, Muted("Not picked") } }, With(pick));
        }
        if (!isBurst)
        {
            taken.Add(slot);
        }
        var where = Muted($"Row {slot.Row + 1} • Slot {slot.Column + 1}");
        where.Margin = default;
        var change = new Button { Content = "Change Slot", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(change, $"Change the slot of {name}");
        change.Click += async (_, _) => await PickBurst(id, slot, isSkill ? own : null);
        var clear = new Button { Content = "Clear", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        AutomationProperties.SetName(clear, $"Clear the slot of {name}");
        clear.Click += (_, _) =>
        {
            if (isSkill)
            {
                _module.RemoveSkill(own);
            }
            else
            {
                _module.ClearBurstSlot(id);
            }
            Refresh();
        };
        return Line(Picture(own.Picture?.ToImage()), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, where } }, With(change, clear));
    }

    // How long a burst lasts on the graph, from its button.
    private FrameworkElement Duration(string id)
    {
        var mini = id == RecordedSkill.MiniBurstId;
        var label = $"{DamageGraphModule.NameOfBurst(id)} Duration";
        var box = new NumberBox
        {
            Minimum = BurstRule.Shortest, Maximum = BurstRule.Longest, SmallChange = 1, Unit = " s", Label = label,
            Value = mini ? _module.MiniBurstSeconds : _module.BurstSeconds,
        };
        AutomationProperties.SetName(box, label);
        box.ValueChanged += (_, _) =>
        {
            var seconds = (int)Math.Round(box.Value);
            _ownChange = true;
            if (mini)
            {
                _module.MiniBurstSeconds = seconds;
            }
            else
            {
                _module.BurstSeconds = seconds;
            }
            _ownChange = false;
        };
        var text = Muted("Duration");
        text.Margin = new Thickness(0, 0, 8, 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(text, Dock.Left);
        return new DockPanel
        {
            Width = 200, Margin = new Thickness(8, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "How long it lasts on the graph, from its button. A graph's own burst choices come first",
            Children = { text, new SliderBox(box) },
        };
    }

    // Always there, like the bursts. Its icon is one for all characters, so one of them boxes it.
    private Border RingRow(OzRing ring, HashSet<string> moved)
    {
        var title = new TextBlock { Text = ring.Name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var id = _module.RingBuffId(ring, _module.FeaturesInFights);
        if (id is not null)
        {
            moved.Add(id);
        }
        var own = _module.Buffs.FirstOrDefault(b => b.Id == id);
        if (own is null && _module.FeaturesInFights.Where(f => f.IsOn).SelectMany(f => f.Items.Select(i => (Feature: f.Name, Item: i))).FirstOrDefault(x => x.Item.Id == id) is { Item: { } item } other)
        {
            return Line(Picture(PictureOf(item)), title, From($"From {other.Feature}"), LeaveOut(item, other.Feature));
        }
        var iconId = own?.Id ?? _module.SharedRing(ring);
        var boxed = iconId is null ? null : _context?.TemplateImages.Get(iconId);
        var note = Muted(own is null ? "Not logged" : boxed is null ? "Its icon isn't boxed yet, so it isn't logged" : "Universal");
        if (own is not null && boxed is null)
        {
            note.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, note } };
        var box = new Button { Content = boxed is null ? "Box Icon" : own is null ? "Log It" : "Box Again", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, $"{box.Content}: {ring.Name}");
        box.Click += (_, _) =>
        {
            if ((own ?? _module.AddRing(ring)) is { } buff && (own is not null || boxed is null))
            {
                _context?.Actions.Calibrate(buff.Id, redraw: boxed is not null);
            }
            Refresh();
        };
        if (own is null)
        {
            box.IsEnabled = _addBuff.IsEnabled;
            return Line(Picture(boxed), text, box);
        }
        var clear = new Button { Content = "Clear", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        AutomationProperties.SetName(clear, $"Clear {ring.Name}");
        clear.Click += (_, _) =>
        {
            _module.RemoveBuff(own);
            Refresh();
        };
        return Line(Picture(boxed), text, box, clear);
    }

    private async Task PickBurst(string id, QuickslotSlot? now, RecordedSkill? skill = null)
    {
        if (!Quickslots.IsSetUp)
        {
            Quickslots.ShowSetup();
            return;
        }
        var taken = Taken();
        if (now is { } own)
        {
            taken.Remove(own);
        }
        var name = DamageGraphModule.NameOfBurst(id);
        if (await Quickslots.PickSlotsAsync(new SlotPickRequest(
            $"Pick the Slot of \"{name}\"", id is RecordedSkill.OriginId or RecordedSkill.AscentId ? $"Click your {name} skill." : $"Click the button that runs your whole {name.ToLowerInvariant()} sequence.",
            taken, now, Multiple: false, Room: 1, TakenNote: "already logged")) is [var picked, ..])
        {
            if (skill is not null)
            {
                _module.SetSkillSlot(skill, picked.Slot, picked.Picture);
            }
            else
            {
                _module.SetBurstSlot(id, picked.Slot, picked.Picture);
            }
            Refresh();
        }
    }

    private Border Row(OtherRecording other)
    {
        var item = other.Item;
        var name = new TextBlock { Text = item.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (other.IsRecorded)
        {
            return Line(Picture(PictureOf(item)), name, From($"From {other.Feature}"), LeaveOut(item, other.Feature));
        }
        var picture = Picture(PictureOf(item));
        picture.Opacity = name.Opacity = 0.5;
        var note = Muted(other.Why switch
        {
            OtherRecording.Off.LeftOut => $"Left out of fights, on in {other.Feature}",
            OtherRecording.Off.SlotRecorded => $"Off in {other.Feature}, but its slot is logged",
            _ => $"Off in {other.Feature}, not logged",
        });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, note } };
        if (!other.CanRecord)
        {
            return Line(picture, text);
        }
        var record = new Button { Content = "Log", ToolTip = other.Why == OtherRecording.Off.LeftOut ? "Log it in fights again" : $"Log it in fights. It stays off in {other.Feature}", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(record, $"Log {item.Name}");
        record.IsEnabled = other.Why == OtherRecording.Off.LeftOut || (item.IsBuff ? _addBuff.IsEnabled : _addSkill.IsEnabled);
        record.Click += (_, _) =>
        {
            _module.Record(item);
            Refresh();
        };
        return Line(picture, text, record);
    }

    private Button LeaveOut(WatchedItem item, string feature)
    {
        var leave = new Button
        {
            Content = "Leave Out", ToolTip = $"Don't log it in fights. Nothing changes in {feature}", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
        };
        AutomationProperties.SetName(leave, $"Leave out {item.Name}");
        leave.Click += (_, _) =>
        {
            _module.LeaveOut(item.Id);
            Refresh();
        };
        return leave;
    }

    private static TextBlock From(string text)
    {
        var from = Muted(text);
        from.VerticalAlignment = VerticalAlignment.Center;
        from.Margin = new Thickness(8, 0, 0, 0);
        return from;
    }

    private TemplateImageData? PictureOf(WatchedItem item) => item.Picture ?? _context?.TemplateImages.Get(item.Id);

    private Border Row(RecordedBuff buff)
    {
        var boxed = _context?.TemplateImages.Get(buff.Id);
        var note = Muted(boxed is null ? "Its icon isn't boxed yet, so it isn't logged" : Also(i => i.Id == buff.Id) ?? "Logged while its icon shows");
        if (boxed is null)
        {
            note.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        }
        var box = new Button { Content = boxed is null ? "Box Icon" : "Box Again", VerticalAlignment = VerticalAlignment.Center };
        box.Click += (_, _) => _context?.Actions.Calibrate(buff.Id, redraw: boxed is not null);
        var name = NameLine(() => buff.Name, text => _module.RenameBuff(buff, text));
        return Line(
            Picture(boxed), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, note } },
            box, Delete(buff.Name, () => _module.RemoveBuff(buff)));
    }

    /// <summary>That another feature records it too, or null.</summary>
    private string? Also(Func<WatchedItem, bool> same) =>
        _module.OtherFeatures.FirstOrDefault(f => f.IsOn && f.Items.Any(i => i.IsOn && same(i))) is { } also ? $"Also in {also.Name}, logged once" : null;

    private static Border Line(FrameworkElement picture, FrameworkElement text, params FrameworkElement[] right)
    {
        var line = new DockPanel { MinHeight = IconSize };
        DockPanel.SetDock(picture, Dock.Left);
        line.Children.Add(picture);
        foreach (var control in right.Reverse())
        {
            DockPanel.SetDock(control, Dock.Right);
            line.Children.Add(control);
        }
        line.Children.Add(text);
        var row = new Border { Child = line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 5) };
        row.SetResourceReference(BorderBrushProperty, "Theme.Line");
        return row;
    }

    private Button Delete(string name, Action remove)
    {
        var delete = new Button { Content = "Delete", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        delete.SetResourceReference(StyleProperty, "DangerButton");
        delete.Click += (_, _) =>
        {
            if (_context?.Actions.Confirm("Delete", $"Stop logging \"{name}\"? Saved fights keep it.", "Delete") == true)
            {
                remove();
                Refresh();
            }
        };
        return delete;
    }

    private Border Row(RecordedSkill skill)
    {
        var charges = new CheckBox
        {
            Content = "Has Charges", IsChecked = skill.HasCharges, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Log a use each time the number in the icon's bottom-right corner goes down",
        };
        charges.SetResourceReference(StyleProperty, "Switch");
        var most = new NumberBox
        {
            Minimum = 1, Maximum = RecordedSkill.ChargesLimit, SmallChange = 1, Unit = " max", Label = "Most Charges", Value = skill.MostCharges,
            ToolTip = "The most charges this skill can have. A higher number read on its icon is ignored",
        };
        AutomationProperties.SetName(most, "Most Charges");
        var mostSlider = new SliderBox(most)
        {
            Width = 150, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Visibility = skill.HasCharges ? Visibility.Visible : Visibility.Collapsed,
        };
        most.ValueChanged += (_, _) => Change(() => _module.SetMostCharges(skill, (int)Math.Round(most.Value)));
        charges.Click += (_, _) =>
        {
            Change(() => _module.SetHasCharges(skill, charges.IsChecked == true));
            mostSlider.Visibility = skill.HasCharges ? Visibility.Visible : Visibility.Collapsed;
        };

        return Line(
            Picture(skill.Picture?.ToImage()),
            new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { NameLine(() => skill.Name, text => _module.RenameSkill(skill, text)), SlotLine(skill) } },
            mostSlider, charges, Delete(skill.Name, () => _module.RemoveSkill(skill)));
    }

    private static Border Picture(TemplateImageData? image)
    {
        var box = new Border
        {
            Width = IconSize, Height = IconSize, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        box.SetResourceReference(BackgroundProperty, "Theme.Bg");
        if (image is not null)
        {
            var source = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Bgra.ToArray(), image.Width * 4);
            source.Freeze();
            box.Child = new Image { Source = source };
        }
        return box;
    }

    /// <summary>The name with a pencil beside it; the pencil opens the name for editing, as on the other pages.</summary>
    private DockPanel NameLine(Func<string> now, Action<string> rename)
    {
        var title = new TextBlock
        {
            Text = now(), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var name = new TextBox { Text = now(), MaxLength = 30, Width = 160, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(name, "Name");
        var pencil = new Button { Content = "✎", ToolTip = "Rename", Margin = new Thickness(6, 0, 0, 0) };
        pencil.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(pencil, "Rename");
        void End()
        {
            Change(() => rename(name.Text));
            title.Text = name.Text = now();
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
        AutomationProperties.SetName(swap, "Change Slot");
        swap.Click += async (_, _) => await PickSlot(skill);
        var line = new WrapPanel { Children = { where, swap } };
        if (skill.Slot is not null && Also(i => i.Slot == skill.Slot) is { } also)
        {
            var note = Muted(also);
            note.Margin = default;
            line.Children.Add(note);
        }
        return line;
    }

    private HashSet<QuickslotSlot> Taken() => [.. _module.Skills.Concat(_module.Bursts).Where(s => s.Slot is not null).Select(s => s.Slot!.Value)];

    private async Task AddSkills()
    {
        if (!Quickslots.IsSetUp)
        {
            Quickslots.ShowSetup(); // the grid has to be known first
            return;
        }
        var picked = await Quickslots.PickSlotsAsync(new SlotPickRequest(
            "Pick the Skills to Log", "Click each skill to log in fights. Nothing will alert for them.",
            Taken(), Current: null, Multiple: true, Room: DamageGraphModule.MaxSkills - _module.Skills.Count, TakenNote: "already logged"));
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
            $"Pick the Slot of \"{skill.Name}\"", "Click the skill's slot.", taken, skill.Slot, Multiple: false, Room: 1, TakenNote: "already logged"))
            is [var picked, ..])
        {
            _module.SetSkillSlot(skill, picked.Slot, picked.Picture);
            Refresh();
        }
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return block;
    }
}
