using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.Common;

/// <summary>How the controls show a setting that differs between the things edited together (<see cref="IMixedValues"/>).</summary>
public static class MixedValue
{
    public const string Word = "Mixed";

    /// <summary>On a dropdown with nothing selected: it reads "Mixed" (the theme's template shows it).</summary>
    public static readonly DependencyProperty IsShownProperty = DependencyProperty.RegisterAttached(
        "IsShown", typeof(bool), typeof(MixedValue), new PropertyMetadata(false));

    public static bool GetIsShown(DependencyObject on) => (bool)(on ?? throw new ArgumentNullException(nameof(on))).GetValue(IsShownProperty);

    public static void SetIsShown(DependencyObject on, bool value) => (on ?? throw new ArgumentNullException(nameof(on))).SetValue(IsShownProperty, value);

    /// <summary>Whether <paramref name="property"/> of <paramref name="of"/> is mixed; never for something that stands for itself.</summary>
    public static bool Is(object? of, string property) => of is IMixedValues several && several.IsMixed(property);

    /// <summary>Marks the controls under <paramref name="root"/> that are bound to <paramref name="of"/>, by whether what they show is mixed.</summary>
    public static void Mark(DependencyObject root, IMixedValues of)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(of);
        bool Mixed(FrameworkElement control, DependencyProperty shown) =>
            ReferenceEquals(control.DataContext, of) && BindingOperations.GetBinding(control, shown)?.Path?.Path is { } path && of.IsMixed(path);

        foreach (var control in Under(root))
        {
            switch (control)
            {
                case NumberBox box when BindingOperations.IsDataBound(box, RangeBase.ValueProperty) && ReferenceEquals(box.DataContext, of):
                    box.IsMixed = Mixed(box, RangeBase.ValueProperty);
                    break;
                case ComboBox box when BindingOperations.IsDataBound(box, Selector.SelectedValueProperty):
                    SetIsShown(box, Mixed(box, Selector.SelectedValueProperty));
                    break;
                case SettingRow row when Under(row).OfType<ToggleButton>().Where(t => BindingOperations.IsDataBound(t, ToggleButton.IsCheckedProperty)).ToList() is { Count: > 0 } boxes:
                    row.IsMixed = boxes.Exists(t => Mixed(t, ToggleButton.IsCheckedProperty));
                    break;
            }
        }
    }

    private static IEnumerable<FrameworkElement> Under(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<FrameworkElement>())
        {
            yield return child;
            foreach (var deeper in Under(child))
            {
                yield return deeper;
            }
        }
    }
}

/// <summary>A check box for a setting that can be mixed (no tick and no empty box, but a dash): a click on it then turns it on.</summary>
public sealed class OnOffBox : CheckBox
{
    /// <summary>Looks like any other check box where it is given no style of its own.</summary>
    public OnOffBox() => SetResourceReference(StyleProperty, typeof(CheckBox));

    protected override void OnToggle()
    {
        if (IsChecked is null)
        {
            SetCurrentValue(IsCheckedProperty, (bool?)true);
        }
        else
        {
            base.OnToggle();
        }
    }
}
