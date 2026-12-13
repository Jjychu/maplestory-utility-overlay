namespace MapleOverlay.Core;

/// <summary>Things a module's settings page can ask the App to do.</summary>
public interface IAppActions
{
    /// <summary>Starts edit layout, where widgets and the banner are moved and resized.</summary>
    void EditLayout();

    /// <summary>Opens calibration.</summary>
    void Calibrate();
}

/// <summary>An <see cref="IAppActions"/> that does nothing.</summary>
public sealed class NoAppActions : IAppActions
{
    public static NoAppActions Instance { get; } = new();

    public void EditLayout()
    {
    }

    public void Calibrate()
    {
    }
}

/// <summary>A settings page with parts that can be opened from elsewhere in the App.</summary>
public interface ISectionedSettingsView
{
    /// <summary>The quickslot bar setup on the skill notifier's page.</summary>
    const string QuickslotBarSection = "quickslot-bar";

    /// <summary>Opens and scrolls to the named part; unknown names do nothing.</summary>
    void ShowSection(string section);
}
