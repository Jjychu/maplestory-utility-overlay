using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Keeps glows from lingering over other apps (WPF-free, so it can be unit-tested): when the game loses focus
/// (<see cref="IGameFocus"/>, where this app's own windows count as focused) every running glow is stopped, and a glow
/// asked for while the game is unfocused gets the Alerts page's fixed length instead of a longer "until used" one.
/// Banners and sounds are not involved. Without a focus source the game always counts as focused.
/// </summary>
internal sealed class GlowFocusGuard : IDisposable
{
    private readonly IGameFocus? _focus;
    private readonly Action _stopAll;
    private readonly Action? _resume;

    /// <param name="stopAll">Stops every running glow with the short cancel fade; called on the UI thread.</param>
    public GlowFocusGuard(IGameFocus? focus, Action stopAll, Action? resume = null)
    {
        _focus = focus;
        _resume = resume;
        _stopAll = stopAll ?? throw new ArgumentNullException(nameof(stopAll));
        if (_focus is not null)
        {
            _focus.GameFocusChanged += OnFocusChanged;
        }
    }

    public bool IsGameFocused => _focus?.IsGameFocused ?? true;

    /// <summary>The glow length to use for a request: the caller's while the game is focused, else the Alerts page's (null).</summary>
    public TimeSpan? LengthFor(TimeSpan? requested) => IsGameFocused ? requested : null;

    public void Dispose()
    {
        if (_focus is not null)
        {
            _focus.GameFocusChanged -= OnFocusChanged;
        }
    }

    private void OnFocusChanged(object? sender, bool focused)
    {
        if (!focused)
        {
            _stopAll();
        }
        else
        {
            _resume?.Invoke();
        }
    }
}
