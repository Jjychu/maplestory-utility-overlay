namespace MapleOverlay.Core;

/// <summary>Things more than one feature watches under one calibrated icon, so the player boxes each only once.</summary>
public static class SharedIcons
{
    public const string RingOfRestraint = "restraint";
}

/// <summary>Implemented by a module that knows which calibrated icon is used for one of the <see cref="SharedIcons"/>.</summary>
public interface ISharedIconSource
{
    /// <summary>The icon's id now, for the active character; null if none is known.</summary>
    string? SharedIconId(string key);

    /// <summary>Raised on the UI thread when a <see cref="SharedIconId"/> changed.</summary>
    event EventHandler? SharedIconsChanged;
}

/// <summary>Implemented by a module that watches one of the <see cref="SharedIcons"/> under the source's icon.</summary>
public interface ISharedIconUser
{
    /// <summary>Called once, after the modules are initialized.</summary>
    void UseSharedIcons(ISharedIconSource source);
}
