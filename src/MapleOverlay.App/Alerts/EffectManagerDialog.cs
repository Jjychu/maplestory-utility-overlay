using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Theme;
using MapleOverlay.Core.Alerts;
using CheckBox = System.Windows.Controls.CheckBox;

namespace MapleOverlay.App.Alerts;

/// <summary>Which screen effects and quickslot glows the dropdowns offer: one tick each, saved as it is clicked.</summary>
internal sealed class EffectManagerDialog : Window
{
    private readonly List<Action> _shows = [];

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
        var screen = Column("Screen effects", Screen, ScreenGlowNames.Patterns, ScreenGlowNames.Pattern, HiddenEffects.IsHidden, HiddenEffects.Set);
        var glows = Column("Quickslot glows", Glows, GlowStyles.All.Select(s => s.Style), GlowStyles.Label, HiddenEffects.IsHidden, HiddenEffects.Set);
        Grid.SetColumn(glows, 1);
        columns.Children.Add(screen);
        columns.Children.Add(glows);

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
                AppDialog.Buttons(all, none, close),
            },
        };
        ContentRendered += (_, _) => Activate();
    }

    internal StackPanel Screen { get; } = new();

    internal StackPanel Glows { get; } = new();

    private DockPanel Column<T>(string title, StackPanel rows, IEnumerable<T> effects, Func<T, string> name, Func<T, bool> hidden, Action<T, bool> set)
    {
        foreach (var effect in effects)
        {
            var box = new CheckBox { Content = name(effect), Margin = new Thickness(0, 0, 0, 5) };
            box.Click += (_, _) => set(effect, box.IsChecked != true);
            void Show() => box.IsChecked = !hidden(effect);
            Show();
            _shows.Add(Show);
            rows.Children.Add(box);
        }
        var heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(heading, Dock.Top);
        return new DockPanel
        {
            Margin = new Thickness(0, 0, 8, 0),
            Children = { heading, new ScrollViewer { Content = rows, Height = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } },
        };
    }
}
