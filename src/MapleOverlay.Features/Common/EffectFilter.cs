using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Core.Alerts;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Leaves the <see cref="HiddenEffects"/> out of a dropdown of effects. The items stay in the list, only out of sight, so
/// the selection is never disturbed and the one in use still shows.
/// </summary>
public static class EffectFilter
{
    /// <summary>For XAML: a dropdown of quickslot glow styles.</summary>
    public static readonly DependencyProperty GlowStylesProperty = DependencyProperty.RegisterAttached(
        "GlowStyles", typeof(bool), typeof(EffectFilter), new PropertyMetadata(false, (d, e) =>
        {
            if (d is ComboBox combo && (bool)e.NewValue)
            {
                Attach(combo, IsHiddenStyle);
            }
        }));

    public static bool GetGlowStyles(DependencyObject target) => (bool)target.GetValue(GlowStylesProperty);

    public static void SetGlowStyles(DependencyObject target, bool value) => target.SetValue(GlowStylesProperty, value);

    public static void Attach(ComboBox combo, Func<object, bool> hidden)
    {
        void Apply()
        {
            foreach (var item in combo.Items)
            {
                if ((item as ComboBoxItem ?? combo.ItemContainerGenerator.ContainerFromItem(item) as ComboBoxItem) is { } box)
                {
                    box.Visibility = !Equals(item, combo.SelectedItem) && hidden(item) ? Visibility.Collapsed : Visibility.Visible;
                }
            }
        }
        combo.DropDownOpened += (_, _) => Apply();
        // A bound list makes its item boxes only as it first opens.
        combo.ItemContainerGenerator.StatusChanged += (_, _) =>
        {
            if (combo.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
            {
                Apply();
            }
        };
    }

    // The pages' lists hold their own option records; all of them name the style in "Value" ("" means the default).
    private static bool IsHiddenStyle(object item) =>
        item.GetType().GetProperty("Value")?.GetValue(item) is string name
        && Core.Alerts.GlowStyles.TryParse(name) is { } style && HiddenEffects.IsHidden(style);
}
