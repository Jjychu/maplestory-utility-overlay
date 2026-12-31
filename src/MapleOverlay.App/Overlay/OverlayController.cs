using System.Diagnostics;
using MapleOverlay.App.Modules;
using MapleOverlay.Core;

namespace MapleOverlay.App.Overlay;

/// <summary>An item on the overlay by id, and its name to the player.</summary>
internal readonly record struct EditItemName(string Id, string Name);

/// <summary>Items to put on one spot; <paramref name="Keep"/>: the one whose spot and size they get (null: the first in the usual order).</summary>
internal sealed record CombineRequest(IReadOnlyList<string> Ids, string? Keep = null);

/// <summary>What the controller needs from the overlay window (a fake in tests).</summary>
internal interface IOverlayView
{
    /// <summary>Moves the overlay over the game's client area, or hides it if the game can't be overlaid.</summary>
    void ShowGameWindow(GameWindowState state);

    /// <summary>
    /// Hosts a module's widget at <paramref name="position"/> (physical pixels from the client area's
    /// top-left). A null widget is not shown, in edit-layout mode either.
    /// </summary>
    void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1);

    void RemoveWidget(string moduleId);

    /// <summary>Moves a hosted widget (the game's client size changed, so its saved spot maps elsewhere).</summary>
    void MoveWidget(string moduleId, PixelPoint position)
    {
    }

    /// <summary>
    /// What module widgets (not edit-layout items) are drawn larger or smaller by for the game's client size, on top
    /// of each one's own scale.
    /// </summary>
    void SetSizeFactor(double factor)
    {
    }

    /// <summary>
    /// Hosts an edit-layout item's preview (<see cref="IEditLayoutItem"/>) at <paramref name="position"/>: draggable
    /// like a widget, shown at <paramref name="scale"/> and resizable with the corner grip only if
    /// <paramref name="resizable"/>. Removed with <see cref="RemoveWidget"/>.
    /// </summary>
    void AddEditItem(string id, string displayName, object preview, PixelPoint position, double scale = 1, bool resizable = false) =>
        AddWidget(id, displayName, preview, position, scale);

    /// <summary>Whether a hosted item can be combined with others, and the ones it stands for if it already is.</summary>
    void SetCombining(string id, bool combinable, IReadOnlyList<EditItemName> members)
    {
    }

    /// <summary>The player asked to put these items on one spot.</summary>
    event EventHandler<CombineRequest>? CombineRequested
    {
        add { }
        remove { }
    }

    /// <summary>The player asked for the settings of the item with this id (or <see cref="OverlayController.CombinedId"/>).</summary>
    event EventHandler<string>? SettingsRequested
    {
        add { }
        remove { }
    }

    /// <summary>The player asked to take the groups of these items apart.</summary>
    event EventHandler<IReadOnlyList<string>>? SeparateRequested
    {
        add { }
        remove { }
    }

    /// <summary>Physical pixels per WPF unit on the overlay's monitor.</summary>
    double OverlayPixelScale => 1;

    void SetEditMode(bool editing);

    /// <summary>The player dropped a widget at a new position (physical pixels from the client area's top-left).</summary>
    event EventHandler<WidgetMovedEventArgs>? WidgetMoved;

    /// <summary>The player resized a widget in edit-layout mode (scale factor, 1 = the widget's own size).</summary>
    event EventHandler<WidgetResizedEventArgs>? WidgetResized;

    /// <summary>The player clicked "Done" on the overlay while editing the layout.</summary>
    event EventHandler? EditDoneRequested;

    /// <summary>The player clicked "Cancel": put back what editing changed.</summary>
    event EventHandler? EditCancelRequested
    {
        add { }
        remove { }
    }

    /// <summary>The player clicked "Reset positions".</summary>
    event EventHandler? EditResetRequested
    {
        add { }
        remove { }
    }
}

internal sealed class WidgetMovedEventArgs(string moduleId, PixelPoint position) : EventArgs
{
    public string ModuleId { get; } = moduleId;

    public PixelPoint Position { get; } = position;
}

internal sealed class WidgetResizedEventArgs(string moduleId, double scale) : EventArgs
{
    public string ModuleId { get; } = moduleId;

    public double Scale { get; } = scale;
}

/// <summary>
/// The overlay's logic, kept apart from WPF so it can be unit-tested: starts enabled modules and hosts
/// their widgets at saved positions, follows the game window, toggles edit-layout mode and saves moves.
/// </summary>
internal sealed class OverlayController : IDisposable
{
    private readonly ModuleRegistry _registry;
    private readonly Func<IFeatureModule, IModuleContext> _contextFor;
    private readonly ModuleEnablement _enablement;
    private readonly WidgetLayout _layout;
    private readonly IGameWindowTracker _tracker;
    private readonly IOverlayView _view;
    private readonly Dictionary<string, object?> _widgets = [];

