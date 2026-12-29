using MapleOverlay.Calibration;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>The global <c>last-game-size</c> settings section; 0 until the game has been seen once.</summary>
public sealed class LastGameSizeSettings
{
    public const string SectionKey = "last-game-size";

    public int Width { get; set; }

    public int Height { get; set; }
}

/// <summary>
/// Saves the client size the game was last visible at, so that calibrated icons can be found when the app starts
/// with the game closed or minimized.
/// </summary>
internal sealed class LastGameSize : IDisposable
{
    private readonly ISettingsSection _section;
    private readonly IGameWindowTracker _gameWindow;
    private PixelSize? _saved;

    public LastGameSize(ISettingsSection section, IGameWindowTracker gameWindow)
    {
        _section = section ?? throw new ArgumentNullException(nameof(section));
        _gameWindow = gameWindow ?? throw new ArgumentNullException(nameof(gameWindow));
        var saved = section.Get<LastGameSizeSettings>();
        var size = new PixelSize(saved.Width, saved.Height);
        AtStart = _saved = size.IsPositive ? size : null;
        Save(gameWindow.State);
        _gameWindow.Changed += OnGameWindowChanged;
    }

    /// <summary>The size saved by an earlier run; null if the game was never seen.</summary>
    public PixelSize? AtStart { get; }

    public void Dispose() => _gameWindow.Changed -= OnGameWindowChanged;

    private void OnGameWindowChanged(object? sender, GameWindowState state) => Save(state);

    private void Save(GameWindowState state)
    {
        // The tracker also reports every move of the window: only a new size is written.
        if (!state.CanOverlay)
        {
            return;
        }
        var size = new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height);
        if (size != _saved)
        {
            _saved = size;
            _section.Set(new LastGameSizeSettings { Width = size.Width, Height = size.Height });
        }
    }
}
