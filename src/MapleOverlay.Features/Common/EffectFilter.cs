using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.Core.Alerts;
using ComboBox = System.Windows.Controls.ComboBox;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Lists a dropdown of effects under headings and leaves the <see cref="HiddenEffects"/> out of it. The items stay in the list, only out of sight, so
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
                Attach(combo, IsHiddenStyle, StyleGroup);
            }
        }));

    public static bool GetGlowStyles(DependencyObject target) => (bool)target.GetValue(GlowStylesProperty);

    public static void SetGlowStyles(DependencyObject target, bool value) => target.SetValue(GlowStylesProperty, value);

    /// <param name="group">The heading an item goes under; "" for none.</param>
    public static void Attach(ComboBox combo, Func<object, bool> hidden, Func<object, string> group)
    {
        combo.GroupStyle.Add(new GroupStyle { HeaderTemplate = Heading() });
        void Group()
        {
            // A bound list's view is shared between the dropdowns on it, so it is grouped once.
            if (!HiddenEffects.Grouped)
            {
                combo.Items.GroupDescriptions.Clear();
            }
            else if (combo.Items.GroupDescriptions.Count == 0)
            {
                combo.Items.GroupDescriptions.Add(new PropertyGroupDescription(null, new GroupName(group)));
            }
        }
        void Apply()
        {
            var headings = new Dictionary<GroupItem, bool>();
            foreach (var item in combo.Items)
            {
                if ((item as ComboBoxItem ?? combo.ItemContainerGenerator.ContainerFromItem(item) as ComboBoxItem) is { } box)
                {
                    var shown = Equals(item, combo.SelectedItem) || !hidden(item);
                    box.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
                    DependencyObject? parent = box;
                    while (parent is not null and not GroupItem)
                    {
                        parent = VisualTreeHelper.GetParent(parent);
                    }
                    if (parent is GroupItem heading)
                    {
                        headings[heading] = shown || headings.GetValueOrDefault(heading);
                    }
                }
            }
            // A heading with nothing left under it goes too.
            foreach (var (heading, any) in headings)
            {
                heading.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        combo.Loaded += (_, _) => Group();
        combo.DropDownOpened += (_, _) =>
        {
            Group();
            Apply();
            // The headings are there only once the list has been laid out.
            combo.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Apply);
        };
        // A bound list makes its item boxes only as it first opens.
        combo.ItemContainerGenerator.StatusChanged += (_, _) =>
        {
            if (combo.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
            {
                Apply();
            }
        };
    }

    private static DataTemplate Heading()
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(CollectionViewGroup.Name)));
        text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        text.SetValue(TextBlock.FontSizeProperty, 11.0);
        text.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 8, 8, 3));
        text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Accent");
        var template = new DataTemplate { VisualTree = text };
        var none = new DataTrigger { Binding = new System.Windows.Data.Binding(nameof(CollectionViewGroup.Name)), Value = "" };
        none.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "Text"));
        text.Name = "Text";
        template.Triggers.Add(none);
        return template;
    }

    private sealed class GroupName(Func<object, string> group) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => group(value);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private static string StyleGroup(object item) => StyleOf(item) is { } style ? Core.Alerts.GlowStyles.Group(style) : "";

    // The pages' lists hold their own option records; all of them name the style in "Value" ("" means the default).
    private static bool IsHiddenStyle(object item) => StyleOf(item) is { } style && HiddenEffects.IsHidden(style);

    private static GlowStyle? StyleOf(object item) =>
        item.GetType().GetProperty("Value")?.GetValue(item) is string name ? Core.Alerts.GlowStyles.TryParse(name) : null;
}
