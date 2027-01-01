using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MapleOverlay.Features.Common;

/// <summary>Ties an alert tab's name to the fill box beside it: the name is muted while that box is off.</summary>
public static class TabSwitch
{
    public static readonly DependencyProperty BoxProperty = DependencyProperty.RegisterAttached(
        "Box", typeof(CheckBox), typeof(TabSwitch), new PropertyMetadata(null, OnBoxChanged));

    public static CheckBox? GetBox(DependencyObject tab) => (CheckBox?)tab.GetValue(BoxProperty);

    public static void SetBox(DependencyObject tab, CheckBox? box) => tab.SetValue(BoxProperty, box);

    private static void OnBoxChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Control tab || e.NewValue is not CheckBox box)
        {
            return;
        }
        void Show(object? sender, RoutedEventArgs args) =>
            tab.SetResourceReference(Control.ForegroundProperty, box.IsChecked == false ? "Theme.Muted" : "Theme.Text");
        box.AddHandler(ToggleButton.CheckedEvent, (RoutedEventHandler)Show);
        box.AddHandler(ToggleButton.UncheckedEvent, (RoutedEventHandler)Show);
        box.AddHandler(ToggleButton.IndeterminateEvent, (RoutedEventHandler)Show);
        Show(box, new RoutedEventArgs());
    }
}
