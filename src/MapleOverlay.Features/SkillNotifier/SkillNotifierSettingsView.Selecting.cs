using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Several skills at once: "Select" (or Ctrl+click) turns clicks on the grid into picking, the editor then changes every
/// picked skill, and a right-click makes them match one skill. Burst and Mini burst stay out of it.
/// </summary>
public partial class SkillNotifierSettingsView
{
    private readonly Button _selectButton = HeaderButton("Select", "Change several skills at once. Ctrl+click on a skill does the same.");
    private readonly Button _allButton = HeaderButton("All", "Select every skill on this side (Ctrl+A)");
    private readonly Button _doneButton = HeaderButton("Done", "Keep the changes and go back to one skill (Esc)");
    private readonly Button _cancelButton = HeaderButton("Cancel", "Discard every change made since you pressed Select");
    private readonly StackPanel _matchRows = new() { MinWidth = 190 };
    private readonly Popup _matchMenu = new() { Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true };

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

    private static Button HeaderButton(string text, string toolTip) =>
        new() { Content = text, ToolTip = toolTip, Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 6, 0) };

    private void AddSelectButtons()
    {
        (_selectButton.Name, _allButton.Name, _cancelButton.Name, _doneButton.Name) = ("SelectButton", "SelectAllButton", "SelectCancelButton", "SelectDoneButton");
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

        var card = new Border { Child = _matchRows, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4) };
        card.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        card.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
        card.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
        _matchMenu.Child = card;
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
            Select(open);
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

    private void OnKeyWhileSelecting(object sender, KeyEventArgs e)
    {
        // What is being typed in, or has something open over the page, comes first.
        var inPopup = e.OriginalSource is Visual from && PresentationSource.FromVisual(from) != PresentationSource.FromVisual(this);
        if (!IsVisible || inPopup || e.OriginalSource is TextBox or ComboBox { IsDropDownOpen: true } || _matchMenu.IsOpen)
        {
            return;
        }
        if (e.Key == Key.Escape)
        {
            FinishSelecting();
        }
        else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control)
        {
            PickAll();
        }
        else
        {
            return;
        }
        e.Handled = true;
    }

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

    private static TextBlock SelectHint()
    {
        var hint = new TextBlock { Text = "Click the skills to change together.", Margin = new Thickness(0, 8, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return hint;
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
                     "TestButton", "LookSwitchButton", "ChangeImageButton", "SlotImageButton", "SkillIconButton", "RenameButton", "NameBox", "StatusRow",
                     "LeadBlock", "CountdownRow", "SoundLeadRow", "TickRow", "GlowSubTabs", "GlowLeadRow", "GlowAtReadyRow",
                 })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name) is FrameworkElement { Parent: Panel panel } part)
            {
                panel.Children.Remove(part);
            }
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
            foreach (var skill in skills)
            {
                change(skill);
            }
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

    /// <summary>The parts of a skill that can be copied to others. Its name, slot, icon and being an alternative look never are.</summary>
    internal enum MatchPart
    {
        Everything,
        Alerts,
        Glow,
        ScreenEffect,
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

    internal void OpenMatchMenu(WatchedSkill skill)
    {
        var others = _selecting && Edited.Any(s => s != skill);
        _matchRows.Children.Clear();
        foreach (var (text, part, toolTip) in new[]
                 {
                     (others ? "Make Selected Match This" : "Match This (Select Other Skills First)", MatchPart.Everything,
                         "The selected skills get all of this one's settings. Their names, slots and icons stay."),
                     ("Match Alerts Only", MatchPart.Alerts, "Banner and sound"),
                     ("Match Glow Only", MatchPart.Glow, "The glow around the quickslot"),
                     ("Match Screen Effect Only", MatchPart.ScreenEffect, "The effect on the whole game screen"),
                 })
        {
            var row = new Button
            {
                Content = text, ToolTip = toolTip, IsEnabled = others,
                HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4, 8, 4),
            };
            row.SetResourceReference(StyleProperty, "Plain");
            row.Click += (_, _) =>
            {
                _matchMenu.IsOpen = false;
                Match(skill, part);
            };
            _matchRows.Children.Add(row);
        }
        _matchMenu.IsOpen = true;
    }
}
