using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MapleOverlay.Features.Common;

/// <summary>
/// "Edit layout" and "Banner defaults" on an alert page's Banner line. They show their words where those fit on the line,
/// and icons (with the same tooltips) where they don't, so the line never wraps.
/// </summary>
public sealed class BannerActions : StackPanel
{
    private const double Gap = 6;
    private const double ButtonChrome = 24; // a button's padding and border around its words

    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly Button _edit = Make("EditBannerButton", "Edit layout", "\uE7C2", "Edit layout: move and resize the banner");
    private readonly Button _defaults = Make("BannerDefaultsButton", "Banner defaults", "\uE713", "Banner defaults: how banners look and behave, on the Banners page (under App)");
    private bool _short;

    public BannerActions()
    {
        Orientation = Orientation.Horizontal;
        _defaults.Margin = new Thickness(Gap, 0, 0, 0);
        _edit.Click += (_, e) => EditLayout?.Invoke(this, e);
        _defaults.Click += (_, e) => Defaults?.Invoke(this, e);
        Children.Add(_edit);
        Children.Add(_defaults);
    }

    public event RoutedEventHandler? EditLayout;

    public event RoutedEventHandler? Defaults;

    /// <summary>The edit button's tooltip, where one banner is meant (burst and mini burst share theirs, say).</summary>
    public string EditToolTip
    {
        set => _edit.ToolTip = value;
    }

    internal bool ShowsIcons => _short;

    protected override Size MeasureOverride(Size constraint)
    {
        var words = WordsWidth(_edit) + WordsWidth(_defaults) + (2 * ButtonChrome) + Gap;
        var shorten = words > constraint.Width;
        if (shorten != _short)
        {
            _short = shorten;
            foreach (var button in new[] { _edit, _defaults })
            {
                var parts = (Parts)button.Tag;
                button.Content = shorten ? new TextBlock { Text = parts.Icon, FontFamily = Icons } : parts.Words;
            }
        }
        return base.MeasureOverride(constraint);
    }

    private double WordsWidth(Button button)
    {
        var typeface = new Typeface(button.FontFamily, button.FontStyle, button.FontWeight, button.FontStretch);
        return new FormattedText(
            ((Parts)button.Tag).Words, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, button.FontSize,
            Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip).Width;
    }

    private static Button Make(string name, string words, string icon, string toolTip)
    {
        var button = new Button { Name = name, Content = words, ToolTip = toolTip, Tag = new Parts(words, icon) };
        AutomationProperties.SetName(button, words);
        return button;
    }

    private sealed record Parts(string Words, string Icon);
}
