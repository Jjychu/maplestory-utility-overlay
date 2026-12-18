using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using MapleOverlay.App.Settings;

namespace MapleOverlay.App.Theme;

/// <summary>
/// Better dark's compact form of a slider row: where a slider sits in a row of "label, readout, slider" (every slider on the
/// settings pages), the compact window hides the slider and shows the readout as a small box; a click opens the slider in a
/// popup. The roomy window shows the real slider again. The slider itself is never replaced, so its bindings and handlers
/// keep working: the popup's slider is bound to it both ways.
/// </summary>
internal static class SliderBoxes
{

    private sealed class Box(Slider slider, DockPanel row, TextBlock readout)
    {
        public Border? Shown;

        public void Update()
        {
            var compact = AppTheme.Kind == ThemeKind.BetterDark && !SettingsLayout.GetIsRoomy(slider);
            if (compact && Shown is null)
            {
                Shown = Build();
                row.Children.Insert(Math.Max(0, row.Children.IndexOf(slider)), Shown);
            }
            if (Shown is null)
            {
                return; // roomy, and never compact: nothing was touched
            }
            // Only visibility changes after the box exists: the tree can't be edited while a window-wide property is changing.
            Shown.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            slider.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            readout.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }

        private Border Build()
        {
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            text.SetBinding(TextBlock.TextProperty, new Binding(nameof(TextBlock.Text)) { Source = readout });
            var box = new Border
            {
                Child = text,
                MinWidth = 72,
                Padding = new Thickness(10, 3, 10, 3),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Click to change",
            };
            box.SetResourceReference(Border.BackgroundProperty, "BetterDark.Button");
            box.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
            box.SetBinding(UIElement.IsEnabledProperty, new Binding(nameof(UIElement.IsEnabled)) { Source = slider });
            DockPanel.SetDock(box, Dock.Right);

            var twin = new Slider
            {
                Width = 220,
                Minimum = slider.Minimum,
                Maximum = slider.Maximum,
                TickFrequency = slider.TickFrequency,
                IsSnapToTickEnabled = slider.IsSnapToTickEnabled,
                SmallChange = slider.SmallChange,
                LargeChange = slider.LargeChange,
                Margin = new Thickness(6),
            };
            twin.SetBinding(RangeBase.ValueProperty, new Binding(nameof(RangeBase.Value)) { Source = slider, Mode = BindingMode.TwoWay });
            var label = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(6, 0, 6, 0) };
            label.SetBinding(TextBlock.TextProperty, new Binding(nameof(TextBlock.Text)) { Source = readout });
            var card = new Border { Padding = new Thickness(8), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = new StackPanel { Children = { label, twin } } };
            card.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
            card.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
            card.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
            var popup = new Popup { PlacementTarget = box, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = card };
            box.MouseLeftButtonUp += (_, _) => popup.IsOpen = !popup.IsOpen;
            return box;
        }
    }

    /// <summary>Set by Better dark's slider style: the slider is watched once it is in a window.</summary>
    public static readonly DependencyProperty WatchedProperty = DependencyProperty.RegisterAttached(
        "Watched", typeof(bool), typeof(SliderBoxes), new PropertyMetadata(false, OnWatchedChanged));

    public static bool GetWatched(DependencyObject element) => (bool)element.GetValue(WatchedProperty);

    public static void SetWatched(DependencyObject element, bool value) => element.SetValue(WatchedProperty, value);

    private static void OnWatchedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Slider slider && e.NewValue is true)
        {
            slider.Loaded += OnLoaded;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Slider slider || slider.Parent is not DockPanel row || AppTheme.Kind != ThemeKind.BetterDark)
        {
            return;
        }
        // The pattern of every slider row: the readout docked to the right, then the slider filling the rest.
        var readout = row.Children.OfType<TextBlock>().FirstOrDefault(t => DockPanel.GetDock(t) == Dock.Right);
        if (readout is null || row.Children.OfType<Slider>().Count() != 1 || State(slider) is not null)
        {
            if (State(slider) is { } known)
            {
                known.Update();
            }
            return;
        }
        var box = new Box(slider, row, readout);
        slider.SetValue(StateProperty, box);
        var descriptor = DependencyPropertyDescriptor.FromProperty(SettingsLayout.IsRoomyProperty, typeof(FrameworkElement));
        descriptor.AddValueChanged(slider, (_, _) => slider.Dispatcher.BeginInvoke(box.Update));
        box.Update();
    }

    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached("State", typeof(object), typeof(SliderBoxes));

    private static Box? State(Slider slider) => slider.GetValue(StateProperty) as Box;
}
