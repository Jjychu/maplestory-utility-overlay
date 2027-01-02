using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.FightVideos;

/// <summary>A skill picked from a video's own quickslots.</summary>
internal sealed record VideoSkill(string Id, string Name, QuickslotSlot Slot, TemplateImage Picture, bool HasCharges = false, int MostCharges = RecordedSkill.AscentCharges);

/// <summary>An icon boxed on a picture of a video.</summary>
/// <param name="Box">Where it was, in the game's pixels; null for one taken from the calibration.</param>
internal sealed record VideoIcon(string Id, string Name, PixelRect? Box, TemplateImage? Picture);

/// <summary>
/// What the player set up on the pictures of a video. It is for reading videos only: the calibration used in play neither
/// takes anything from it nor is changed by it.
/// </summary>
internal sealed record OwnVideoSetup
{
    /// <summary>
    /// What the ids of other skills and buffs start with, so that a fight's are never taken for one set up for the game. They
    /// are in saved fights: never change them.
    /// </summary>
    public const string SkillPrefix = RecordedSkill.IdPrefix + "video-", BuffPrefix = RecordedBuff.IdPrefix + "video-";

    /// <summary>The buff icon of Ring of Restraint, which has a row of its own. It is in saved fights: never change it.</summary>
    public const string RingId = BuffPrefix + "ring";

    /// <summary>What the ring is called in fights: by this name their stats know it.</summary>
    public const string RingName = "Ring of Restraint";

    /// <summary>The skills with a row of their own. Their ids are in saved fights: never change them.</summary>
    public static IReadOnlyList<(string Id, string Name)> Named { get; } =
    [
        (DamageGraphModule.BurstSkillId, "Burst"), (DamageGraphModule.MiniBurstSkillId, "Mini Burst"),
        (RecordedSkill.OriginId, "Origin"), (RecordedSkill.AscentId, "Ascent"),
    ];

    public required string UiScale { get; init; }

    /// <summary>The game's size in the video; null until a picture was shown.</summary>
    public PixelSize? Size { get; init; }

    /// <summary>The bar as it was made out in the video, which the player may have corrected since.</summary>
    public QuickslotBarSetup? Found { get; init; }

    /// <summary>The quickslot bar; null while it is neither found nor set by hand.</summary>
    public QuickslotBarSetup? Bar { get; init; }

    public IReadOnlyList<VideoSkill> Skills { get; init; } = [];

    public IReadOnlyList<VideoIcon> Buffs { get; init; } = [];

    public VideoIcon? Bind { get; init; }

    /// <summary>Where buff icons show; null while not drawn.</summary>
    public PixelRect? BuffArea { get; init; }

    /// <summary>The panel of favorite buffs, for a player who has it on; null for none.</summary>
    public PixelRect? Favorites { get; init; }

    public bool HasArea => BuffArea is not null || Favorites is not null;

    /// <summary>What there is to look for, for the line beside the button; empty for nothing.</summary>
    public string Describe()
    {
        var buffs = !HasArea ? 0 : Buffs.Count(b => b.Picture is not null);
        string?[] parts =
        [
            Skills.Count switch { 0 => null, 1 => "1 skill", var n => $"{n} skills" },
            buffs switch { 0 => null, 1 => "1 buff", var n => $"{n} buffs" },
            Bind?.Picture is null ? null : "the bind",
        ];
        return string.Join(", ", parts.OfType<string>());
    }

    /// <summary>
    /// This setup for a video whose UI is drawn as <paramref name="layout"/>. With the same bar as then it holds as it is;
    /// with another one the skills would be elsewhere, so only the icons are kept.
    /// </summary>
    public OwnVideoSetup For(FightVideoLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return layout.Bar is null || (layout.Bar == Found && layout.UiScale == UiScale) ? this
            : layout.UiScale == UiScale ? this with { Bar = layout.Bar, Found = layout.Bar, Skills = layout.Bar == Bar ? Skills : [] }
            : new OwnVideoSetup { UiScale = layout.UiScale, Bar = layout.Bar, Found = layout.Bar };
    }

    /// <summary>What the reader looks for.</summary>
    public FightVideoSetup ToReading()
    {
        static bool IsBurst(string id) => id is DamageGraphModule.BurstSkillId or DamageGraphModule.MiniBurstSkillId;
        var buffs = !HasArea ? [] : Buffs.Where(b => b.Picture is not null).ToList();
        var ids = buffs.Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        var counted = Skills.Where(s => s.HasCharges).ToList();
        return new FightVideoSetup
        {
            Quickslots = [.. Skills.Where(s => !s.HasCharges).Select(s => new QuickslotWatch(s.Id, s.Slot, Icon: null, NoFlash: IsBurst(s.Id), RecordOnly: true))],
            Charges = [.. counted.Select(s => new ChargeWatch(s.Id, s.Slot, s.MostCharges))],
            OwnsCharge = id => counted.Exists(s => s.Id == id),
            Countdowns = new CountdownIcons(ids, ids.Contains),
            Features = [new WatchedFeature("Video", true, [.. Skills.Where(s => IsBurst(s.Id)).Select(s => new WatchedItem(s.Id, s.Name, s.Slot))])],
            Skills = [.. Skills.Where(s => !IsBurst(s.Id)).Select(s => new RecordedSkill { Id = s.Id, Name = s.Name, Slot = s.Slot, HasCharges = s.HasCharges, MostCharges = s.MostCharges })],
            Buffs = [.. buffs.Select(b => new RecordedBuff { Id = b.Id, Name = b.Name })],
            Icons = Profile(buffs),
            Pictures = Skills.Select(s => (s.Id, Picture: (TemplateImage?)s.Picture)).Concat(buffs.Append(Bind).OfType<VideoIcon>().Select(i => (i.Id, i.Picture)))
                .Where(p => p.Picture is not null).ToDictionary(p => p.Id, p => new TemplateImageData(p.Picture!.Width, p.Picture.Height, p.Picture.Pixels), StringComparer.Ordinal),
        };
    }

    // Never saved among the calibrations: only the reader of this video gets it.
    private CalibrationProfile? Profile(IReadOnlyList<VideoIcon> buffs)
    {
        if (Size is not { } size || (buffs.Count == 0 && Bind?.Picture is null))
        {
            return null;
        }
        var regions = new Dictionary<string, PixelRect>();
        // The detector can't do without the first one; which is which makes no difference to it.
        if ((BuffArea ?? Favorites) is { } area)
        {
            regions[KnownRegions.BuffBar] = area;
        }
        if (BuffArea is not null && Favorites is { } favorites)
        {
            regions[KnownRegions.BuffFavorites] = favorites;
        }
        string[] everywhere = [.. regions.Keys];
        IconTemplate Template(VideoIcon icon, string[] searched) =>
            new(icon.Id, icon.Name, searched, icon.Box ?? new PixelRect(0, 0, icon.Picture!.Width, icon.Picture.Height), icon.Picture!);
        var templates = buffs.Select(b => Template(b, everywhere)).ToList();
        if (Bind is { Picture: not null } bind)
        {
            templates.Add(Template(bind, []));
        }
        return new CalibrationProfile(new ProfileKey(size, UiScale), templates[0].Image.Size, regions, templates);
    }
}