    /// <summary>For each module with several widgets (<see cref="IMultiWidgetModule"/>), the ids now on the overlay.</summary>
    private readonly Dictionary<string, List<string>> _hosted = [];
    private readonly IReadOnlyList<IEditLayoutItem> _editItems;
    private bool _started;
    private (int Width, int Height) _clientSize;

    public OverlayController(
        ModuleRegistry registry,
        Func<IFeatureModule, IModuleContext> contextFor,
        ModuleEnablement enablement,
        WidgetLayout layout,
        IGameWindowTracker tracker,
        IOverlayView view,
        IReadOnlyList<IEditLayoutItem>? editItems = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _contextFor = contextFor ?? throw new ArgumentNullException(nameof(contextFor));
        _enablement = enablement ?? throw new ArgumentNullException(nameof(enablement));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _editItems = editItems ?? [];
    }

    public IReadOnlyList<IFeatureModule> Modules => _registry.Modules;

    public bool IsEditingLayout { get; private set; }

    /// <summary>Raised after a module was turned on or off.</summary>
    public event EventHandler? ModuleEnabledChanged;

    /// <summary>Raised after items were combined or separated, also by "Cancel" and "Reset positions".</summary>
    public event EventHandler? CombinedChanged;

    private Action? _undoEdits;

    /// <summary>Raised after edit-layout mode is turned on or off.</summary>
    public event EventHandler? EditLayoutChanged;

