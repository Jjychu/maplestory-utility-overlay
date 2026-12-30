namespace MapleOverlay.Core;

/// <summary>Things a module's settings page can ask the App to do.</summary>
public interface IAppActions
{
    /// <summary>Starts edit layout, where widgets and the banner are moved and resized.</summary>
    void EditLayout();

    /// <summary>Opens calibration.</summary>
    void Calibrate();

    /// <summary>Where a widget's view is on the game, in client pixels; null if it isn't on screen.</summary>
    ClientRect? BoundsOf(object view) => null;

    /// <summary>
    /// Keeps the widgets on the game although the settings window is in front, until disposed: what a settings page's
    /// Test button shows on a widget would otherwise be hidden.
    /// </summary>
    IDisposable KeepWidgetsShown() => NoHold.Instance;

    /// <summary>
    /// Opens calibration on one step. <paramref name="redraw"/> drops that step's saved box, so it has to be taken
    /// again.
    /// </summary>
    void Calibrate(string stepId, bool redraw) => Calibrate();

    /// <summary>
    /// Asks before removing something, in the App's own dialog; <paramref name="action"/> names the button that goes
    /// ahead. False without an App, so nothing is removed unasked.
    /// </summary>
    bool Confirm(string title, string question, string action) => false;

    /// <summary>One picture of the game as it is now; null when it can't be seen (not running, minimised) or without an App.</summary>
    Task<TemplateImageData?> PictureOfGameAsync() => Task.FromResult<TemplateImageData?>(null);

    /// <summary>Opens the window that makes fight graphs from a video of the game. Does nothing without an App.</summary>
    void ReadFightVideo()
    {
    }

    /// <summary>Opens the App's settings window on the page with this title (see <see cref="AppPages"/>). Does nothing without an App.</summary>
    void OpenSettingsPage(string title)
    {
    }
}

/// <summary>Titles of the App's own settings pages, for <see cref="IAppActions.OpenSettingsPage"/>.</summary>
public static class AppPages
{
    /// <summary>The banner settings shared by every module.</summary>
    public const string Banners = "Banners";
}

/// <summary>Holds nothing: the <see cref="IAppActions.KeepWidgetsShown"/> of an App that isn't there.</summary>
public sealed class NoHold : IDisposable
{
    public static NoHold Instance { get; } = new();

    public void Dispose()
    {
    }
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
