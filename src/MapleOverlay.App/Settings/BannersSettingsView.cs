using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The "Banners" page under App: the banner settings every module shares (position, time, how banners combine and
/// repeat), with their Test and Reset buttons. The card is the same one the Skill notifier's defaults used to hold.
/// </summary>
internal sealed class BannersSettingsView : StackPanel
{
    public BannersSettingsView(Expander card)
    {
        ArgumentNullException.ThrowIfNull(card);
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Title(AppPagesTitle));
        Children.Add(SettingsUi.Note("Shared by skills, summons, Burst and Mini burst, and the character detection note. Changes save at once."));
        card.IsExpanded = true;
        Children.Add(card);
    }

    private const string AppPagesTitle = MapleOverlay.Core.AppPages.Banners;
}
