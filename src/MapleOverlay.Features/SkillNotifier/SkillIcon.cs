using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>A skill's icon as captured from its slot: BGRA pixels, saved with the skill (base64 in the file).</summary>
public sealed class SkillIcon
{
    private const int MaxSide = 256;

    public int Width { get; set; }

    public int Height { get; set; }

    public byte[] Bgra { get; set; } = [];

    /// <summary>The icon as template data, or null if the saved values don't add up.</summary>
    public TemplateImageData? ToImage() =>
        Width is > 0 and <= MaxSide && Height is > 0 and <= MaxSide && Bgra is not null && Bgra.Length == Width * Height * 4
            ? new TemplateImageData(Width, Height, Bgra)
            : null;

    public static SkillIcon From(TemplateImageData image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new SkillIcon { Width = image.Width, Height = image.Height, Bgra = image.Bgra.ToArray() };
    }
}
