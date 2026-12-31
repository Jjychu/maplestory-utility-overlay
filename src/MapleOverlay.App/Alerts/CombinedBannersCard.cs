using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Features.Common;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>One of several banners on one spot: its layout key, its source and what shows it.</summary>
internal sealed record CombinedBanner(string Key, BannerKind Kind, IBannerService Service);

/// <summary>
/// The "Combined" tab of the Banners page: how banners of different sources share a spot the player combined them on in
/// edit layout, and which are combined, each group with "Separate".
/// </summary>
internal sealed class CombinedBannersCard : AlertCard
{
    private readonly Func<IReadOnlyList<IReadOnlyList<CombinedBanner>>> _groups;
    private readonly Action<string> _separate;
    private readonly Func<IEnumerable<BannerSettingsCard>> _sources;

    /// <param name="groups">The combined banners now, group by group.</param>
    /// <param name="separate">Takes the group with this layout key apart.</param>
    /// <param name="sources">The page's other cards, which say what their banner is combined with.</param>
    public CombinedBannersCard(
        ISettingsSection settings, Func<IReadOnlyList<IReadOnlyList<CombinedBanner>>> groups, Action editLayout, Action<string> separate,
        Func<IEnumerable<BannerSettingsCard>> sources)
        : base(settings, "Combined", () => ShowOneOfEach(groups().FirstOrDefault()))
    {
        _groups = groups;
        _separate = separate;
        _sources = sources;
        CombineBox = Choice(BannerSettingsCard.CombineChoices, "What happens when a banner appears while another one combined with it is showing.");
        CombineBox.Margin = new Thickness(0, 4, 0, 6);
        CombineBox.MaxWidth = 360;
        CombineBox.HorizontalAlignment = HorizontalAlignment.Left;
        CombineBox.SelectionChanged += (_, _) =>
        {
            if (CombineBox.SelectedValue is BannerCombine c)
            {
                Save(s => s.CombinedBanners = c);
            }
        };
        System.Windows.Automation.AutomationProperties.SetName(CombineBox, "When Several Show");
        Test.ToolTip = "Shows one banner of each source in the first group.";
        Content = new StackPanel
        {
            Children =
            {
                SettingsUi.Note("Banners you combine share one place and size. To combine some, open Edit Layout, drag a box around them and press \"Combine Banners\"."),
                new SettingHeading("When Several Show"),
                CombineBox,
                new SettingHeading("Combined Banners"),
                Rows,
                SettingsUi.Buttons(SettingsUi.Button("Edit Layout", editLayout, "Drag, combine or separate the banners over the game.")),
            },
        };
        Reload();
        Loaded += (_, _) => ShowGroups();
    }

    internal ComboBox CombineBox { get; }

    /// <summary>One row for each group.</summary>
    internal StackPanel Rows { get; } = new() { Margin = new Thickness(0, 4, 0, 6) };

    /// <summary>Lists the groups as they are now, here and on the sources' own cards.</summary>
    internal void ShowGroups()
    {
        var groups = _groups();
        Rows.Children.Clear();
        foreach (var group in groups)
        {
            var separate = SettingsUi.Button("Separate", () =>
            {
                _separate(group[0].Key);
                ShowGroups();
            }, "Each banner goes back to its own place and size.");
            separate.Margin = new Thickness(12, 0, 0, 0);
            Rows.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 2, 0, 2),
                Children =
                {
                    new TextBlock { Text = string.Join(" + ", group.Select(b => BannerSettingsCard.TitleOf(b.Kind))), VerticalAlignment = VerticalAlignment.Center },
                    separate,
                },
            });
        }
        if (groups.Count == 0)
        {
            Rows.Children.Add(SettingsUi.Note("None yet."));
        }
        Test.IsEnabled = groups.Count > 0;
        foreach (var card in _sources())
        {
            var group = groups.FirstOrDefault(g => g.Any(b => b.Kind == card.Kind));
            card.ShowCombined(
                group is null ? "" : string.Join(" and ", group.Where(b => b.Kind != card.Kind).Select(b => BannerSettingsCard.TitleOf(b.Kind))),
                followsOther: group is not null && group[0].Kind != card.Kind);
        }
    }

    protected override void Load(AlertSettings value) => CombineBox.SelectedValue = value.CombinedBanners;

    protected override void Describe(AlertSettings value)
    {
    }

    private static void ShowOneOfEach(IReadOnlyList<CombinedBanner>? group)
    {
        foreach (var banner in group ?? [])
        {
            banner.Service.Show(BannerSettingsCard.TestTextFor(banner.Kind));
        }
    }
}
