namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// What is known about the quickslot bar across rebuilt detectors: whether it is showing (the state last raised as
/// <see cref="Core.Events.QuickslotBarHidden"/> / <see cref="Core.Events.QuickslotBarShown"/>), how many times it came
/// back, and which watched skills were last seen on cooldown. One instance lives as long as the app, like
/// <see cref="BossBar.BossFightTracker"/>, because the game changes resolution on the way to character select and the
/// cash shop, and that rebuilds every detector: the new ones must neither raise "hidden" again nor forget which skills
/// were cooling when the bar went. Written on the capture thread; <see cref="Visible"/> may be read from any thread.
/// </summary>
public sealed class QuickslotBarTracker
{
    private readonly HashSet<string> _cooling = new(StringComparer.Ordinal);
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

    /// <summary>The skill was last seen on cooldown.</summary>
    public bool IsCooling(string skillId)
    {
        lock (_cooling)
        {
            return _cooling.Contains(skillId);
        }
    }

    /// <summary>Records whether the skill is on cooldown (seen dark or used) or not (seen ready).</summary>
    internal void SetCooling(string skillId, bool cooling)
    {
        lock (_cooling)
        {
            if (cooling)
            {
                _cooling.Add(skillId);
            }
            else
            {
                _cooling.Remove(skillId);
            }
        }
    }
}
