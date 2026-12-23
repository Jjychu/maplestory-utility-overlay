using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Theme;
using MapleOverlay.Core.Alerts;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Which screen effects and quickslot glows the dropdowns offer: one tick each, saved as it is clicked. Listed under
/// headings that open and close, or in one run, as the dropdowns are.
/// </summary>
internal sealed class EffectManagerDialog : Window
{
    private readonly List<Action> _shows = [];
    private readonly List<Action> _lays = [];

    public EffectManagerDialog()
    {
        Title = "Manage effects";
        Width = 580;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        DarkTheme.Apply(this);

        var columns = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() } };
        var screen = Column("Screen effects", Screen, ScreenGlowNames.Patterns, ScreenGlowNames.Pattern, ScreenGlowNames.Group, HiddenEffects.IsHidden, HiddenEffects.Set);
        var glows = Column("Quickslot glows", Glows, GlowStyles.All.Select(s => s.Style), GlowStyles.Label, GlowStyles.Group, HiddenEffects.IsHidden, HiddenEffects.Set);
        Grid.SetColumn(glows, 1);
        columns.Children.Add(screen);
        columns.Children.Add(glows);

        Grouped = new CheckBox { Content = "Group under headings", IsChecked = HiddenEffects.Grouped, Margin = new Thickness(0, 12, 0, 0) };
        Grouped.Click += (_, _) =>
        {
            HiddenEffects.Grouped = Grouped.IsChecked == true;
            _lays.ForEach(lay => lay());
        };
        var all = AppDialog.Button("Show all", null);
        all.Click += (_, _) =>
        {
            HiddenEffects.ShowAll();
            _shows.ForEach(show => show());
        };
        var none = AppDialog.Button("Disable all", null);
        none.Click += (_, _) =>
        {
            HiddenEffects.HideAll();
            _shows.ForEach(show => show());
        };
        var close = AppDialog.Button("Close", null);
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock
                {
                    Text = "Ticked effects show in the dropdowns. Unticking one changes nothing that already uses it.",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
                },
                columns,
                Grouped,
                AppDialog.Buttons(all, none, close),
            },
        };
        ContentRendered += (_, _) => Activate();
    }

    internal CheckBox Grouped { get; }

    internal StackPanel Screen { get; } = new();

    internal StackPanel Glows { get; } = new();

    private DockPanel Column<T>(string title, StackPanel rows, IEnumerable<T> effects, Func<T, string> name, Func<T, string> group, Func<T, bool> hidden, Action<T, bool> set)
        where T : notnull
    {
        var boxes = new List<(T Effect, CheckBox Box)>();
        foreach (var effect in effects)
        {
            var box = new CheckBox { Content = name(effect), Margin = new Thickness(0, 0, 0, 5) };
            box.Click += (_, _) => set(effect, box.IsChecked != true);
            void Show() => box.IsChecked = !hidden(effect);
            Show();
            _shows.Add(Show);
            boxes.Add((effect, box));
        }

        // The same boxes are moved between the two layouts, so their ticks come with them.
        void Lay()
        {
            foreach (var members in rows.Children.OfType<FrameworkElement>().Select(c => c.Tag).OfType<StackPanel>())
            {
                members.Children.Clear();
            }
            rows.Children.Clear();
            if (!HiddenEffects.Grouped)
            {
                boxes.ForEach(b => rows.Children.Add(b.Box));
                return;
            }
            foreach (var found in boxes.GroupBy(b => group(b.Effect)))
            {
                var members = new StackPanel { Margin = new Thickness(14, 0, 0, 4), Visibility = Visibility.Collapsed };
                foreach (var (_, box) in found)
                {
                    members.Children.Add(box);
                }
                rows.Children.Add(Heading(found.Key, members));
                rows.Children.Add(members);
            }
        }
        Lay();
        _lays.Add(Lay);

        var heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(heading, Dock.Top);
        return new DockPanel
        {
            Margin = new Thickness(0, 0, 8, 0),
            Children = { heading, new ScrollViewer { Content = rows, Height = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } },
        };
    }

    // A button with an arrow: right while its group is folded away (as each starts), down while it shows.
    private static Button Heading(string text, StackPanel members)
    {
        var button = new Button
        {
            Tag = members, Content = "\u25B8  " + text, FontSize = 12, FontWeight = FontWeights.SemiBold,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8, 4, 8, 4),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.SetResourceReference(Button.ForegroundProperty, "Theme.Accent");
        button.Click += (_, _) =>
        {
            var open = members.Visibility != Visibility.Visible;
            members.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            button.Content = (open ? "\u25BE  " : "\u25B8  ") + text;
        };
        return button;
    }
}
