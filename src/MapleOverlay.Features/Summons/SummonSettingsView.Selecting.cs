using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Summons;

/// <summary>
/// Several summons at once: "Select" (or Ctrl+click) turns clicks on the icons into picking, the editor then changes every
/// picked summon, and a right-click makes them match one summon.
/// </summary>
public partial class SummonSettingsView
{
    private readonly Button _selectButton = Selecting.HeaderButton("SelectButton", "Select", "Change several summons at once. Ctrl+click on a summon does the same.");
    private readonly Button _allButton = Selecting.HeaderButton("SelectAllButton", "All", "Select every summon (Ctrl+A)");
    private readonly Button _cancelButton = Selecting.HeaderButton("SelectCancelButton", "Cancel", "Discard every change made since you pressed Select");
    private readonly Button _doneButton = Selecting.HeaderButton("SelectDoneButton", "Done", "Keep the changes and go back to one summon (Esc)");
    private readonly TextBlock _selectedCount = new() { Name = "SelectedCount", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private readonly MatchMenu _matchMenu = new("Summons", "Alert times, banner, countdown and sounds");

    private bool _selecting;
    private readonly List<Summon> _picked = [];

    /// <summary>Every summon as it was when the selection began, and the one that was open: what Cancel goes back to.</summary>
    private readonly Dictionary<Summon, Summon> _beforeSelecting = [];

    private Summon? _openBefore;

    /// <summary>What the editor changes while two or more are picked.</summary>
    private SummonGroup? _group;

    /// <summary>A change to several summons is part way through.</summary>
    private bool _editingSeveral;

    private Window? _keysOf;

    /// <summary>The summons the editor changes: the picked ones in the order of the list, or the one selected.</summary>
    internal IReadOnlyList<Summon> Edited =>
        _selecting ? [.. Settings.Summons.Where(_picked.Contains)] : _selected is null ? [] : [_selected];

    private bool IsWritingSeveral => _editingSeveral || _group is { Writing: true } or { ScreenGlow.Writing: true };

    private void AddSelectButtons(Panel buttons)
    {
        _selectButton.Margin = _doneButton.Margin = new Thickness(0);
        _doneButton.SetResourceReference(StyleProperty, "Primary");
        _selectButton.Click += (_, _) => StartSelecting();
        _allButton.Click += (_, _) => PickAll();
        _cancelButton.Click += (_, _) => CancelSelecting();
        _doneButton.Click += (_, _) => FinishSelecting();
        var at = 0;
        foreach (var part in new FrameworkElement[] { _selectedCount, _selectButton, _allButton, _cancelButton, _doneButton })
        {
            buttons.Children.Insert(at++, part);
        }
        buttons.Children.Add(_matchMenu);
    }

    /// <summary>Starts picking, with the open summon as the first.</summary>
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
        foreach (var summon in Settings.Summons)
        {
            _beforeSelecting[summon] = summon.Copy();
        }
        if (_selected is { } open && Settings.Summons.Contains(open))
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

    /// <summary>Back to one summon: the first of those picked.</summary>
    internal void FinishSelecting()
    {
        StopSelecting();
        Refresh();
    }

    /// <summary>Takes back every change since the selection began, also to summons let go of since. A deleted summon stays deleted.</summary>
    internal void CancelSelecting()
    {
        PutBack([.. Settings.Summons]);
        var open = _openBefore;
        StopSelecting();
        if (open is not null && Settings.Summons.Contains(open))
        {
            _selected = open;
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

    /// <summary>Picks a summon, or lets go of it if it is picked.</summary>
    internal void Pick(Summon summon)
    {
        StartSelecting();
        if (!_picked.Remove(summon))
        {
            _picked.Add(summon);
        }
        Refresh();
    }

    internal void PickAll()
    {
        StartSelecting();
        _picked.AddRange(Settings.Summons.Where(s => !_picked.Contains(s)).ToList());
        Refresh();
    }

    private void OnSummonClick(Summon summon)
    {
        if (_selecting)
        {
            Pick(summon);
        }
        else if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Select(summon);
        }
        else if (summon == _selected)
        {
            StartSelecting(); // picks it: a second toggle would let go of it again
        }
        else
        {
            Pick(summon);
        }
    }

    private bool IsLit(Summon summon) => _selecting ? _picked.Contains(summon) : summon == _selected;

    private void OnKeyWhileSelecting(object sender, KeyEventArgs e) => Selecting.OnKey(this, _matchMenu, e, FinishSelecting, PickAll);

    // Summons that were deleted, or belong to another preset or character now.
    private void DropGoneFromSelection()
    {
        if (!_selecting)
        {
            return;
        }
        var gone = _picked.RemoveAll(s => !Settings.Summons.Contains(s));
        if ((gone > 0 && _picked.Count == 0) || !_beforeSelecting.Keys.Any(Settings.Summons.Contains))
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
        _selectButton.Visibility = AddButton.Visibility = When(!_selecting);
        _selectedCount.Visibility = _allButton.Visibility = _cancelButton.Visibility = _doneButton.Visibility = When(_selecting);
        _selectButton.IsEnabled = Settings.Summons.Count > 1;
        _allButton.IsEnabled = Settings.Summons.Any(s => !_picked.Contains(s));
        _selectedCount.Text = $"{_picked.Count} selected";
        if (_selecting)
        {
            CalibrateButton.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowGroup(SummonGroup? group)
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
        if (!IsWritingSeveral)
        {
            Refresh();
        }
    }

    /// <summary>Takes out of the editor what is one summon's own.</summary>
    private static void MakeForGroup(FrameworkElement detail, SummonGroup group)
    {
        foreach (var name in new[] { "SummonIcon", "RenameButton", "NameBox", "SlotRow", "CalibrateSummonButton", "GlowPreview" })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name) is FrameworkElement { Parent: Panel panel } part)
            {
                panel.Children.Remove(part);
            }
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "TestButton") is Button test)
        {
            test.ToolTip = "Show the screen effect now: that of the first selected summon that has it on";
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "UndoSummonButton") is Button undo)
        {
            undo.Content = "Undo These Summons' Changes";
            undo.ToolTip = "Puts each selected summon back to its settings as they were when the selection began";
        }
        var some = group.Added < group.Summons.Count;
        if (LogicalTreeHelper.FindLogicalNode(detail, "RemoveButton") is Button remove && some)
        {
            remove.Content = $"Delete {group.Added} of {group.Summons.Count}";
            remove.ToolTip = "Deletes the selected summons that you added. The built-in ones stay.";
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "BossRow") is SettingRow boss && some)
        {
            boss.Note = $"· {group.Added} of {group.Summons.Count}";
            boss.ToolTip = "Changes only the selected summons that you added: the built-in ones don't have this setting";
        }
    }

    /// <summary>What the editor shows of several summons besides their settings: what differs, and how many have a slot.</summary>
    private void ShowGroupDetail(SummonGroup group)
    {
        MixedValue.Mark((DependencyObject)DetailHost.Content, group);
        var without = group.Summons.Count(s => s.Slot is null);
        var hint = Part<TextBlock>("NoSlotHint");
        hint.Visibility = without > 0 ? Visibility.Visible : Visibility.Collapsed;
        hint.Text = without == group.Summons.Count ? "No slot picked, so nothing glows."
            : without == 1 ? $"1 of {group.Summons.Count} has no slot picked, so it won't glow until it does."
            : $"{without} of {group.Summons.Count} have no slot picked, so they won't glow until they do.";
        Part<FrameworkElement>("GlowOptions").Visibility = without < group.Summons.Count ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EditEach(Action<Summon> change) => EditAll(Edited, change);

    private void EditAll(IReadOnlyList<Summon> summons, Action<Summon> change)
    {
        _editingSeveral = true;
        try
        {
            ChangesTogether.Make(() =>
            {
                foreach (var summon in summons)
                {
                    change(summon);
                }
            });
        }
        finally
        {
            _editingSeveral = false;
        }
        Refresh();
    }

    /// <summary>Puts each of <paramref name="summons"/> back as it was when the selection began.</summary>
    private void PutBack(IReadOnlyList<Summon> summons)
    {
        if (DetailHost.Content is DependencyObject detail)
        {
            PendingChanges.Apply(detail); // so that no slider writes after this
        }
        EditAll([.. summons.Where(_beforeSelecting.ContainsKey)], summon => summon.Restore(_beforeSelecting[summon].Copy()));
    }

    private bool IsChangedSinceSelecting(Summon summon) =>
        _beforeSelecting.TryGetValue(summon, out var was) && JsonSerializer.Serialize(was) != JsonSerializer.Serialize(summon);

    private void DeleteSelected()
    {
        var summons = Edited.Where(s => s.IsClassSummon).ToList();
        var stay = Edited.Where(s => !s.IsClassSummon).Select(s => s.Name).ToList();
        var which = summons.Count == 1 ? $"Delete \"{summons[0].Name}\" and its settings?" : $"Delete these {summons.Count} summons and their settings: {string.Join(", ", summons.Select(s => s.Name))}?";
        if (!_actions.Confirm("Delete Summons", stay.Count == 0 ? which : $"{which} Built-in ones stay: {string.Join(", ", stay)}.", "Delete"))
        {
            return;
        }
        StopSelecting();
        foreach (var summon in summons)
        {
            Settings.RemoveSummon(summon);
        }
        Refresh();
    }

    private void OnUseTimesClick(object sender, RoutedEventArgs e)
    {
        if (Edited is [var first, ..])
        {
            EditEach(summon => summon.TakeTimes(first));
        }
    }

    /// <summary>Gives every picked summon the settings of <paramref name="from"/>, with their on/off boxes.</summary>
    internal void Match(Summon from, MatchPart part) => EditAll([.. Edited.Where(s => s != from)], summon =>
    {
        if (part is MatchPart.Everything)
        {
            summon.Enabled = from.Enabled;
        }
        if (part is MatchPart.Everything or MatchPart.Alerts)
        {
            summon.TakeAlerts(from);
        }
        if (part is MatchPart.Everything or MatchPart.Glow)
        {
            summon.TakeGlow(from);
        }
        if (part is MatchPart.Everything or MatchPart.ScreenEffect)
        {
            summon.TakeScreenEffect(from);
        }
    });

    internal void OpenMatchMenu(Summon summon) => _matchMenu.Open(_selecting && Edited.Any(s => s != summon), part => Match(summon, part));
}
