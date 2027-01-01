using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.Common;

/// <summary>The parts of a skill or summon that can be copied to others. What makes it itself (its name, slot, icon) never is.</summary>
internal enum MatchPart
{
    Everything,
    Alerts,
    Glow,
    ScreenEffect,
}

/// <summary>The right-click menu that gives the selected ones the settings of the one under the pointer.</summary>
internal sealed class MatchMenu : Popup
{
    private readonly StackPanel _rows = new() { MinWidth = 190 };
    private readonly string _noun;
    private readonly string _alerts;

    public MatchMenu(string noun, string alerts)
    {
        (_noun, _alerts) = (noun, alerts);
        (Placement, StaysOpen, AllowsTransparency) = (PlacementMode.MousePoint, false, true);
        var card = new Border { Child = _rows, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4) };
        card.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        card.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
        card.SetResourceReference(TextElement.ForegroundProperty, "Theme.Text");
        Child = card;
    }

    /// <param name="others">Others are selected, which can take the settings; else every row is greyed out.</param>
    public void Open(bool others, Action<MatchPart> match)
    {
        _rows.Children.Clear();
        foreach (var (text, part, toolTip) in new[]
                 {
                     (others ? "Make Selected Match This" : $"Match This (Select Other {_noun} First)", MatchPart.Everything,
                         $"The selected {_noun.ToLowerInvariant()} get all of this one's settings. Their names, slots and icons stay."),
                     ("Match Alerts Only", MatchPart.Alerts, _alerts),
                     ("Match Glow Only", MatchPart.Glow, "The glow around the quickslot"),
                     ("Match Screen Effect Only", MatchPart.ScreenEffect, "The effect on the whole game screen"),
                 })
        {
            var row = new Button
            {
                Content = text, ToolTip = toolTip, IsEnabled = others,
                HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4, 8, 4),
            };
            row.SetResourceReference(StyleProperty, "Plain");
            row.Click += (_, _) =>
            {
                IsOpen = false;
                match(part);
            };
            _rows.Children.Add(row);
        }
        IsOpen = true;
    }
}

/// <summary>What the pages where several things can be selected share.</summary>
internal static class Selecting
{
    public static Button HeaderButton(string name, string text, string toolTip) =>
        new() { Name = name, Content = text, ToolTip = toolTip, Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 6, 0) };

    public static TextBlock Hint(string noun)
    {
        var hint = new TextBlock { Text = $"Click the {noun} to change together.", Margin = new Thickness(0, 8, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        return hint;
    }

    /// <summary>Esc ends the selection of <paramref name="page"/> and Ctrl+A selects all, unless something else comes first.</summary>
    public static void OnKey(UserControl page, MatchMenu menu, KeyEventArgs e, Action finish, Action all)
    {
        // What is being typed in, or has something open over the page, comes first.
        var inPopup = e.OriginalSource is Visual from && PresentationSource.FromVisual(from) != PresentationSource.FromVisual(page);
        if (!page.IsVisible || inPopup || e.OriginalSource is TextBox or ComboBox { IsDropDownOpen: true } || menu.IsOpen)
        {
            return;
        }
        if (e.Key == Key.Escape)
        {
            finish();
        }
        else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control)
        {
            all();
        }
        else
        {
            return;
        }
        e.Handled = true;
    }
}
