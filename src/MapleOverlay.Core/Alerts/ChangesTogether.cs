namespace MapleOverlay.Core.Alerts;

/// <summary>
/// Many settings changed as one: what follows from a change (a save, a redraw) runs once, after the last of them. Each
/// change would otherwise write the whole settings file, and switching one layer of a dozen skills makes hundreds.
/// For one thread, the one that changes the settings.
/// </summary>
public static class ChangesTogether
{
    [ThreadStatic]
    private static int _depth;

    [ThreadStatic]
    private static List<(object Owner, string Name, Action Follow)>? _waiting;

    /// <summary>Makes <paramref name="change"/>; what follows comes at the end of the outermost one, also when it fails.</summary>
    public static void Make(Action change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _depth++;
        try
        {
            change();
        }
        finally
        {
            if (--_depth == 0 && _waiting is { } waiting)
            {
                _waiting = null;
                foreach (var (_, _, follow) in waiting)
                {
                    follow();
                }
            }
        }
    }

    /// <summary>Runs <paramref name="follow"/> now or, during a <see cref="Make"/>, once after it for this owner and name.</summary>
    public static void Then(object owner, string name, Action follow)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(follow);
        if (_depth == 0)
        {
            follow();
            return;
        }
        _waiting ??= [];
        if (!_waiting.Exists(w => ReferenceEquals(w.Owner, owner) && w.Name == name))
        {
            _waiting.Add((owner, name, follow));
        }
    }
}
