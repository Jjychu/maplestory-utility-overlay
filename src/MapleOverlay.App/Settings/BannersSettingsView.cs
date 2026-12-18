using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The "Banners" page under App: one card per banner source (Skill notifier, Summons, Burst and Mini burst) with its own position, time and how
/// its banners combine, and their Test and Reset buttons.
/// </summary>
internal sealed class BannersSettingsView : StackPanel
{
    public BannersSettingsView(params Expander[] cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Title(AppPagesTitle));
        Children.Add(SettingsUi.Note("Each source has its own banner: open one to change it. Changes save at once. The character detection note has no settings; place it with Edit layout."));
        // Short page: the first card is open, the others show a one-line summary.
        for (var i = 0; i < cards.Length; i++)
        {
            cards[i].IsExpanded = i == 0;
            Children.Add(cards[i]);
        }
    }

    private const string AppPagesTitle = MapleOverlay.Core.AppPages.Banners;
}
