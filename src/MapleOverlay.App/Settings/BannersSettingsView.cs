using System.Windows;
using MapleOverlay.App.Theme;
using System.Windows.Controls;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The "Banners" page under App: one card per banner source (Skill notifier, Summons, Burst and Mini burst) with its own position, time and how
/// its banners combine, and their Test and Reset buttons. Both styles list the sources on the left and show the picked one's card on the right.
/// </summary>
internal sealed class BannersSettingsView : StackPanel
{
    private readonly ContentControl? _host;
    private readonly StackPanel? _rows;
    private readonly Expander[] _cards;

    /// <summary>The sources in the order the page gets their cards (see <c>CreateBannerCards</c>).</summary>
    private static readonly string[] Sources = ["Skill Notifier", "Summons", "Burst / Mini burst", "Boss bind"];

    public BannersSettingsView(params Expander[] cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        _cards = cards;
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Title(AppPagesTitle));
        Children.Add(SettingsUi.Note("Each source has its own banner: open one to change it. Changes save at once."));
        if (cards.Length > 0)
        {
            _rows = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            _host = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Top };
            var columns = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            if (AppTheme.IsCompact)
            {
                // The sources across the top, as the Skill Notifier's icons, and the picked one's card below.
                MaxWidth = 760;
                _rows.Orientation = Orientation.Horizontal;
                _rows.Margin = new Thickness(0, 0, 0, 8);
                columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(_host, 1);
            }
            else
            {
                columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
                columns.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(_host, 1);
            }
            columns.Children.Add(_rows);
            columns.Children.Add(_host);
            Children.Add(columns);
            Show(0);
        }
    }

    /// <summary>The source whose card shows, by position; -1 without cards.</summary>
    internal int Shown { get; private set; } = -1;

    internal void Show(int index)
    {
        if (_host is null || _rows is null || index < 0 || index >= _cards.Length)
        {
            return;
        }
        Shown = index;
        _cards[index].IsExpanded = true;
        _host.Content = _cards[index];
        _rows.Children.Clear();
        for (var i = 0; i < _cards.Length; i++)
        {
            var picked = i;
            var row = new Button
            {
                Content = new TextBlock { Text = _cards[i].Header as string ?? (i < Sources.Length ? Sources[i] : "Banner"), TextTrimming = TextTrimming.CharacterEllipsis },
                Padding = new Thickness(10, 6, 8, 6),
                Margin = new Thickness(0, 1, 0, 1),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                BorderThickness = AppTheme.IsCompact ? new Thickness(0, 0, 0, 2) : new Thickness(2, 0, 0, 0),
            };
            row.SetResourceReference(FrameworkElement.StyleProperty, "Plain");
            row.SetResourceReference(Control.BackgroundProperty, i == index ? "Theme.Hover" : "Theme.Bg");
            row.SetResourceReference(Control.BorderBrushProperty, i == index ? "Theme.Accent" : "Theme.Bg");
            row.Click += (_, _) => Show(picked);
            _rows.Children.Add(row);
        }
    }

    private const string AppPagesTitle = MapleOverlay.Core.AppPages.Banners;
}
