using System.Diagnostics;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Settings;
using CalibrationRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Quickslots;

/// <summary>
/// <see cref="IQuickslots"/> for the game's current client size (while it is minimized or closed: the last size it
/// was visible at, in this run or an earlier one): the confirmed bar put through the layout rules, or the box the player drew for this size.
/// </summary>
internal sealed class QuickslotService : IQuickslots, IDisposable
{
    private readonly ISettingsSection _bar;
    private readonly ISettingsSection _calibration;
    private readonly CalibrationProfileStore _profiles;
    private readonly IGameWindowTracker _gameWindow;
    private readonly IScreenshotSource _screenshots;
    private PixelSize? _lastSize;
    private (PixelSize Size, QuickslotGrid? Grid)? _cache;

    public QuickslotService(
        ISettingsSection bar, ISettingsSection calibration, CalibrationProfileStore profiles,
        IGameWindowTracker gameWindow, IScreenshotSource screenshots, PixelSize? sizeAtStart = null)
    {
        _bar = bar ?? throw new ArgumentNullException(nameof(bar));
        _calibration = calibration ?? throw new ArgumentNullException(nameof(calibration));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _gameWindow = gameWindow ?? throw new ArgumentNullException(nameof(gameWindow));
        _screenshots = screenshots ?? throw new ArgumentNullException(nameof(screenshots));
        _lastSize = ClientSize(gameWindow.State) ?? sizeAtStart;
        _gameWindow.Changed += OnGameWindowChanged;
    }

    public event EventHandler? Changed;

    /// <summary>Opens the setup section; set by the App.</summary>
    public Action? SetupRequested { get; set; }

    /// <summary>Builds the setup section for a settings page; set by the App.</summary>
    public Func<object>? SetupViewFactory { get; set; }

    public object? CreateSetupView() => SetupViewFactory?.Invoke();

    public string? BarSummary => _bar.Get<QuickslotBarSettings>().Setup() is { } bar
        ? $"{RatioPrefix()}"
          + $"{(bar.Alignment == QuickslotAlignment.Left ? "left" : "right")} aligned, {bar.Columns} columns"
        : null;

    private string RatioPrefix() =>
        (ClientSize(_gameWindow.State) ?? _lastSize) is { } size && !UiLayout.UiScalesDiffer(size) ? ""
        : CurrentUiScale() == ProfileResolver.UiScales[0] ? "Default ratio, " : "Ideal ratio, ";

    // The UI size at the game's current (or last seen) resolution.
    internal string CurrentUiScale()
    {
        var calibration = _calibration.Get<CalibrationSettings>();
        return (ClientSize(_gameWindow.State) ?? _lastSize) is { } size
            ? calibration.UiScaleFor(size, _profiles)
            : calibration.ValidUiScale;
    }

    public bool IsSetUp => _bar.Get<QuickslotBarSettings>().Setup() is not null || Grid() is not null;

    public int Columns => Grid()?.Columns ?? _bar.Get<QuickslotBarSettings>().Setup()?.Columns ?? 0;

    public ClientRect? Cell(QuickslotSlot slot) =>
        Grid() is { } grid && Has(grid, slot) ? ToClient(grid.Cell(slot.Row, slot.Column)) : null;

    public QuickslotSlot? SlotAt(ClientRect box)
    {
        if (Grid() is not { } grid)
        {
            return null;
        }
        double x = box.X + box.Width / 2.0, y = box.Y + box.Height / 2.0;
        foreach (var slot in Slots(grid))
        {
            var cell = grid.Cell(slot.Row, slot.Column);
            if (Math.Abs(cell.X + cell.Width / 2.0 - x) <= cell.Width / 4.0
                && Math.Abs(cell.Y + cell.Height / 2.0 - y) <= cell.Height / 4.0)
            {
                return slot;
            }
        }
        return null;
    }

    private bool _picking;

