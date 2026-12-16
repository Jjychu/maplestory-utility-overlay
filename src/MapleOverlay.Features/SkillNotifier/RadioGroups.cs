using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.SkillNotifier;

internal static class RadioGroups
{
    /// <summary>
    /// Gives one copy of a page's detail its own radio groups. A group name is shared by every radio button of that
    /// name in the window, and the copies built for things selected earlier stay registered until they are collected:
    /// checking one radio then unchecked theirs too, which wrote into the old items through their bindings and set off
    /// more of the same, so that clicking through the items got slower and slower.
    /// </summary>
    public static void Scope(DependencyObject element, int copy)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element is RadioButton { GroupName: { Length: > 0 } name } radio)
        {
            radio.GroupName = $"{name}#{copy}";
        }
        foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
        {
            Scope(child, copy);
        }
    }
}
