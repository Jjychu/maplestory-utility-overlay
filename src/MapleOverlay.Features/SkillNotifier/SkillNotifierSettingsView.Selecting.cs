using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Several skills at once: "Select" (or Ctrl+click) turns clicks on the grid into picking, the editor then changes every
/// picked skill, and a right-click makes them match one skill. Burst and Mini burst stay out of it.
/// </summary>
public partial class SkillNotifierSettingsView
{
    private readonly Button _selectButton = Selecting.HeaderButton("SelectButton", "Select", "Change several skills at once. Ctrl+click on a skill does the same.");
    private readonly Button _allButton = Selecting.HeaderButton("SelectAllButton", "All", "Select every skill on this side (Ctrl+A)");
    private readonly Button _doneButton = Selecting.HeaderButton("SelectDoneButton", "Done", "Keep the changes and go back to one skill (Esc)");
    private readonly Button _cancelButton = Selecting.HeaderButton("SelectCancelButton", "Cancel", "Discard every change made since you pressed Select");
    private readonly MatchMenu _matchMenu = new("Skills", "Banner and sound");

    private bool _selecting;
    private readonly List<WatchedSkill> _picked = [];

    /// <summary>Every skill as it was when the selection began, and the one that was open: what Cancel goes back to.</summary>
    private readonly Dictionary<WatchedSkill, WatchedSkill> _beforeSelecting = [];

    private WatchedSkill? _openBefore;

    /// <summary>What the editor changes while two or more are picked.</summary>
    private SkillGroup? _group;

    /// <summary>A change to several skills is part way through.</summary>
    private bool _editingSeveral;

    private Window? _keysOf;

    /// <summary>The skills the editor changes: the picked ones in the order of the list, or the one selected.</summary>
    internal IReadOnlyList<WatchedSkill> Edited =>
        _selecting ? [.. Settings.Skills.Where(_picked.Contains)] : _selected is null ? [] : [_selected];

    private void AddSelectButtons()
    {
        _doneButton.Margin = new Thickness(0);
        _doneButton.SetResourceReference(StyleProperty, "Primary");
        ToolTipService.SetShowOnDisabled(_selectButton, true);
        _selectButton.Click += (_, _) => StartSelecting();
        _allButton.Click += (_, _) => PickAll();
        _cancelButton.Click += (_, _) => CancelSelecting();
        _doneButton.Click += (_, _) => FinishSelecting();
        var at = BarHeader.Children.IndexOf(BurstSetupButton) + 1;
        foreach (var button in new[] { _doneButton, _cancelButton, _allButton, _selectButton })
        {
            DockPanel.SetDock(button, Dock.Right);
            BarHeader.Children.Insert(at++, button);
        }
        BarStack.Children.Add(_matchMenu);
    }

    /// <summary>Starts picking, with the open skill as the first.</summary>
    internal void StartSelecting()
    {
        if (_selecting)
        {
            return;
        }
        if (DetailHost.Content is DependencyObject detail)
        {
            PendingChanges.Apply(detail); // a slider moved just before belongs to what was there already
        }
        _selecting = true;
        _openBefore = _selected;
        foreach (var skill in Settings.Skills)
        {
            _beforeSelecting[skill] = skill.Clone();
        }
        if (_selected is { IsReadyCheck: false } open && Settings.Skills.Contains(open))
        {
            _picked.Add(open);
        }
        if (Window.GetWindow(this) is { } window)
        {
            _keysOf = window;
            window.PreviewKeyDown += OnKeyWhileSelecting;
        }
        Refresh();
    }

    /// <summary>Back to one skill: the first of those picked.</summary>
    internal void FinishSelecting()
    {
        StopSelecting();
        Refresh();
    }

