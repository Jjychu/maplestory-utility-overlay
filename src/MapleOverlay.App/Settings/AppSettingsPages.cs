namespace MapleOverlay.App.Settings;

/// <summary>
/// Settings pages for App-level options (not modules), e.g. the update check. A service registers its page
/// when it starts; the settings window shows them after the module pages. Pages are created fresh each time
/// the window opens.
/// </summary>
internal sealed class AppSettingsPages
{
    private readonly List<(string Title, Func<object> CreateContent)> _pages = [];
    private readonly object _gate = new();

    /// <summary>The pages the running app's settings window shows.</summary>
    public static AppSettingsPages Shared { get; } = new();

    /// <summary>Adds a page, or replaces the one with the same title.</summary>
    public void Register(string title, Func<object> createContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(createContent);
        lock (_gate)
        {
            _pages.RemoveAll(p => p.Title == title);
            _pages.Add((title, createContent));
        }
    }

    /// <summary>One page per registration, in order. A page whose content throws becomes a text page.</summary>
    public IReadOnlyList<SettingsPage> CreatePages()
    {
        lock (_gate)
        {
            return _pages.Select(p => Create(p.Title, p.CreateContent)).ToList();
        }
    }

    private static SettingsPage Create(string title, Func<object> createContent)
    {
        try
        {
            return new SettingsPage(title, createContent());
        }
        catch (Exception ex)
        {
            return new SettingsPage(title, $"Couldn't open the {title} settings: {ex.Message}");
        }
    }
}
