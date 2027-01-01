using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace MapleOverlay.Features.Common;

/// <summary>A panel whose sliders write their setting a moment after they come to rest.</summary>
public interface IPendingChanges
{
    /// <summary>Writes what is still waiting now.</summary>
    void ApplyPending();
}

public static class PendingChanges
{
    /// <summary>Writes every change under <paramref name="root"/> that is still waiting, so that none comes in later.</summary>
    public static void Apply(DependencyObject root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (root is IPendingChanges panel)
        {
            panel.ApplyPending();
        }
        if (BindingOperations.GetBindingExpression(root, RangeBase.ValueProperty) is { IsDirty: true } waiting)
        {
            waiting.UpdateSource();
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().ToList())
        {
            Apply(child);
        }
    }
}
