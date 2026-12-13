using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// The quickslot grid as the game shows it (a picture of each cell when the game can be captured): the player clicks
/// the skill's slot.
/// </summary>
internal sealed class SlotPickerWindow : Window
{
    private SlotPickerWindow(
        string skillName, int columns, IReadOnlyDictionary<QuickslotSlot, TemplateImageData>? pictures, QuickslotSlot? current)
    {
        Title = $"Pick the slot of \"{skillName}\"";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = columns };
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var slot = new QuickslotSlot(row, column);
                var button = new Button
                {
                    Width = 46,
                    Height = 46,
                    Margin = new Thickness(1),
                    Padding = new Thickness(0),
                    ToolTip = $"Row {row + 1}, column {column + 1}",
                    BorderBrush = slot == current ? Brushes.DodgerBlue : Brushes.Gray,
                    BorderThickness = new Thickness(slot == current ? 3 : 1),
                    Content = pictures is not null && pictures.TryGetValue(slot, out var picture)
                        ? new Image { Source = ToSource(picture), Width = 40, Height = 40 }
                        : $"{row + 1}-{column + 1}",
                };
                button.Click += (_, _) =>
                {
                    Picked = slot;
                    Close();
                };
                grid.Children.Add(button);
            }
        }

        Content = new StackPanel
        {
            Margin = new Thickness(12),
            Children =
            {
                new TextBlock
                {
                    Margin = new Thickness(0, 0, 0, 8),
                    Text = pictures is null
                        ? "The game couldn't be captured, so the slots are only numbered. The banner will have no icon."
                        : "Click the skill's slot. Its picture becomes the banner icon, so pick it while the skill is ready.",
                },
                grid,
            },
        };
    }

    public QuickslotSlot? Picked { get; private set; }

    /// <summary>Shows the picker (blocking). Returns the chosen slot and its picture, or null if closed.</summary>
    public static (QuickslotSlot Slot, TemplateImageData? Picture)? Pick(
        string skillName, int columns, IReadOnlyDictionary<QuickslotSlot, TemplateImageData>? pictures,
        QuickslotSlot? current, Window? owner)
    {
        var window = new SlotPickerWindow(skillName, columns, pictures, current) { Owner = owner };
        window.ShowDialog();
        return window.Picked is { } slot ? (slot, pictures?.GetValueOrDefault(slot)) : null;
    }

    private static BitmapSource ToSource(TemplateImageData image)
    {
        var source = BitmapSource.Create(
            image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Bgra.ToArray(), image.Width * 4);
        source.Freeze();
        return source;
    }
}