    public async Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?> CaptureCellsAsync()
    {
        TemplateImage screenshot;
        try
        {
            screenshot = await _screenshots.GrabGameAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (ScreenshotException ex)
        {
            Trace.TraceWarning($"Couldn't capture the quickslots: {ex.Message}");
            return null;
        }
        if (GridFor(screenshot.Size) is not { } grid)
        {
            return null;
        }
        return Slots(grid).ToDictionary(
            slot => slot,
            slot =>
            {
                var cell = grid.Cell(slot.Row, slot.Column);
                return new TemplateImageData(cell.Width, cell.Height, screenshot.Crop(cell).Pixels, ToClient(cell));
            });
    }

    public async Task<IReadOnlyList<PickedSlot>> PickSlotsAsync(SlotPickRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        // The picker opens only once the game has been captured, which waits while it is minimized.
        if (_picking)
        {
            return [];
        }
        _picking = true;
        try
        {
            var picker = new SlotPickerWindow(request, Columns, await CaptureCellsAsync().ConfigureAwait(true), CaptureCellsAsync)
            {
                Owner = System.Windows.Application.Current?.Windows.OfType<System.Windows.Window>().FirstOrDefault(w => w.IsActive),
            };
            picker.ShowDialog();
            return picker.Picked;
        }
        finally
        {
            _picking = false;
        }
    }

    public void ShowSetup() => SetupRequested?.Invoke();

    /// <summary>Saves the bar the player confirmed (and the UI size it was confirmed with).</summary>
    public void Confirm(QuickslotBarSetup bar, string uiScale)
    {
        ArgumentNullException.ThrowIfNull(bar);
        var calibration = _calibration.Get<CalibrationSettings>();
        calibration.Remember(ClientSize(_gameWindow.State) ?? _lastSize, uiScale);
        _calibration.Set(calibration);
        _bar.Set(QuickslotBarSettings.From(bar));
        ForgetDrawnBoxes();
        NotifyChanged();
    }

    /// <summary>The bar, the UI size or a profile changed. Call on the UI thread.</summary>
    public void NotifyChanged()
    {
        _cache = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => _gameWindow.Changed -= OnGameWindowChanged;

    // A box drawn around the old bar would override the grid just confirmed, and the wizard can't remove one.
    private void ForgetDrawnBoxes()
    {
        foreach (var key in _profiles.ListKeys())
        {
            try
            {
                if (_profiles.Load(key) is { } profile && profile.Regions.ContainsKey(KnownRegions.QuickslotGrid))
                {
                    var regions = profile.Regions.Where(r => r.Key != KnownRegions.QuickslotGrid).ToDictionary();
                    _profiles.Save(new CalibrationProfile(profile.Key, profile.IconSize, regions, profile.Templates));
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Trace.TraceError($"Couldn't update the calibration {key}: {ex}");
            }
        }
    }

    private QuickslotGrid? Grid()
    {
        if ((ClientSize(_gameWindow.State) ?? _lastSize) is not { } size)
        {
            return null;
        }
        if (_cache is not { } cache || cache.Size != size)
        {
            _cache = cache = (size, GridFor(size));
        }
        return cache.Grid;
    }

    private QuickslotGrid? GridFor(PixelSize size)
    {
        var uiScale = _calibration.Get<CalibrationSettings>().UiScaleFor(size, _profiles);
        CalibrationProfile? profile = null;
        try
        {
            profile = ProfileResolver.Find(_profiles, new ProfileKey(size, uiScale));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceError($"Couldn't read the calibration for {size}: {ex}");
        }
        var grid = QuickslotGrids.For(size, uiScale, _bar.Get<QuickslotBarSettings>().Setup(), profile);
        return grid is not null && grid.Bounds.FitsInside(size) ? grid : null;
    }

    private void OnGameWindowChanged(object? sender, GameWindowState state)
    {
        if (ClientSize(state) is { } size && size != _lastSize)
        {
            _lastSize = size;
            NotifyChanged();
        }
    }

    private static bool Has(QuickslotGrid grid, QuickslotSlot slot) =>
        slot.Row is >= 0 and < UiLayout.QuickslotRows && slot.Column >= 0 && slot.Column < grid.Columns;

    private static IEnumerable<QuickslotSlot> Slots(QuickslotGrid grid)
    {
        for (var row = 0; row < UiLayout.QuickslotRows; row++)
        {
            for (var column = 0; column < grid.Columns; column++)
            {
                yield return new QuickslotSlot(row, column);
            }
        }
    }

    private static ClientRect ToClient(CalibrationRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    private static PixelSize? ClientSize(GameWindowState state) =>
        state.CanOverlay ? new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height) : null;
}
