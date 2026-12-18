namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// What is known about the quickslot bar across rebuilt detectors: whether it is showing (the state last raised as
/// <see cref="Core.Events.QuickslotBarHidden"/> / <see cref="Core.Events.QuickslotBarShown"/>) and how many times it came
/// back. One instance lives as long as the app, like
/// <see cref="BossBar.BossFightTracker"/>, because the game changes resolution on the way to character select and the
/// cash shop, and that rebuilds every detector: the new ones must neither raise "hidden" again nor miss the bar coming
/// back. Written on the capture thread; <see cref="Visible"/> may be read from any thread.
/// </summary>
public sealed class QuickslotBarTracker
{
    private volatile bool _visible = true;
    private int _shownCount;

    /// <summary>The bar is showing, as last raised. True until the bar is first found gone.</summary>
    public bool Visible => _visible;

    /// <summary>How many times the bar came back after being gone; a detector notices a return by this changing.</summary>
    public int ShownCount => Volatile.Read(ref _shownCount);

    /// <summary>Records a change; returns true if it is one.</summary>
    internal bool SetVisible(bool visible)
    {
        if (_visible == visible)
        {
            return false;
        }
        _visible = visible;
        if (visible)
        {
            Interlocked.Increment(ref _shownCount);
        }
        return true;
    }
}
