using System.Diagnostics;
using MapleOverlay.App.Modules;
using MapleOverlay.Core;

namespace MapleOverlay.App.Overlay;

/// <summary>What the controller needs from the overlay window (a fake in tests).</summary>
internal interface IOverlayView
{
    /// <summary>Moves the overlay over the game's client area, or hides it if the game can't be overlaid.</summary>
    void ShowGameWindow(GameWindowState state);

    /// <summary>
    /// Hosts a module's widget at <paramref name="position"/> (physical pixels from the client area's
    /// top-left). A null widget is only shown, as a labelled placeholder, in edit-layout mode.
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

    /// <summary>Physical pixels per WPF unit on the overlay's monitor.</summary>
    double OverlayPixelScale => 1;

    void SetEditMode(bool editing);

    /// <summary>The player dropped a widget at a new position (physical pixels from the client area's top-left).</summary>
    event EventHandler<WidgetMovedEventArgs>? WidgetMoved;

    /// <summary>The player resized a widget in edit-layout mode (scale factor, 1 = the widget's own size).</summary>
    event EventHandler<WidgetResizedEventArgs>? WidgetResized;

    /// <summary>The player clicked "Done" on the overlay while editing the layout.</summary>
    event EventHandler? EditDoneRequested;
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
        _tracker.Changed += OnGameWindowChanged;
        FollowClientSize(_tracker.State);
        _view.ShowGameWindow(_tracker.State);
        foreach (var module in _registry.Modules.Where(m => _enablement.IsEnabled(m.Id)))
        {
            Activate(module);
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
            _view.RemoveWidget(module.Id);
            _registry.Stop(module);
        }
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
            ShowEditItems();
        }
        else
        {
            HideEditItems();
        }
        _view.SetEditMode(editing);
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
        var index = IndexOf(module);
        _view.AddWidget(module.Id, module.DisplayName, WidgetFor(module), _layout.GetPosition(module.Id, index),
            _layout.GetScale(module.Id));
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

    /// <summary>Shows each edit-layout item's preview at its current spot (built for the current game window size).</summary>
    private void ShowEditItems()
    {
        var state = _tracker.State;
        foreach (var item in _editItems)
        {
            if (!state.CanOverlay)
            {
                _view.RemoveWidget(item.Id);
                continue;
            }
            try
            {
                var (preview, position) = item.CreatePreview(state.ClientBounds, _view.OverlayPixelScale);
                _view.AddEditItem(item.Id, item.DisplayName, preview, position, item.Scale, item.Resizable);
            }
            catch (Exception ex)
            {
                Trace.TraceError($"Edit-layout item '{item.Id}' failed to create its preview: {ex}");
            }
        }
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
        foreach (var module in _registry.Modules.Where(_registry.IsRunning))
        {
            _view.MoveWidget(module.Id, _layout.GetPosition(module.Id, IndexOf(module)));
        }
    }

    private void OnGameWindowChanged(object? sender, GameWindowState state)
    {
        FollowClientSize(state);
        _view.ShowGameWindow(state);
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
        var module = _registry.Find(e.ModuleId);
        _layout.SetScale(e.ModuleId, e.Scale, _layout.GetPosition(e.ModuleId, module is null ? 0 : IndexOf(module)));
    }

    private void OnEditDoneRequested(object? sender, EventArgs e) => SetEditLayout(false);
}
