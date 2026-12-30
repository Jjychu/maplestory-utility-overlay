using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What the graph calls a recorded id and which picture it has. The id of the boss's bind is null.</summary>
internal interface ISkillLooks
{
    /// <param name="fight">Its own saved names come first, so an old fight reads as it did then.</param>
    string Name(string? id, SavedFight fight);

    /// <summary>Null if there is none.</summary>
    ImageSource? Picture(string? id);

    /// <summary>The most common strong colour of its picture; white for a grey one, null without one.</summary>
    AlertColor? Color(string id) => null;

    /// <summary>Whether the icon of this burst's own buff is set up.</summary>
    bool HasBurstIcon(BurstKind kind) => false;
}

/// <summary>
/// Names from the fight, else what is set up now, else made from the id. Pictures from what is set up now, else the calibrated icons.
/// </summary>
/// <param name="find">What is set up now under an id, in any feature.</param>
internal sealed class SkillLooks(ITemplateImages? images, Func<string, WatchedItem?>? find = null, Func<BurstKind, bool>? burstIcons = null) : ISkillLooks
{
    private readonly Dictionary<string, ImageSource?> _pictures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AlertColor?> _colors = new(StringComparer.Ordinal);

    public bool HasBurstIcon(BurstKind kind) => burstIcons?.Invoke(kind) == true;

    public string Name(string? id, SavedFight fight) =>
        FixedName(id) ?? (id is not null && (fight.Names.GetValueOrDefault(id) ?? find?.Invoke(id)?.Name) is { Length: > 0 } name ? name : NameFromId(id));

    // The mini burst and the bursts' buffs can't be renamed: fights saved before their names changed show today's too.
    private static string? FixedName(string? id) => id is null ? null
        : BurstCooldowns.IsBurstBuff(id) ? NameFromId(id)
        : id is BurstCooldowns.MiniBurstId or RecordedSkill.MiniBurstId ? GraphText.Name(BurstKind.MiniBurst) : null;

    public ImageSource? Picture(string? id)
    {
        id ??= KnownIcons.BossBind;
        if (!_pictures.TryGetValue(id, out var picture))
        {
            _pictures[id] = picture = Image(id) is { } image ? ToBitmap(image) : null;
        }
        return picture;
    }

    public AlertColor? Color(string id)
    {
        if (!_colors.TryGetValue(id, out var color))
        {
            _colors[id] = color = IconColor.Of(Image(id));
        }
        return color;
    }

    private TemplateImageData? Image(string id) => (find?.Invoke(id)?.Picture ?? images?.Get(id)) is { Width: > 0, Height: > 0 } image ? image : null;

    /// <summary><c>skill-notifier-33</c> is "Skill 33", <c>summon-erda-shower</c> "Erda shower", <c>fatal</c> "Fatal".</summary>
    internal static string NameFromId(string? id)
    {
        if (id is null)
        {
            return "Bind";
        }
        if (BurstCooldowns.IsBurstBuff(id))
        {
            return BurstCooldowns.IsBuff(id, BurstCooldowns.BurstBuff) ? "Burst Buff" : "Mini Burst Buff";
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

/// <summary>Draws a skill's picture small, with slightly rounded corners.</summary>
internal static class SkillPicture
{
    public static void Draw(DrawingContext dc, Rect at, ImageSource picture)
    {
        dc.PushClip(new RectangleGeometry(at, 3, 3));
        dc.DrawImage(picture, at);
        dc.Pop();
    }
}
