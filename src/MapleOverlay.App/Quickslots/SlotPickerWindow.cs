using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;

namespace MapleOverlay.App.Quickslots;

/// <summary>
/// The quickslot grid as the game shows it (a picture of each cell when the game can be captured). Adding skills, the
/// player picks any number of slots; changing one skill's slot, a click picks and closes. Slots other skills already
/// watch are dimmed and can't be picked.
/// </summary>
internal sealed class SlotPickerWindow : Window
{
    private readonly int _columns;
    private readonly string _instructions;
    private readonly IReadOnlySet<QuickslotSlot> _watched;
    private readonly QuickslotSlot? _current;
    private readonly bool _adding;
    private readonly int _room;
    private readonly IReadOnlyDictionary<QuickslotSlot, string> _looks;
    private readonly string _takenNote;
    private readonly UniformGrid _grid;
    private readonly TextBlock _hint;
    private readonly Button _add;
    private readonly List<QuickslotSlot> _selected = [];
    private IReadOnlyDictionary<QuickslotSlot, TemplateImageData>? _pictures;

    internal SlotPickerWindow(
        SlotPickRequest request, int columns, IReadOnlyDictionary<QuickslotSlot, TemplateImageData>? pictures,
        Func<Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?>>? retake = null)
    {
        (_columns, _pictures) = (columns, pictures);
        (_instructions, _watched, _current, _adding, _room) =
            (request.Hint, request.Taken, request.Current, request.Multiple, request.Room);
        _looks = request.Looks ?? new Dictionary<QuickslotSlot, string>();
        _takenNote = request.TakenNote ?? "already watched";
        Title = request.Title;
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
        _add = new Button { MinWidth = 100, Visibility = _adding ? Visibility.Visible : Visibility.Collapsed };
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
            ? "The game couldn't be captured, so the slots are only numbered. There will be no pictures."
            : _instructions;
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
        var look = slot != _current && _looks.TryGetValue(slot, out var main) ? main : null;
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
        if (look is not null)
        {
            // A slot with one skill: picking it adds the second one, as that skill's alternative look.
            content.Children.Add(new Border
            {
                Background = Theme.AccentColor.Brush,
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(3, 0, 3, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = "alt", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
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
            ToolTip = $"Row {slot.Row + 1}, column {slot.Column + 1}"
                + (taken ? $" ({_takenNote})" : look is not null ? $": alternative look of \"{look}\"" : ""),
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
            button.BorderBrush = Theme.AccentColor.Brush;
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
