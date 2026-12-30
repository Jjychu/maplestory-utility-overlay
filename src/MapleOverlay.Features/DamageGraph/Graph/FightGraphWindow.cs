using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The graph window: one fight, or two, one under the other or side by side. Two are pointed at together and have a bar that
/// moves both. All graphs, in every window, share the options, so a change in one shows in the others.
/// </summary>
internal sealed class FightGraphWindow : Window
{
    public const int Most = 2;

    private readonly GraphOptions _options;
    private readonly Func<FightBrowser, FightGraphPane> _newPane;
    private readonly FightBrowser _browser;
    private readonly List<FightGraphPane> _panes = [];
    private readonly Grid _grid = new();
    private readonly BothBar _both = new();
    private readonly DockPanel _bar = new() { Margin = new Thickness(12, 8, 12, 0), Visibility = Visibility.Collapsed };
    private readonly RadioButton _under = new() { Content = "Under each other" }, _beside = new() { Content = "Side by side" };
    private FightGraphPane _pane;
    private bool _linking, _placedBeside;
    private bool _sameScale; // set by the bar for both, also out of sync

    /// <param name="browser">At the first fight to show.</param>
    /// <param name="save">Called with the options after each change.</param>
    /// <param name="character">The active character's id: a fight that doesn't say whose it is opens with its rows.</param>
    /// <param name="colorChoice">Makes the app's colour controls for one colour; null gives none.</param>
    /// <param name="characterName">The name of a character by its id.</param>
    /// <param name="edited">Called with the name of a fight that something was saved with here; it has to come back through <see cref="Reread"/>.</param>
    public FightGraphWindow(
        FightBrowser browser, GraphOptions options, Action<GraphOptions> save, ISkillLooks looks, string? character = null, Func<IGlowColorChoice, IRecentColors, object?>? colorChoice = null,
        Func<string, string?>? characterName = null, Action<string>? edited = null)
    {
        (_browser, _options) = (browser, options);
        Width = 1180;
        Height = 760;
        MinWidth = 480;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        _newPane = at =>
        {
            FightGraphPane? pane = null;
            pane = new FightGraphPane(at, options, all =>
            {
                save(all);
                CatchUp(except: pane);
                OptionsChanged?.Invoke(this);
            }, looks, character, colorChoice, characterName, edited);
            pane.Another += (name, here) =>
            {
                if (!here || !Add(name))
                {
                    OpenApart?.Invoke(name);
                }
            };
            pane.MoveOut += () =>
            {
                var name = pane.FightName;
                Remove(pane);
                OpenApart?.Invoke(name!);
            };
            pane.SavedFightsAsked += () => SavedFightsAsked?.Invoke();
            pane.CloseAsked += () => Remove(pane);
            pane.Captioned += ShowCaption;
            pane.Viewed += () => Link(pane);
            pane.View.Pointed += part =>
            {
                foreach (var other in _panes.Where(p => p != pane))
                {
                    other.View.PointAlso(part);
                }
            };
            return pane;
        };

        foreach (var (one, beside) in new[] { (_under, false), (_beside, true) })
        {
            one.SetResourceReference(StyleProperty, "SmallSegment");
            one.GroupName = "Layout";
            one.IsChecked = options.SideBySide == beside;
            one.Click += (_, _) =>
            {
                options.SideBySide = beside;
                save(options);
                Place();
                Grow();
            };
        }
        _both.Synced += on =>
        {
            options.Sync = on;
            save(options);
            Link(_pane!); // there once anything can be clicked
            OptionsChanged?.Invoke(this);
        };
        _both.Moved += by => Both(p => p.Look(p.View.From + by, p.View.Shown), p => p.View.MaxFrom > 0);
        // In: from the graph that is closer, out: from the one that is further, so that neither goes the other way.
        _both.Zoomed += steps => Scale(_panes.Select(p => p.View.Shown).Aggregate(steps > 0 ? Math.Min : Math.Max) * Math.Pow(FightGraphView.ZoomStep, -steps));
        _both.Whole += () => Scale(double.MaxValue);
        _bar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _under, _beside } });
        DockPanel.SetDock(_bar, Dock.Top);
        Content = new DockPanel { Children = { _bar, _grid } };

        _pane = _newPane(browser);
        _panes.Add(_pane);
        Place();

        PreviewMouseDown += (_, e) =>
        {
            _pane = _panes.Find(p => p.IsMouseOver) ?? _pane;
            foreach (var pane in _panes)
            {
                pane.Pressed(e);
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = _pane.Escape() || _panes.Exists(p => p.Escape());
            }
        };
        Closed += (_, _) => _panes.ForEach(p => p.Leave());
    }

    /// <summary>The graph last clicked, or the first.</summary>
    internal FightGraphPane Pane => _pane;

    internal IReadOnlyList<FightGraphPane> Panes => _panes;

    /// <summary>The options were changed here; the other windows show them too.</summary>
    public event Action<FightGraphWindow>? OptionsChanged;

    /// <summary>A fight is to be opened in a window of its own.</summary>
    public event Action<string>? OpenApart;

    /// <summary>The window with all saved fights is asked for.</summary>
    public event Action? SavedFightsAsked;

    public GraphOptions Options => _options;

    /// <summary>Whether this is the only fight in the window.</summary>
    public bool ShowsOnly(string name) => _panes.Count == 1 && _pane.FightName == name;

    /// <summary>Shows one more fight. False, with nothing changed, if there is no room or it can't be read.</summary>
    public bool Add(string name)
    {
        var browser = _browser.Another();
        if (_panes.Count >= Most || !browser.Go(name))
        {
            return false;
        }
        _pane = _newPane(browser);
        _panes.Add(_pane);
        Place();
        Grow();
        return true;
    }

    private void Remove(FightGraphPane pane)
    {
        if (_panes.Count < 2 || !_panes.Remove(pane))
        {
            return;
        }
        pane.Leave();
        if (_pane == pane)
        {
            _pane = _panes[0];
        }
        Place();
    }

    /// <summary>The options were changed elsewhere.</summary>
    public void CatchUp(FightGraphPane? except = null)
    {
        foreach (var pane in _panes.Where(p => p != except).ToList())
        {
            pane.CatchUp();
        }
        (_beside.IsChecked, _under.IsChecked) = (_options.SideBySide, !_options.SideBySide);
        if (_panes.Count > 1) // one that is only being made may save its first options
        {
            if (_placedBeside != _options.SideBySide)
            {
                Place(); // not at each change: a graph taken out and put back would lose what is being dragged
            }
            Link(_pane);
        }
    }

    /// <summary>A fight was renamed or deleted in the window of the saved fights.</summary>
    public void Reread(string name) => _panes.ForEach(p => p.Reread(name));

    private void Place()
    {
        var (two, beside) = (_panes.Count > 1, _options.SideBySide);
        _placedBeside = beside;
        foreach (var old in _grid.Children.OfType<Border>())
        {
            old.Child = null;
        }
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();
        _grid.ColumnDefinitions.Clear();
        // Under each other the bar for both lies between them, else under them.
        _grid.RowDefinitions.Add(new RowDefinition());
        if (two)
        {
            _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (beside)
            {
                _grid.ColumnDefinitions.Add(new ColumnDefinition());
                _grid.ColumnDefinitions.Add(new ColumnDefinition());
            }
            else
            {
                _grid.RowDefinitions.Add(new RowDefinition());
            }
        }
        for (var i = 0; i < _panes.Count; i++)
        {
            Put(_panes[i], beside ? 0 : 2 * i, beside ? i : 0, new Thickness(beside ? i : 0, 0, 0, 0));
            _panes[i].Shares = two;
        }
        if (two)
        {
            Grid.SetColumnSpan(Put(_both, 1, 0, new Thickness(0, 1, 0, beside ? 0 : 1)), beside ? 2 : 1);
        }
        _bar.Visibility = two ? Visibility.Visible : Visibility.Collapsed;
        Link(_panes[0]);
        ShowCaption();

        Border Put(UIElement what, int row, int column, Thickness line)
        {
            var frame = new Border { Child = what, BorderThickness = line };
            frame.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
            Grid.SetRow(frame, row);
            Grid.SetColumn(frame, column);
            _grid.Children.Add(frame);
            return frame;
        }
    }

    // Brings the other graph in line with the one that changed, and the bar for both with the two.
    private void Link(FightGraphPane changed)
    {
        if (_linking || !_panes.Contains(changed))
        {
            return;
        }
        _linking = true;
        var two = _panes.Count > 1;
        var sync = two && _options.Sync;
        _sameScale &= two && Math.Abs(_panes[0].View.Shown - _panes[1].View.Shown) < 0.001; // until one is zoomed alone
        var length = sync || _sameScale ? _panes.Max(p => p.View.OwnLength) : 0;
        var left = two ? _panes.Max(p => p.View.OwnLeft) : 0;
        foreach (var pane in _panes)
        {
            pane.Fit(length, left);
            pane.OwnTimeline = !sync;
        }
        if (sync)
        {
            foreach (var other in _panes.Where(p => p != changed))
            {
                other.Look(changed.View.From, changed.View.Shown);
            }
        }
        _linking = false;
        if (two)
        {
            _both.Show([.. _panes.Select(p => p.View)], _options.Sync);
        }
    }

    // Shows so many seconds in both graphs, each around the middle of what it shows. The shorter fight gets empty time after it.
    private void Scale(double seconds)
    {
        _sameScale = true;
        var length = _panes.Max(p => p.View.OwnLength);
        Both(p =>
        {
            var middle = p.View.From + (p.View.Shown / 2);
            p.Fit(length, p.View.Left);
            var shown = Math.Min(seconds, length);
            p.Look(middle - (shown / 2), shown);
        });
    }

    // Does the same to both graphs, however far apart the times they show are.
    private void Both(Action<FightGraphPane> what, Predicate<FightGraphPane>? where = null)
    {
        _linking = true;
        foreach (var pane in _panes.FindAll(where ?? (_ => true)))
        {
            what(pane);
        }
        _linking = false;
        Link(_panes[0]);
    }

    private void ShowCaption() => Title = _panes.Count > 1 ? $"Damage Graph: {_panes.Count} fights" : $"Damage Graph: {_panes.FirstOrDefault()?.Caption}";

    // Makes room for one more graph, as far as the main screen has it; a window on another screen stays as it is.
    private void Grow()
    {
        var area = SystemParameters.WorkArea;
        if (!IsVisible || WindowState != WindowState.Normal || !area.Contains(new Rect(Left, Top, ActualWidth, ActualHeight)))
        {
            return;
        }
        Width = Math.Min(area.Width, Math.Max(ActualWidth, 700 * (_options.SideBySide ? 2 : 1)));
        Height = Math.Min(area.Height, Math.Max(ActualHeight, 430 * (_options.SideBySide ? 1 : 2)));
        Left = Math.Min(Left, area.Right - Width);
        Top = Math.Min(Top, area.Bottom - Height);
    }
}
