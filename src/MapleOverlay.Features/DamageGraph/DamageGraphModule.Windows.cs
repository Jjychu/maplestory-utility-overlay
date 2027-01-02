using System.Windows;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

// The graph windows and the window of the saved fights. Only the player ever opens them.
public sealed partial class DamageGraphModule
{
    private readonly List<FightGraphWindow> _windows = []; // the one last in front is the last
    private SavedFightsWindow? _fightsWindow;

    /// <summary>Puts a window on the screen; tests leave it off.</summary>
    internal Action<Window> ShowWindow { get; init; } = window => window.Show();

    internal IReadOnlyList<FightGraphWindow> GraphWindows => _windows;

    /// <summary>Opens a graph window at the newest saved fight.</summary>
    public void OpenGraph()
    {
        var browser = new FightBrowser(_store);
        if (browser.Newest())
        {
            OpenGraphs([browser.Name!], GraphPlace.OwnWindows);
        }
    }

    internal void OpenGraphs(IReadOnlyList<string> names, GraphPlace place)
    {
        var window = place == GraphPlace.OpenWindow ? _windows.LastOrDefault() : null;
        foreach (var name in names)
        {
            if (place == GraphPlace.OwnWindows)
            {
                window = _windows.Find(w => w.ShowsOnly(name)) ?? NewWindow(name);
            }
            else if (window?.Add(name) != true)
            {
                window = NewWindow(name) ?? window; // the first, or no room for more
            }
        }
        if (window?.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
        window?.Activate();
    }

    private FightGraphWindow? NewWindow(string name)
    {
        var browser = new FightBrowser(_store);
        if (!browser.Go(name))
        {
            return null;
        }
        var options = Options;
        var window = new FightGraphWindow(
            browser, options, SaveOptions, new SkillLooks(_context?.TemplateImages, _uses.Find, HasBurstIcon),
            _characterId, (choice, recent) => _context?.Alerts.CreateColorOptions(choice, recent, PresetColors), CharacterName, name =>
            {
                OnFightEdited(name);
                _fightsWindow?.Changed(name);
            });
        window.OptionsChanged += from =>
        {
            foreach (var other in _windows.Where(w => w != from).ToList())
            {
                other.CatchUp();
            }
        };
        window.OpenApart += apart => OpenGraphs([apart], GraphPlace.OwnWindows);
        window.SavedFightsAsked += OpenSavedFights;
        window.Activated += (_, _) =>
        {
            if (_windows.Remove(window))
            {
                _windows.Add(window);
            }
        };
        window.Closed += (_, _) => _windows.Remove(window);
        if (_windows.LastOrDefault() is { WindowState: WindowState.Normal } before)
        {
            const double Step = 32; // so that the one behind can be seen
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            (window.Left, window.Top) = (before.Left + Step, before.Top + Step);
        }
        _windows.Add(window);
        ShowWindow(window);
        return window;
    }

    /// <summary>Opens the window with all saved fights, or brings it to the front.</summary>
    public void OpenSavedFights()
    {
        if (_fightsWindow is null)
        {
            _fightsWindow = new SavedFightsWindow(_store, OpenGraphs, OnFightEdited, (title, question, action) => _context?.Actions.Confirm(title, question, action) == true, CharacterName, () => Options.BossNames, Options.FightsBy, by =>
            {
                var options = Options;
                options.FightsBy = by;
                SaveOptions(options);
            });
            FightSaved += OnSavedWhileOpen;
            _fightsWindow.Closed += (_, _) =>
            {
                FightSaved -= OnSavedWhileOpen;
                _fightsWindow = null;
            };
            ShowWindow(_fightsWindow);
        }
        if (_fightsWindow.WindowState == WindowState.Minimized)
        {
            _fightsWindow.WindowState = WindowState.Normal;
        }
        _fightsWindow.Activate();
    }

    private void OnSavedWhileOpen(object? sender, EventArgs e) =>
        _fightsWindow?.Dispatcher.BeginInvoke(() => _fightsWindow?.Refresh());

    private string? CharacterName(string id) => _context?.Character?.NameOf(id);

    private GraphOptions Options => _windows.FirstOrDefault()?.Options ?? _context?.Settings.Get<DamageGraphSettings>().Graph ?? new GraphOptions();

    /// <summary>The burst's set time the graphs start from, in seconds.</summary>
    public int BurstSeconds
    {
        get => (int)Options.BurstSeconds;
        set => ChangeBursts(o => o.BurstSeconds = value);
    }

    public int MiniBurstSeconds
    {
        get => (int)Options.MiniBurstSeconds;
        set => ChangeBursts(o => o.MiniBurstSeconds = value);
    }

    private void ChangeBursts(Action<GraphOptions> change)
    {
        var options = Options;
        change(options);
        SaveOptions(options);
        foreach (var window in _windows.ToList())
        {
            window.CatchUp();
        }
    }

    // Something was saved with a fight, or it was deleted: the page's last fight and the open graphs show it too.
    private void OnFightEdited(string name)
    {
        lock (_lastGate)
        {
            _lastKnown = false;
        }
        var options = Options;
        if (options.Remember(_store.Load(name)?.Boss))
        {
            SaveOptions(options);
        }
        _windows.ForEach(w => w.Reread(name));
        FightSaved?.Invoke(this, EventArgs.Empty);
    }
}