    /// <summary>Starts every enabled module, shows its widget and begins following the game window.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }
        _started = true;
        _view.WidgetMoved += OnWidgetMoved;
        _view.WidgetResized += OnWidgetResized;
        _view.EditDoneRequested += OnEditDoneRequested;
        _view.EditCancelRequested += OnEditCancelRequested;
        _view.EditResetRequested += OnEditResetRequested;
        _view.CombineRequested += OnCombineRequested;
        _view.SeparateRequested += OnSeparateRequested;
        _view.SettingsRequested += OnSettingsRequested;
        _tracker.Changed += OnGameWindowChanged;
        FollowClientSize(_tracker.State);
        _view.ShowGameWindow(_tracker.State);
        foreach (var module in _registry.Modules)
        {
            if (module is IMultiWidgetModule multi)
            {
                multi.WidgetsChanged += (_, _) =>
                {
                    if (_registry.IsRunning(module))
                    {
                        HostWidgets(module, multi);
                    }
                };
            }
            if (_enablement.IsEnabled(module.Id))
            {
                Activate(module);
            }
            else
            {
                // Turned off, but its page still shows and saves its settings.
                _registry.Initialize(module, _contextFor);
            }
        }
    }

    public bool IsEnabled(string moduleId) => _enablement.IsEnabled(moduleId);

    /// <summary>Turns a module on or off (saved), starting or stopping it and showing or hiding its widget.</summary>
    public void SetModuleEnabled(string moduleId, bool enabled)
    {
        var module = _registry.Find(moduleId) ?? throw new ArgumentException($"Unknown module '{moduleId}'.", nameof(moduleId));
        _enablement.SetEnabled(moduleId, enabled);
        if (!_started)
        {
            return;
        }
        if (enabled)
        {
            Activate(module);
        }
        else
        {
            foreach (var (id, _, _, _) in Placed(module).ToList())
            {
                _view.RemoveWidget(id);
            }
            _hosted.Remove(module.Id);
            _registry.Stop(module);
        }
        ModuleEnabledChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetEditLayout(bool editing)
    {
        if (IsEditingLayout == editing)
        {
            return;
        }
        IsEditingLayout = editing;
        if (editing)
        {
            _undoEdits = SnapshotLayout();
            SetLayoutPreviews(true);
            ShowEditItems();
        }
        else
        {
            HideEditItems();
        }
        _view.SetEditMode(editing);
        if (!editing)
        {
            SetLayoutPreviews(false); // last: ending a resize in progress still measures the widget
        }
        EditLayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops following the game window and stops every module.</summary>
    public void Dispose()
    {
        if (_started)
        {
            _tracker.Changed -= OnGameWindowChanged;
            _view.WidgetMoved -= OnWidgetMoved;
            _view.WidgetResized -= OnWidgetResized;
            _view.EditDoneRequested -= OnEditDoneRequested;
            _view.EditCancelRequested -= OnEditCancelRequested;
            _view.EditResetRequested -= OnEditResetRequested;
            _view.CombineRequested -= OnCombineRequested;
            _view.SeparateRequested -= OnSeparateRequested;
            _view.SettingsRequested -= OnSettingsRequested;
        }
        _registry.StopAll();
    }

    private void Activate(IFeatureModule module)
    {
        if (_registry.IsRunning(module))
        {
            return;
        }
        _registry.Start(module, _contextFor);
        if (module is IMultiWidgetModule multi)
        {
            HostWidgets(module, multi);
            return;
        }
        Host(module.Id, module.DisplayName, WidgetFor(module), IndexOf(module));
    }

    private void Host(string id, string displayName, object? widget, int index) =>
        _view.AddWidget(id, displayName, widget, _layout.GetPosition(id, index), _layout.GetScale(id));

    /// <summary>Puts a module's widgets on the overlay as they now are, dropping those it no longer has.</summary>
    private void HostWidgets(IFeatureModule module, IMultiWidgetModule multi)
    {
        var before = _hosted.GetValueOrDefault(module.Id) ?? [];
        _hosted[module.Id] = [.. multi.Widgets.Select(w => Key(module, w))];
        foreach (var gone in before.Except(_hosted[module.Id]))
        {
            _view.RemoveWidget(gone);
        }
        foreach (var (id, name, widget, index) in Placed(module))
        {
            Host(id, name, widget, index);
        }
    }

    private static string Key(IFeatureModule module, ModuleWidget widget) => $"{module.Id}.{widget.Id}";

    /// <summary>A module's widgets: the id each is placed under, its name, itself and its default slot.</summary>
    private IEnumerable<(string Id, string Name, object? Widget, int Index)> Placed(IFeatureModule module)
    {
        if (module is IMultiWidgetModule multi)
        {
            return multi.Widgets.Select((w, i) => (Key(module, w), w.DisplayName, (object?)w.View, _registry.Modules.Count + i));
        }
        return [(module.Id, module.DisplayName, WidgetFor(module), IndexOf(module))];
    }

    /// <summary>Each module's widget is created once and reused when the module is turned back on.</summary>
    private object? WidgetFor(IFeatureModule module)
    {
        if (_widgets.TryGetValue(module.Id, out var widget))
        {
            return widget;
        }
        try
        {
            widget = module.CreateWidget();
        }
        catch (Exception ex)
        {
            Trace.TraceError($"Module '{module.Id}' failed to create its widget: {ex}");
            widget = null;
        }
        _widgets[module.Id] = widget;
        return widget;
    }

    private int IndexOf(IFeatureModule module)
    {
        for (var i = 0; i < _registry.Modules.Count; i++)
        {
            if (ReferenceEquals(_registry.Modules[i], module))
            {
                return i;
            }
        }
        return 0;
    }

    /// <summary>
    /// Has the modules' widgets show sample content while editing. Stopped modules are told too, as one can be turned on
    /// meanwhile.
    /// </summary>
    private void SetLayoutPreviews(bool on)
    {
        foreach (var module in _registry.Modules)
        {
            try
            {
                (module as ILayoutPreview)?.SetLayoutPreview(on);
            }
            catch (Exception ex)
            {
                Trace.TraceError($"Module '{module.Id}' failed to switch its layout preview: {ex}");
            }
        }
    }

    /// <summary>Shows each edit-layout item's preview at its current spot (built for the current game window size).</summary>
    private void ShowEditItems()
    {
        var state = _tracker.State;
        foreach (var item in _editItems)
        {
            var group = _layout.GroupOf(item.Id);
            var combined = group.Count > 1;
            if (!state.CanOverlay || combined && group[0] != item.Id) // the first of a group stands for all
            {
                _view.RemoveWidget(item.Id);
                continue;
            }
            try
            {
                var (preview, position) = item.CreatePreview(state.ClientBounds, _view.OverlayPixelScale);
                var name = combined ? CombinedName(group) : item.DisplayName;
                _view.AddEditItem(item.Id, name, preview, position, item.Scale, item.Resizable);
                _view.SetCombining(item.Id, item.Combinable, [.. group.Select(EditItem).OfType<IEditLayoutItem>().Select(i => new EditItemName(i.Id, i.DisplayName))]);
            }
            catch (Exception ex)
            {
                Trace.TraceError($"Edit-layout item '{item.Id}' failed to create its preview: {ex}");
            }
        }
    }

    /// <summary>"Skill Notifier + Summon Banners" for a group of "... Banner"s.</summary>
    private string CombinedName(IReadOnlyList<string> group)
    {
        const string kind = " Banner";
        var names = group.Select(id => EditItem(id)?.DisplayName).OfType<string>();
        return string.Join(" + ", names.Select(n => n.EndsWith(kind, StringComparison.Ordinal) ? n[..^kind.Length] : n)) + kind + "s";
    }

    private void HideEditItems()
    {
        foreach (var item in _editItems)
        {
            _view.RemoveWidget(item.Id);
        }
    }

    private IEditLayoutItem? EditItem(string id) => _editItems.FirstOrDefault(i => i.Id == id);

    /// <summary>
    /// When the game's client size changes, converts each widget's saved spot and size to it. Nothing is saved apart
    /// from the layout's base size, the first time. A minimized or missing game has no size and changes nothing.
    /// </summary>
    private void FollowClientSize(GameWindowState state)
    {
        var size = (state.ClientBounds.Width, state.ClientBounds.Height);
        if (!state.CanOverlay || size == _clientSize)
        {
            return;
        }
        _clientSize = size;
        _layout.SetClientSize(state.ClientBounds);
        _view.SetSizeFactor(_layout.SizeFactor);
        foreach (var (id, _, _, index) in _registry.Modules.Where(_registry.IsRunning).SelectMany(Placed))
        {
            _view.MoveWidget(id, _layout.GetPosition(id, index));
        }
    }

    private void OnGameWindowChanged(object? sender, GameWindowState state)
    {
        FollowClientSize(state);
        _view.ShowGameWindow(state);
        if (IsEditingLayout && state.Status == GameWindowStatus.NotFound)
        {
            SetEditLayout(false); // or the next launch would open over a game that takes no clicks
        }
        if (IsEditingLayout)
        {
            ShowEditItems(); // the previews are sized from the game window
        }
    }

    private void OnWidgetMoved(object? sender, WidgetMovedEventArgs e)
    {
        if (EditItem(e.ModuleId) is { } item)
        {
            item.Moved(e.Position);
            return;
        }
        _layout.SetPosition(e.ModuleId, e.Position);
    }

    private void OnWidgetResized(object? sender, WidgetResizedEventArgs e)
    {
        if (EditItem(e.ModuleId) is { } item)
        {
            if (item.Resizable)
            {
                item.Resized(WidgetLayout.ClampScale(e.Scale));
                ShowEditItems(); // its spot can depend on its size (a centred or right/bottom preset)
            }
            return;
        }
        var placed = _registry.Modules.Where(_registry.IsRunning).SelectMany(Placed).FirstOrDefault(p => p.Id == e.ModuleId);
        _layout.SetScale(e.ModuleId, e.Scale, _layout.GetPosition(e.ModuleId, placed.Index));
    }

    private void OnEditDoneRequested(object? sender, EventArgs e) => SetEditLayout(false);

    private void OnEditCancelRequested(object? sender, EventArgs e)
    {
        if (!IsEditingLayout)
        {
            return;
        }
        var undo = _undoEdits;
        SetEditLayout(false); // ends a drag in progress first, so it can't save over what is put back
        undo?.Invoke();
        ApplyLayout();
        CombinedChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnEditResetRequested(object? sender, EventArgs e)
    {
        _layout.Reset();
        foreach (var item in _editItems)
        {
            item.Reset();
        }
        ApplyLayout();
        CombinedChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnCombineRequested(object? sender, CombineRequest request)
    {
        // In the items' own order, so the one whose spot is kept doesn't depend on how they were selected.
        _layout.Combine([.. _editItems.Where(i => i.Combinable && request.Ids.Contains(i.Id)).Select(i => i.Id).OrderBy(id => id == request.Keep ? 0 : 1)]);
        ShowEditItems();
        CombinedChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSeparateRequested(object? sender, IReadOnlyList<string> ids)
    {
        foreach (var id in ids)
        {
            Separate(id);
        }
    }

    /// <summary>What <see cref="ItemSettingsRequested"/> gives for the settings of combined banners as a whole.</summary>
    public const string CombinedId = "alerts.combined";

    /// <summary>
    /// The player asked for an item's settings, by its id. Edit layout has closed by then, as with "Done": every move is
    /// saved as it is made, and the overlay lets clicks through again before the settings window comes up.
    /// </summary>
    public event EventHandler<string>? ItemSettingsRequested;

    private void OnSettingsRequested(object? sender, string id)
    {
        SetEditLayout(false);
        ItemSettingsRequested?.Invoke(this, id);
    }

    /// <summary>Takes a group of combined items apart (from the settings window).</summary>
    public void Separate(string id)
    {
        _layout.Separate(id);
        if (IsEditingLayout)
        {
            ShowEditItems();
        }
        CombinedChanged?.Invoke(this, EventArgs.Empty);
    }

    private Action SnapshotLayout()
    {
        var layout = _layout.Snapshot();
        var items = _editItems.Select(i => i.Snapshot()).ToList();
        return () =>
        {
            _layout.Restore(layout);
            items.ForEach(restore => restore());
        };
    }

    /// <summary>Re-hosts the widgets (and, while editing, the previews) where and as big as the layout now says.</summary>
    private void ApplyLayout()
    {
        foreach (var (id, name, widget, index) in _registry.Modules.Where(_registry.IsRunning).SelectMany(Placed).ToList())
        {
            Host(id, name, widget, index);
        }
        if (IsEditingLayout)
        {
            ShowEditItems();
        }
    }
}
