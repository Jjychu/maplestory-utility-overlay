using System.Diagnostics;
using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.App.Modules;

/// <summary>
/// <see cref="ITemplateImages"/> from the saved calibration profile for the game's current client size (while the
/// game is minimized or closed: the last size it was visible at, so calibrated icons don't read as missing; none if
/// it was never seen, in this run or an earlier one) and the player's UI size, picked the way the pipeline does (<see cref="ProfileResolver"/>). Reads the profile on each
/// <see cref="Get"/> (a handful of small PNGs; modules only ask on start and on <see cref="Changed"/>). Each image
/// carries the template's <c>SourceRect</c> (where it was boxed, client-area pixels) as <see cref="TemplateImageData.Source"/>.
/// </summary>
internal sealed class ProfileTemplateImages : ITemplateImages, IDisposable
{
    private readonly CalibrationProfileStore _store;
    private readonly Func<string> _uiScale;
    private readonly IGameWindowTracker _gameWindow;
    private PixelSize? _lastSize;

    public ProfileTemplateImages(CalibrationProfileStore store, Func<string> uiScale, IGameWindowTracker gameWindow, PixelSize? sizeAtStart = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _uiScale = uiScale ?? throw new ArgumentNullException(nameof(uiScale));
        _gameWindow = gameWindow ?? throw new ArgumentNullException(nameof(gameWindow));
        _lastSize = ClientSize(gameWindow.State) ?? sizeAtStart;
        _gameWindow.Changed += OnGameWindowChanged;
    }

    public event EventHandler? Changed;

    public TemplateImageData? Get(string templateId)
    {
        ArgumentNullException.ThrowIfNull(templateId);
        if ((ClientSize(_gameWindow.State) ?? _lastSize) is not { } size)
        {
            return null;
        }
        try
        {
            var key = new ProfileKey(size, _uiScale());
            var profile = ProfileResolver.FindCompleted(_store, key)?.Profile;
            // A size without a calibration yet still shows an icon scaled from the player's other sizes; detection waits for the regions.
            var found = profile?.FindTemplate(templateId) ?? (profile is null ? ProfileResolver.ScaledIcon(_store, key, templateId) : null);
            return found is { } template
                ? new TemplateImageData(
                    template.Image.Width,
                    template.Image.Height,
                    template.Image.Pixels,
                    new ClientRect(template.SourceRect.X, template.SourceRect.Y, template.SourceRect.Width, template.SourceRect.Height))
                : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceError($"Couldn't read the calibration template '{templateId}' for {size}: {ex}");
            return null;
        }
    }

    public bool IsCalibratedAnywhere(string templateId)
    {
        ArgumentNullException.ThrowIfNull(templateId);
        try
        {
            return _store.ListKeys().Any(key => _store.Load(key)?.FindTemplate(templateId) is not null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceError($"Couldn't look for the calibration template '{templateId}' in every profile: {ex}");
            return true;
        }
    }

    /// <summary>A profile was saved or reloaded; tell the modules to ask again. Call on the UI thread.</summary>
    public void NotifyProfileChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void Dispose() => _gameWindow.Changed -= OnGameWindowChanged;

    private void OnGameWindowChanged(object? sender, GameWindowState state)
    {
        // The tracker also reports every move of the window; only a different client size can change the profile.
        if (ClientSize(state) is { } size && size != _lastSize)
        {
            _lastSize = size;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static PixelSize? ClientSize(GameWindowState state) =>
        state.CanOverlay ? new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height) : null;
}
