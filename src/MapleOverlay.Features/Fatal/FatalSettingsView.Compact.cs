using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.Fatal;

public partial class FatalSettingsView
{
    /// <summary>
    /// The one-card arrangement (both styles): one small card, the preview at the left with Show and the digit size beside it, then the
    /// sound under a thin rule with its "play at" tags. The same controls as the Normal page, only moved.
    /// </summary>
    private void ApplyCompact()
    {
        var root = (Panel)CardsGrid.Parent;
        var at = root.Children.IndexOf(CardsGrid);
        root.Children.Remove(CardsGrid);

        // The icon card's body: its heading and preview go to the left column, the rest stays for the right.
        IconBody.Children.Remove(IconHeading);
        IconBody.Children.Remove(PreviewBorder);
        IconCard.Child = null;
        var soundBody = (StackPanel)SoundCard.Child;
        SoundCard.Child = null;

        PreviewBorder.Height = 104;
        PreviewBorder.Width = 150;
        PreviewBorder.VerticalAlignment = VerticalAlignment.Top;
        PreviewBorder.Margin = new Thickness(0, 0, 14, 0);

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.Children.Add(PreviewBorder);
        Grid.SetColumn(IconBody, 1);
        IconBody.Margin = new Thickness(0);
        top.Children.Add(IconBody);
        if (IconBody.Children.Count > 0 && IconBody.Children[0] is TextBlock show)
        {
            show.Margin = new Thickness(0, 0, 0, 4);
        }

        var rule = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 10) };
        rule.SetResourceReference(Border.BackgroundProperty, "Theme.Line");

        var card = new Border();
        card.SetResourceReference(StyleProperty, "Card");
        card.Child = new StackPanel { Children = { top, rule, soundBody } };
        root.Children.Insert(at, card);
    }
}
