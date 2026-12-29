using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The graph window: one fight, or up to <see cref="Most"/> at the same time, one under the other or side by side. All of
/// them, in every window, share the options, so a change in one shows in the others.
/// </summary>
internal sealed class FightGraphWindow : Window
{
    /// <summary>More graphs in one window would have no room left.</summary>
    public const int Most = 4;

    private readonly GraphOptions _options;
    private readonly Func<FightBrowser, FightGraphPane> _newPane;
    private readonly FightBrowser _browser;
    private readonly List<FightGraphPane> _panes = [];
    private readonly UniformGrid _grid = new();
    private readonly DockPanel _bar = new() { Margin = new Thickness(12, 8, 12, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _count = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 12, 0) };
    private readonly RadioButton _under = new() { Content = "Under each other" }, _beside = new() { Content = "Side by side" };
    private FightGraphPane _pane;

    /// <param name="browser">At the first fight to show.</param>
    /// <param name="save">Called with the options after each change.</param>
    /// <param name="character">The active character's id: a fight that doesn't say whose it is opens with its rows.</param>
    /// <param name="colorChoice">Makes the app's colour controls for one colour; null gives none.</param>
    public FightGraphWindow(
        FightBrowser browser, GraphOptions options, Action<GraphOptions> save, ISkillLooks looks, string? character = null, Func<IGlowColorChoice, IRecentColors, object?>? colorChoice = null)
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
            }, looks, character, colorChoice);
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
            pane.CloseAsked += () => Remove(pane);
            pane.Captioned += ShowCaption;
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
        _count.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        _bar.Children.Add(_count);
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
        Place();
    }

    /// <summary>A fight was renamed or deleted in the window of the saved fights.</summary>
    public void Reread(string name) => _panes.ForEach(p => p.Reread(name));

    private void Place()
    {
        var count = _panes.Count;
        (_grid.Rows, _grid.Columns) = count == Most ? (2, 2) : _options.SideBySide ? (1, count) : (count, 1);
        if (!_grid.Children.OfType<Border>().Select(b => b.Child).SequenceEqual(_panes))
        {
            foreach (var old in _grid.Children.OfType<Border>())
            {
                old.Child = null;
            }
            _grid.Children.Clear();
            foreach (var pane in _panes)
            {
                var frame = new Border { Child = pane };
                frame.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
                _grid.Children.Add(frame);
                pane.Shares = count > 1;
            }
        }
        for (var i = 0; i < count; i++)
        {
            ((Border)_grid.Children[i]).BorderThickness = new Thickness(i % _grid.Columns > 0 ? 1 : 0, i >= _grid.Columns ? 1 : 0, 0, 0);
        }
        _bar.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _under.Visibility = _beside.Visibility = count < Most ? Visibility.Visible : Visibility.Collapsed; // four are two by two
        _count.Text = $"{count} graphs";
        ShowCaption();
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
        Width = Math.Min(area.Width, Math.Max(ActualWidth, 700 * _grid.Columns));
        Height = Math.Min(area.Height, Math.Max(ActualHeight, 430 * _grid.Rows));
        Left = Math.Min(Left, area.Right - Width);
        Top = Math.Min(Top, area.Bottom - Height);
    }
}
