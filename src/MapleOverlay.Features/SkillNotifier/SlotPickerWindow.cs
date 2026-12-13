using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>One slot the player picked, and its picture if the game could be captured.</summary>
internal sealed record PickedSlot(QuickslotSlot Slot, TemplateImageData? Picture);

/// <summary>
/// The quickslot grid as the game shows it (a picture of each cell when the game can be captured). Adding skills, the
/// player picks any number of slots; changing one skill's slot, a click picks and closes. Slots other skills already
/// watch are dimmed, ticked and can't be picked.
/// </summary>
internal sealed class SlotPickerWindow : Window
{
    private readonly int _columns;
    private readonly IReadOnlySet<QuickslotSlot> _watched;
    private readonly QuickslotSlot? _current;
    private readonly bool _adding;
    private readonly int _room;
    private readonly UniformGrid _grid;
    private readonly TextBlock _hint;
    private readonly Button _add;
    private readonly List<QuickslotSlot> _selected = [];
    private IReadOnlyDictionary<QuickslotSlot, TemplateImageData>? _pictures;

    internal SlotPickerWindow(
        string title, int columns, IReadOnlyDictionary<QuickslotSlot, TemplateImageData>? pictures,
        IReadOnlySet<QuickslotSlot> watched, QuickslotSlot? current, bool adding, int room,
        Func<Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?>>? retake = null)
    {
        (_columns, _pictures, _watched, _current, _adding, _room) = (columns, pictures, watched, current, adding, room);
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        SetResourceReference(StyleProperty, "DarkWindow");

        _grid = new UniformGrid { Rows = 2, Columns = columns };
        _hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), MaxWidth = Math.Max(300, columns * 48) };

        var again = new Button { Content = "Retake pictures", IsEnabled = retake is not null };
        again.Click += async (_, _) =>
        {
            again.IsEnabled = false;
            _pictures = await retake!();
            Draw();
            again.IsEnabled = true;
        };
        _add = new Button { MinWidth = 100, Visibility = adding ? Visibility.Visible : Visibility.Collapsed };
        _add.SetResourceReference(StyleProperty, "Primary");
        _add.Click += (_, _) =>
        {
            Picked = _selected.Select(Pick).ToList();
            Close();
        };
        DockPanel.SetDock(_add, Dock.Right);

        Content = new StackPanel
        {
            Margin = new Thickness(14),
            Children =
            {
                _hint,
                _grid,
                new DockPanel
                {
                    Margin = new Thickness(0, 12, 0, 0),
                    LastChildFill = false,
                    Children = { _add, again },
                },
            },
        };
        Draw();
    }

    /// <summary>What was picked; empty if the window was just closed.</summary>
    public IReadOnlyList<PickedSlot> Picked { get; private set; } = [];

    internal IReadOnlyList<Button> Cells => _grid.Children.OfType<Button>().ToList();

    private PickedSlot Pick(QuickslotSlot slot) => new(slot, _pictures?.GetValueOrDefault(slot));

    private void Draw()
    {
        _hint.Text = _pictures is null
            ? "The game couldn't be captured, so the slots are only numbered. The banner will have no icon."
            : (_adding ? "Click every skill you want to watch." : "Click the skill's slot.")
              + " The picture becomes the banner icon, so pick while the skill is ready.";
        _grid.Children.Clear();
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < _columns; column++)
            {
                _grid.Children.Add(Cell(new QuickslotSlot(row, column)));
            }
        }
        DescribeSelection();
    }

    private Button Cell(QuickslotSlot slot)
    {
        var taken = slot != _current && _watched.Contains(slot);
        var picture = _pictures is not null && _pictures.TryGetValue(slot, out var found) ? found : null;
        var content = new Grid { Width = 40, Height = 40 };
        content.Children.Add(picture is not null
            ? new Image { Source = SlotPictures.ToSource(picture), Opacity = taken ? 0.3 : 1 }
            : new TextBlock
            {
                Text = $"{slot.Row + 1}-{slot.Column + 1}",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = taken ? 0.3 : 1,
            });
        if (taken)
        {
            content.Children.Add(new TextBlock
            {
                Text = "✓",
                FontSize = 22,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        var button = new Button
        {
            Width = 46,
            Height = 46,
            Margin = new Thickness(1),
            Padding = new Thickness(0),
            IsEnabled = !taken,
            Tag = slot,
            ToolTip = $"Row {slot.Row + 1}, column {slot.Column + 1}" + (taken ? " (already watched)" : ""),
            Content = content,
        };
        Outline(button, slot);
        button.Click += (_, _) => Choose(slot, button);
        return button;
    }

    private void Choose(QuickslotSlot slot, Button button)
    {
        if (!_adding)
        {
            Picked = [Pick(slot)];
            Close();
            return;
        }
        if (!_selected.Remove(slot) && _selected.Count < _room)
        {
            _selected.Add(slot);
        }
        Outline(button, slot);
        DescribeSelection();
    }

    private void Outline(Button button, QuickslotSlot slot)
    {
        var on = slot == _current || _selected.Contains(slot);
        button.BorderThickness = new Thickness(on ? 3 : 1);
        if (on)
        {
            button.BorderBrush = new SolidColorBrush(Color.FromRgb(0xF2, 0x8C, 0x28));
        }
        else
        {
            button.ClearValue(Control.BorderBrushProperty);
        }
    }

    private void DescribeSelection()
    {
        _add.IsEnabled = _selected.Count > 0;
        _add.Content = _selected.Count == 1 ? "Add 1 skill" : $"Add {_selected.Count} skills";
    }
}

/// <summary>Turns captured slot pictures into WPF images.</summary>
internal static class SlotPictures
{
    public static BitmapSource ToSource(TemplateImageData image)
    {
        var source = BitmapSource.Create(
            image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Bgra.ToArray(), image.Width * 4);
        source.Freeze();
        return source;
    }
}

/// <summary>A saved <see cref="SkillIcon"/> as an image; nothing without one.</summary>
internal sealed class SkillIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is SkillIcon icon && icon.ToImage() is { } image ? SlotPictures.ToSource(image) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
