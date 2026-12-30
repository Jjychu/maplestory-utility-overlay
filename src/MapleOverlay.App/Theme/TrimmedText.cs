using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.App.Theme;

/// <summary>In every window: a text that ends in "…" for want of room is told in full when it is pointed at.</summary>
internal static class TrimmedText
{
    private static readonly DependencyProperty IsOursProperty = DependencyProperty.RegisterAttached("IsOurs", typeof(bool), typeof(TrimmedText));
    private static bool _registered;

    public static void Register()
    {
        if (_registered)
        {
            return;
        }
        _registered = true;
        EventManager.RegisterClassHandler(typeof(TextBlock), UIElement.MouseEnterEvent, new MouseEventHandler((sender, _) => Tell((TextBlock)sender)));
    }

    /// <summary>Gives a text its tooltip if it is cut short now, and takes it away once it isn't. One the text already has stays.</summary>
    internal static void Tell(TextBlock text)
    {
        var ours = (bool)text.GetValue(IsOursProperty);
        if (text.ToolTip is not null && !ours)
        {
            return;
        }
        if (IsCut(text))
        {
            // It hides the tooltip of what the text is in, a button for one, so that is told too.
            text.ToolTip = Around(text) is { } more && !more.Contains(text.Text, StringComparison.Ordinal) ? $"{text.Text}\n{more}" : text.Text;
            text.SetValue(IsOursProperty, true);
        }
        else if (ours)
        {
            text.ClearValue(FrameworkElement.ToolTipProperty);
            text.ClearValue(IsOursProperty);
        }
    }

    internal static bool IsCut(TextBlock text)
    {
        if (text.TextTrimming == TextTrimming.None || text.Text.Length == 0 || text.ActualWidth <= 0)
        {
            return false;
        }
        var whole = new FormattedText(
            text.Text, System.Globalization.CultureInfo.CurrentUICulture, text.FlowDirection,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black, null,
            TextOptions.GetTextFormattingMode(text), VisualTreeHelper.GetDpi(text).PixelsPerDip);
        var (width, height) = (text.ActualWidth - text.Padding.Left - text.Padding.Right, text.ActualHeight - text.Padding.Top - text.Padding.Bottom);
        if (text.TextWrapping == TextWrapping.NoWrap)
        {
            return whole.WidthIncludingTrailingWhitespace > width + 0.5;
        }
        whole.MaxTextWidth = Math.Max(1, width);
        return whole.Height > height + 1;
    }

    private static string? Around(DependencyObject text)
    {
        for (var at = VisualTreeHelper.GetParent(text); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement { ToolTip: { } tip })
            {
                return tip as string;
            }
        }
        return null;
    }
}