    /// <summary>Takes back every change since the selection began, also to skills let go of since. A deleted skill stays deleted.</summary>
    internal void CancelSelecting()
    {
        if (DetailHost.Content is DependencyObject detail)
        {
            PendingChanges.Apply(detail);
        }
        EditAll([.. Settings.Skills.Where(_beforeSelecting.ContainsKey)], skill => PutBack(skill, _beforeSelecting[skill]));
        var open = _openBefore;
        StopSelecting();
        if (open is not null && (open.IsReadyCheck || Settings.Skills.Contains(open)))
        {
            _selected = open;
            _showAlt = open.IsAlternative; // the grid shows the set the skill is in
        }
        Refresh();
    }

    private void StopSelecting()
    {
        _selecting = false;
        _beforeSelecting.Clear();
        _openBefore = null;
        _picked.Clear();
        ShowGroup(null);
        _matchMenu.IsOpen = false;
        if (_keysOf is not null)
        {
            _keysOf.PreviewKeyDown -= OnKeyWhileSelecting;
            _keysOf = null;
        }
    }

    /// <summary>Picks a skill, or lets go of it if it is picked.</summary>
    internal void Pick(WatchedSkill skill)
    {
        StartSelecting();
        if (!_picked.Remove(skill))
        {
            _picked.Add(skill);
        }
        Refresh();
    }

    /// <summary>Picks every skill of the open side, besides those already picked.</summary>
    internal void PickAll()
    {
        StartSelecting();
        _picked.AddRange(Settings.Skills.Where(s => s.IsAlternative == _showAlt && !_picked.Contains(s)).ToList());
        Refresh();
    }

