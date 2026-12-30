using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Menus in the app's theme, filled when they open, as what they offer follows what is shown.</summary>
internal static class Menus
{
    /// <summary>A right-click menu.</summary>
    public static void Add(FrameworkElement on, Func<IReadOnlyList<Control>> items)
    {
        var menu = New();
        on.ContextMenu = menu;
        on.ContextMenuOpening += (_, _) => Fill(menu, items());
    }

    /// <summary>For a button's click: opens a menu under it, or closes the one it opened.</summary>
    public static void Toggle(ButtonBase under, IReadOnlyList<Control> items)
    {
        var menu = New();
        Fill(menu, items);
        (menu.PlacementTarget, menu.Placement) = (under, PlacementMode.Bottom);
        OpenToggle.Toggle(under, menu);
    }

    // As a text block: a menu takes an underscore in a skill's name for a shortcut key.
    public static MenuItem Item(string text, Action does)
    {
        var item = new MenuItem { Header = new TextBlock { Text = text } };
        item.Click += (_, _) => does();
        return item;
    }

    private static ContextMenu New()
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(FrameworkElement.StyleProperty, "ThemedMenu");
        return menu;
    }

    private static void Fill(ContextMenu menu, IReadOnlyList<Control> items)
    {
        menu.Items.Clear();
        foreach (var item in items.SkipWhile(i => i is Separator))
        {
            menu.Items.Add(item);
        }
    }
}
