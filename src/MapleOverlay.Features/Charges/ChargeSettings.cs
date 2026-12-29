using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Charges;

/// <summary>A picture of a quickslot cell as it is saved.</summary>
public sealed class ChargePicture
{
    public int Width { get; set; }

    public int Height { get; set; }

    public byte[] Bgra { get; set; } = [];

    public static ChargePicture? From(TemplateImageData? image) =>
        image is null ? null : new ChargePicture { Width = image.Width, Height = image.Height, Bgra = image.Bgra.ToArray() };

    public TemplateImageData? ToImage() =>
        Width > 0 && Height > 0 && Bgra.Length == Width * Height * 4 ? new TemplateImageData(Width, Height, Bgra) : null;
}

/// <summary>When a tracked skill counts as used, for recordings of fights.</summary>
public enum ChargeUse
{
    Never,
    AtNumber,
    BackToZero,
}

/// <summary>One skill whose count is shown: on a quickslot, or a buff whose icon is calibrated under <see cref="Id"/>.</summary>
public sealed class ChargeSkill
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public bool Enabled { get; set; } = true;

    /// <summary>The count is on screen only during boss fights.</summary>
    public bool BossFightsOnly { get; set; }

    public bool IsBuff { get; set; }

    public QuickslotSlot? Slot { get; set; }

    /// <summary>The quickslot cell as it looked when picked.</summary>
    public ChargePicture? Picture { get; set; }

    /// <summary>
    /// A cleaner icon the player boxed (no key label or number), shown instead. Kept here so it stays at every game size.
    /// </summary>
    public ChargePicture? CleanPicture { get; set; }

    /// <summary>No number on the icon is a count of 0. Off: it couldn't be read, and the last number stays.</summary>
    public bool NoNumberIsZero { get; set; }

    public ChargeUse UsedWhen { get; set; }

    /// <summary>The number for <see cref="ChargeUse.AtNumber"/>.</summary>
    public int UsedAt { get; set; } = ChargeAlert.DefaultNumber;

    public ChargeAlert Alert { get; set; } = new();

    /// <summary>The calibration id the cleaner icon is boxed under.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string CleanIconId => Id + "-clean";

    /// <summary>Turned on and there is somewhere to read it from.</summary>
    internal bool IsWatched => Enabled && (IsBuff || Slot is not null);
}

/// <summary>A character's tracked skills.</summary>
public sealed class ChargeCharacterSettings
{
    public List<ChargeSkill> Skills { get; set; } = [];
}

/// <summary>
/// Shared by all characters: the look of the counts, and the number of the next skill (so an id and its calibrated icon
/// are never given out twice).
/// </summary>
public sealed class ChargeSharedSettings
{
    public const int MinDigitSizePercent = 20;
    public const int MaxDigitSizePercent = 80;
    public const int DefaultDigitSizePercent = 45;

    private int _digitSizePercent = DefaultDigitSizePercent;
    private string _digitStyleId = DigitStyle.Classic.Id;
    private string _digitColorHex = DigitColor.Gold.Hex;

    public int NextNumber { get; set; } = 1;

    /// <summary>Digit height as a percentage of the icon's.</summary>
    public int DigitSizePercent
    {
        get => _digitSizePercent;
        set => _digitSizePercent = Math.Clamp(value, MinDigitSizePercent, MaxDigitSizePercent);
    }

    /// <summary>The shape of the digits, a <see cref="DigitStyle"/> id.</summary>
    public string DigitStyleId
    {
        get => _digitStyleId;
        set => _digitStyleId = DigitStyle.Find(value).Id;
    }

    /// <summary>The colour of the digits, <c>#RRGGBB</c>.</summary>
    public string DigitColorHex
    {
        get => _digitColorHex;
        set => _digitColorHex = DigitColor.Find(value).Hex;
    }

    /// <summary>The digit colours last picked in the colour picker, newest first.</summary>
    public List<string> RecentColors { get; set; } = [];
}