    private void OnSkillClick(WatchedSkill skill)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (skill.IsReadyCheck ? _selecting : _selecting || ctrl)
        {
            if (!skill.IsReadyCheck)
            {
                if (!_selecting && skill == _selected)
                {
                    StartSelecting(); // picks it: a second toggle would let go of it again
                    return;
                }
                Pick(skill);
            }
            return;
        }
        Select(skill);
    }

    private bool IsLit(WatchedSkill skill) => _selecting ? _picked.Contains(skill) : skill == _selected;

    private void OnKeyWhileSelecting(object sender, KeyEventArgs e) => Selecting.OnKey(this, _matchMenu, e, FinishSelecting, PickAll);

    // Skills that were deleted, or belong to another preset or character now.
    private void DropGoneFromSelection()
    {
        if (!_selecting)
        {
            return;
        }
        var gone = _picked.RemoveAll(s => !Settings.Skills.Contains(s));
        if (gone > 0 && _picked.Count == 0)
        {
            StopSelecting();
        }
        else if (Edited is [var first, ..])
        {
            _selected = first;
        }
    }

    private void ShowSelecting()
    {
        static Visibility When(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        _selectButton.Visibility = BurstSetupButton.Visibility = AddButton.Visibility = When(!_selecting);
        _allButton.Visibility = _cancelButton.Visibility = _doneButton.Visibility = When(_selecting);
        _selectButton.IsEnabled = Settings.Skills.Count > 1;
        _allButton.IsEnabled = Settings.Skills.Any(s => s.IsAlternative == _showAlt && !_picked.Contains(s));
        if (_selecting)
        {
            BarSummary.Text = $"{_picked.Count} selected";
            BarSummary.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text");
        }
    }

    private void ShowGroup(SkillGroup? group)
    {
        if (_group is not null)
        {
            _group.Changed -= OnGroupChanged;
            _group.ScreenGlow.PropertyChanged -= OnGroupChanged;
            _group.Dispose();
        }
        _group = group;
        if (group is not null)
        {
            group.Changed += OnGroupChanged;
            group.ScreenGlow.PropertyChanged += OnGroupChanged;
        }
    }

    private void OnGroupChanged(object? sender, EventArgs e)
    {
        if (!_editingSeveral)
        {
            MarkMixed();
            DrawBar();
            ShowUndo();
        }
    }

    private void MarkMixed()
    {
        if (_group is null || DetailHost.Content is not FrameworkElement detail)
        {
            return;
        }
        MixedValue.Mark(detail, _group);
        // A sample glow would show one skill's look as if it were everyone's.
        if (LogicalTreeHelper.FindLogicalNode(detail, "ReadyPreview") is UIElement preview)
        {
            preview.Visibility = _group.IsMixed(nameof(SkillGroup.GlowStyleChoice)) || _group.IsMixed(nameof(SkillGroup.GlowColor))
                ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Takes out of the editor what is one skill's own, and what only Burst and Mini burst have.</summary>
    private static void MakeForGroup(FrameworkElement detail)
    {
        foreach (var name in new[]
                 {
                     "LookSwitchButton", "ChangeImageButton", "SlotImageButton", "SkillIconButton", "RenameButton", "NameBox", "StatusRow",
                     "LeadBlock", "CountdownRow", "SoundLeadRow", "TickRow", "GlowSubTabs", "GlowLeadRow", "GlowAtReadyRow",
                 })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name) is FrameworkElement { Parent: Panel panel } part)
            {
                panel.Children.Remove(part);
            }
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "TestButton") is Button test)
        {
            test.ToolTip = "Show the screen effect now: that of the first selected skill that has it on";
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "UndoSkillButton") is Button undo)
        {
            undo.Content = "Undo These Skills' Changes";
            undo.ToolTip = "Puts each selected skill back to its settings as they were when you selected it";
        }
    }

    /// <summary>"Undo" goes back to a skill as it was when it was clicked on, also while others are picked and let go.</summary>
    private void KeepForUndo()
    {
        var edited = Edited;
        if (_group is not null && _kept.Count < 2)
        {
            _kept.Clear(); // a selection starts here: what was done to the one that was open before stays when it is undone
        }
        foreach (var skill in edited.Where(s => !_kept.Contains(s)))
        {
            _openedSkills[skill] = skill.Clone();
        }
        var alone = _group is null;
        foreach (var key in _tabBaselines.Keys.Where(k => alone || !edited.Contains(k.Skill) || !_kept.Contains(k.Skill)).ToList())
        {
            _tabBaselines.Remove(key);
        }
        _kept.Clear();
        _kept.AddRange(edited);
    }

    private readonly List<WatchedSkill> _kept = [];

    private void EditEach(Action<WatchedSkill> change) => EditAll(Edited, change);

    private void EditAll(IReadOnlyList<WatchedSkill> skills, Action<WatchedSkill> change)
    {
        _editingSeveral = true;
        try
        {
            ChangesTogether.Make(() =>
            {
                foreach (var skill in skills)
                {
                    change(skill);
                }
            });
        }
        finally
        {
            _editingSeveral = false;
        }
        MarkMixed();
        DrawBar();
        ShowUndo();
    }

    private void DeleteSelected()
    {
        var skills = Edited;
        if (!_actions.Confirm("Delete Skills", $"Delete the {skills.Count} selected skills and their settings?", "Delete"))
        {
            return;
        }
        StopSelecting();
        foreach (var skill in skills)
        {
            Settings.RemoveSkill(skill);
        }
        Refresh();
    }

    /// <summary>Gives every picked skill the settings of <paramref name="from"/>, with their on/off boxes.</summary>
    internal void Match(WatchedSkill from, MatchPart part)
    {
        EditAll([.. Edited.Where(s => s != from)], skill =>
        {
            if (part is MatchPart.Everything)
            {
                skill.Enabled = from.Enabled;
            }
            if (part is MatchPart.Everything or MatchPart.Alerts)
            {
                skill.RestoreTab("Alerts", from);
                (skill.ShowBanner, skill.PlaySound) = (from.ShowBanner, from.PlaySound);
            }
            if (part is MatchPart.Everything or MatchPart.Glow)
            {
                skill.RestoreTab("Glow", from);
                skill.Glow = from.Glow;
            }
            if (part is MatchPart.Everything or MatchPart.ScreenEffect)
            {
                skill.RestoreTab("Border", from);
                skill.BorderGlow = from.BorderGlow;
            }
        });
    }

    internal void OpenMatchMenu(WatchedSkill skill) => _matchMenu.Open(_selecting && Edited.Any(s => s != skill), part => Match(skill, part));
}
