using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What the graph calls a recorded id and which picture it has. The id of the boss's bind is null.</summary>
internal interface ISkillLooks
{
    /// <param name="fight">Its own saved names come first, so an old fight reads as it did then.</param>
    string Name(string? id, SavedFight fight);

    /// <summary>Null if there is none: the graph then shows a coloured number.</summary>
    ImageSource? Picture(string? id);
}

/// <summary>
/// Names from the fight, else what is set up now, else made from the id. Pictures from what is set up now, else the calibrated icons.
/// </summary>
/// <param name="find">What is set up now under an id, in any feature.</param>
internal sealed class SkillLooks(ITemplateImages? images, Func<string, WatchedItem?>? find = null) : ISkillLooks
{
    private readonly Dictionary<string, ImageSource?> _pictures = new(StringComparer.Ordinal);

    public string Name(string? id, SavedFight fight) =>
        id is not null && (fight.Names.GetValueOrDefault(id) ?? find?.Invoke(id)?.Name) is { Length: > 0 } name ? name : NameFromId(id);

    public ImageSource? Picture(string? id)
    {
        id ??= KnownIcons.BossBind;
        if (!_pictures.TryGetValue(id, out var picture))
        {
            _pictures[id] = picture = (find?.Invoke(id)?.Picture ?? images?.Get(id)) is { Width: > 0, Height: > 0 } image ? ToBitmap(image) : null;
        }
        return picture;
    }

    /// <summary><c>skill-notifier-33</c> is "Skill 33", <c>summon-erda-shower</c> "Erda shower", <c>fatal</c> "Fatal".</summary>
    internal static string NameFromId(string? id)
    {
        if (id is null)
        {
            return "Bind";
        }
        var words = id.StartsWith("skill-notifier-", StringComparison.Ordinal) ? "skill-" + id["skill-notifier-".Length..] : id;
        if (words.StartsWith("summon-", StringComparison.Ordinal) && words.Length > 7 && !char.IsAsciiDigit(words[7]))
        {
            words = words[7..];
        }
        words = words.Replace('-', ' ').Trim();
        return words.Length == 0 ? "?" : char.ToUpperInvariant(words[0]) + words[1..];
    }

    private static BitmapSource ToBitmap(TemplateImageData image)
    {
        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Bgra.ToArray(), image.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}

/// <summary>A small round picture of a skill, or its number on a colour.</summary>
internal static class SkillBadge
{
    private static readonly Color[] Colors =
    [
        Rgb(0x39, 0x87, 0xE5), Rgb(0x19, 0x9E, 0x70), Rgb(0xD9, 0x59, 0x26), Rgb(0x90, 0x85, 0xE9),
        Rgb(0xC9, 0x85, 0x00), Rgb(0xD5, 0x51, 0x81), Rgb(0x00, 0x83, 0x00), Rgb(0xE6, 0x67, 0x67),
    ];

    /// <param name="number">Counted from 1; it also picks the colour.</param>
    /// <param name="ring">Drawn around it, so that it stands out from the line and its neighbours.</param>
    public static void Draw(DrawingContext dc, Point center, double size, ImageSource? picture, int number, Pen? ring, double pixelsPerDip)
    {
        var radius = (size / 2) - (ring is null ? 0 : ring.Thickness / 2);
        if (picture is not null)
        {
            var brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            dc.DrawEllipse(Brushes.Black, null, center, radius, radius);
            dc.DrawEllipse(brush, ring, center, radius, radius);
            return;
        }
        dc.DrawEllipse(new SolidColorBrush(Colors[(number - 1) % Colors.Length]), ring, center, radius, radius);
        var text = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size * 0.52, Brushes.White, pixelsPerDip);
        dc.DrawText(text, new Point(center.X - (text.Width / 2), center.Y - (text.Height / 2)));
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}

/// <summary>A <see cref="SkillBadge"/> as an element, for the skill buttons.</summary>
internal sealed class SkillBadgeElement(ImageSource? picture, int number, double size) : FrameworkElement
{
    protected override Size MeasureOverride(Size availableSize) => new(size, size);

    protected override void OnRender(DrawingContext drawingContext) =>
        SkillBadge.Draw(drawingContext, new Point(size / 2, size / 2), size, picture, number, null, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
