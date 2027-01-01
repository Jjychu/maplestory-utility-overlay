using System.Windows.Automation;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>
/// The Damage Graph page: the last saved fight, what gets recorded (<see cref="RecordedListCard"/>) and, folded, what the
/// game needs for it. Built in code, in the arrangement of the other feature pages. The graph's own options are in its window.
/// </summary>
public sealed class DamageGraphSettingsView : UserControl
{
    private readonly DamageGraphModule _module;
    private readonly TextBlock _last = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _graph = new() { Content = "Open Graph", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = "The newest fight; go to older ones from there" };
    private readonly TextBlock _failed = new()
    {
        Text = "The newest fight couldn't be saved. The reason is in log.txt in the settings folder.",
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed,
    };

    public DamageGraphSettingsView(DamageGraphModule module, IModuleContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(module);
        _module = module;
        Content = Build(context);
        Loaded += (_, _) =>
        {
            _module.FightSaved -= OnFightSaved;
            _module.FightSaved += OnFightSaved;
            Refresh();
        };
        Unloaded += (_, _) => _module.FightSaved -= OnFightSaved;
        Refresh();
    }

    /// <summary>The line about the last saved fight.</summary>
    internal string LastFightText => _last.Text;

    private void OnFightSaved(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        _last.Text = _module.LastFight()?.Describe() ?? "No fight saved yet.";
        _graph.IsEnabled = _module.LastFight() is not null;
        _failed.Visibility = _module.SaveFailed ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement Build(IModuleContext? context)
    {
        var page = new StackPanel { Margin = new Thickness(4) };
        page.MaxWidth = 760; // as the other pages

        var title = new TextBlock { Text = "Damage Graph", Margin = new Thickness(0, 0, 0, 10) };
        title.SetResourceReference(StyleProperty, "PageTitle");
        title.FontSize = 16;
        page.Children.Add(title);

        var open = new Button { Content = "Saved Fights", VerticalAlignment = VerticalAlignment.Center, ToolTip = "All fights with their pictures: name them, open them, delete them" };
        open.Click += (_, _) => _module.OpenSavedFights();
        var video = new Button { Content = "Read a Video", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Make the graph of a fight from a video of it" };
        video.Click += (_, _) => context?.Actions.ReadFightVideo();
        _graph.SetResourceReference(StyleProperty, "Primary");
        _graph.Click += (_, _) => _module.OpenGraph();
        DockPanel.SetDock(open, Dock.Right);
        DockPanel.SetDock(video, Dock.Right);
        DockPanel.SetDock(_graph, Dock.Right);
        var heading = new TextBlock { Text = "Last Fight", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _last.SetResourceReference(StyleProperty, "Muted");
        _failed.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Warn");
        var picture = new CheckBox { IsChecked = _module.PictureAtStart };
        AutomationProperties.SetName(picture, "Picture at the Start");
        picture.SetResourceReference(StyleProperty, "Switch");
        picture.Click += (_, _) => _module.PictureAtStart = picture.IsChecked == true;
        var about = new TextBlock
        {
            Text = "One picture of the game as each boss fight starts, so you can tell the fights apart. It can show names and chat. It stays on this PC.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
        };
        about.SetResourceReference(StyleProperty, "Muted");
        page.Children.Add(Card(new DockPanel { Children = { open, video, _graph, heading } }, _last, _failed));

        var shortest = new NumberBox
        {
            Maximum = DamageGraphSettings.MaxShortestSeconds, SmallChange = 1, Unit = " s", Label = "Shortest Fight to Save", Value = _module.ShortestSeconds,
        };
        AutomationProperties.SetName(shortest, "Shortest Fight to Save");
        shortest.ValueChanged += (_, _) => _module.ShortestSeconds = (int)Math.Round(shortest.Value);
        var anyLength = new CheckBox { IsChecked = _module.ByHandIgnoresShortest, VerticalAlignment = VerticalAlignment.Center };
        anyLength.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(anyLength, "Manual Started Logs Ignore Shortest Fight to Save");
        anyLength.Click += (_, _) => _module.ByHandIgnoresShortest = anyLength.IsChecked == true;
        var banner = new CheckBox { IsChecked = _module.BannerAtStart, VerticalAlignment = VerticalAlignment.Center };
        banner.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(banner, "Banner When Logging Starts");
        banner.Click += (_, _) => _module.BannerAtStart = banner.IsChecked == true;
        var label = new CheckBox { IsChecked = _module.ShowsLabel };
        label.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(label, "LOG Label While Logging");
        label.Click += (_, _) => _module.ShowsLabel = label.IsChecked == true;
        var savedBanner = new CheckBox { IsChecked = _module.BannerWhenSaved };
        savedBanner.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(savedBanner, "Banner When a Fight Is Saved");
        savedBanner.Click += (_, _) => _module.BannerWhenSaved = savedBanner.IsChecked == true;
        var bosses = new CheckBox { IsChecked = _module.RecordBossFights };
        bosses.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(bosses, "Log Boss Fights Automatically");
        bosses.Click += (_, _) => _module.RecordBossFights = bosses.IsChecked == true;
        var analysis = new CheckBox { IsChecked = _module.RecordAnalysis };
        analysis.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(analysis, "Log When Battle Analysis Runs");
        analysis.Click += (_, _) => _module.RecordAnalysis = analysis.IsChecked == true;
        var keep = new NumberBox
        {
            Minimum = 1, Maximum = DamageGraphSettings.MaxTemporaryToKeep, SmallChange = 1, Label = "Temporary Boss Fights to Keep", Value = _module.TemporaryToKeep,
        };
        AutomationProperties.SetName(keep, "Temporary Boss Fights to Keep");
        keep.ValueChanged += (_, _) => _module.TemporaryToKeep = (int)Math.Round(keep.Value);
        var temporary = new TextBlock
        {
            Text = "Boss fights logged with the first switch on are temporary: a new one replaces the oldest, which goes to the Recycle Bin. "
                + "Press \"Keep Fight\" in its graph or in Saved Fights, or name it or add anything to it, and it stays.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6),
        };
        temporary.SetResourceReference(StyleProperty, "Muted");
        var remind = new NumberBox
        {
            Maximum = DamageGraphSettings.MaxRemindAfterSeconds, SmallChange = 5, Unit = " s", Label = "Remind Me It Is Still Logging After", Value = _module.RemindAfterSeconds,
        };
        AutomationProperties.SetName(remind, "Remind Me It Is Still Logging After");
        remind.ValueChanged += (_, _) => _module.RemindAfterSeconds = (int)Math.Round(remind.Value);
        var repop = new CheckBox { IsChecked = _module.RemindAfterTransition, VerticalAlignment = VerticalAlignment.Center };
        repop.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(repop, "Banner to Start Battle Analysis When It Isn't Running");
        repop.Click += (_, _) => _module.RemindAfterTransition = repop.IsChecked == true;
        var covered = new CheckBox { IsChecked = _module.BannerWhenHpCovered, VerticalAlignment = VerticalAlignment.Center };
        covered.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(covered, "Banner When the Boss's HP % Is Covered");
        covered.Click += (_, _) => _module.BannerWhenHpCovered = covered.IsChecked == true;
        var logEnd = new NumberBox
        {
            Minimum = DamageGraphSettings.MinLogEndSeconds, Maximum = DamageGraphSettings.MaxLogEndSeconds, SmallChange = 5, Unit = " s",
            Label = "Logging Ends After No Boss HP or Damage For", Value = _module.LogEndSeconds,
        };
        AutomationProperties.SetName(logEnd, "Logging Ends After No Boss HP or Damage For");
        logEnd.ValueChanged += (_, _) => _module.LogEndSeconds = (int)Math.Round(logEnd.Value);
        var look = new Button { Content = "Banner Settings", ToolTip = "Open the Banners page (under App): where it shows and how long", Margin = new Thickness(0, 0, 10, 0) };
        look.Click += (_, _) => context?.Actions.OpenSettingsPage(AppPages.Banners);
        var key = new HotkeyBox("Key to Start and Stop Logging", _module.RecordKey) { HorizontalAlignment = HorizontalAlignment.Right };
        key.Chosen += chosen => _module.RecordKey = chosen;
        var byHand = new TextBlock
        {
            Text = "Start and stop a log of anything yourself, with this key while the game is in front, "
                + "or in the quick menu. Battle Analysis has to be running. It also stops a log that started automatically. Most keys without Ctrl need MapleOverlay to run as administrator.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6),
        };
        byHand.SetResourceReference(StyleProperty, "Muted");
        page.Children.Add(Card(
            new TextBlock { Text = "Logging", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) },
            new SettingRow("Log Boss Fights Automatically", bosses) { BorderThickness = new Thickness(0), ToolTip = "As soon as the boss's HP bar shows" },
            new SettingRow("Log When Battle Analysis Runs", analysis) { BorderThickness = new Thickness(0), ToolTip = "Starts as its timer moves, in a boss fight or anywhere else, also with the switch above off" },
            new SettingRow("Logging Ends After No Boss HP or Damage For", Slide(logEnd))
            {
                BorderThickness = new Thickness(0), ToolTip = "Counts while the boss's HP is off the screen and Battle Analysis is missing or standing still, so a transition doesn't cut a fight in two. Time with your quickslot bar out of view doesn't count. The overlays go by \"Fight ends after\" on the App pages.",
            },
            new SettingRow("Temporary Boss Fights to Keep", Slide(keep)) { BorderThickness = new Thickness(0), ToolTip = "Counts from the next fight on" }, temporary,
            new SettingRow("Start and Stop by Hand", key) { BorderThickness = new Thickness(0) }, byHand,
            new SettingRow("Shortest Fight to Save", Slide(shortest)) { BorderThickness = new Thickness(0), ToolTip = "Shorter boss fights, training runs and logs started by hand aren't kept" },
            new SettingRow("Manual Started Logs Ignore Shortest Fight to Save", anyLength) { BorderThickness = new Thickness(0), ToolTip = "A log you started by hand is kept however short it is" },
            new SettingRow("LOG Label While Logging", label) { BorderThickness = new Thickness(0), ToolTip = "Over the game, under the boss's HP bar at first. Move or resize it in Edit Layout" },
            new SettingRow("Banner When Logging Starts", new StackPanel { Orientation = Orientation.Horizontal, Children = { look, banner } }) { BorderThickness = new Thickness(0) },
            new SettingRow("Banner When a Fight Is Saved", savedBanner) { BorderThickness = new Thickness(0) },
            new SettingRow("Remind Me It Is Still Logging After", Slide(remind))
            {
                BorderThickness = new Thickness(0), ToolTip = "A banner, when Battle Analysis stands still and no boss HP is seen for this long, and again every minute. 0 is never.",
            },
            new SettingRow("Banner to Start Battle Analysis When It Isn't Running", repop) { BorderThickness = new Thickness(0) },
            new SettingRow("Banner When the Boss's HP % Is Covered", covered)
            {
                BorderThickness = new Thickness(0), ToolTip = "Once, at the start of a log, if the HP bar shows but the number under the boss's portrait can't be read. The fight is logged as a boss fight all the same, without the HP.",
            },

            new SettingRow("Picture at the Start", picture) { BorderThickness = new Thickness(0) }, about));

        page.Children.Add(new RecordedListCard(_module, context));

        var setup = new Expander
        {
            Header = "Setting Up the Game",
            Content = new StackPanel
            {
                Children =
                {
                    Paragraph("Open Battle Analysis and start it before the fight, and keep its small panel in sight. MapleOverlay only reads "
                        + "it, it can't start it for you. If it stops when the boss changes phase, start it again: the damage is added up. While the panel is hidden or covered, the damage has a gap."),
                    Paragraph("Boss fights and training dummy runs are saved if they last as long as you set above. The graph never opens by itself."),
                },
            },
        };
        setup.SetResourceReference(StyleProperty, "CardExpander");
        page.Children.Add(setup);
        return page;
    }

    // The app's usual slider with its number at the end.
    private static SliderBox Slide(NumberBox box) => new(box);

    private static Border Card(params UIElement[] rows)
    {
        var body = new StackPanel();
        foreach (var row in rows)
        {
            body.Children.Add(row);
        }
        var card = new Border { Child = body };
        card.SetResourceReference(StyleProperty, "Card");
        return card;
    }

    private static TextBlock Paragraph(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
    };
}
