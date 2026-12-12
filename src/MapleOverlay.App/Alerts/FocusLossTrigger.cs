using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Calls an action each time the game loses focus (<see cref="IGameFocus"/>, where this app's own windows count as
/// focused). WPF-free so it can be unit-tested; the banner uses it to clear itself. Without a focus source it never fires.
/// </summary>
internal sealed class FocusLossTrigger : IDisposable
{
    private readonly IGameFocus? _focus;
    private readonly Action _onLost;

    public FocusLossTrigger(IGameFocus? focus, Action onLost)
    {
        _focus = focus;
        _onLost = onLost ?? throw new ArgumentNullException(nameof(onLost));
        if (_focus is not null)
        {
            _focus.GameFocusChanged += OnFocusChanged;
        }
    }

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
            _onLost();
        }
    }
}
