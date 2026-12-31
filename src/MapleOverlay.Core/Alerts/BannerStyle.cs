namespace MapleOverlay.Core.Alerts;

/// <summary>How a banner is drawn. Saved by name.</summary>
public enum BannerStyle
{
    /// <summary>The dark rounded panel like the game's own notifier. The default.</summary>
    Classic,

    /// <summary>A dark band that fades out at both ends, between two thin bright lines.</summary>
    Ribbon,

    /// <summary>The ribbon with the band itself in the banner's colour.</summary>
    ColorRibbon,

    /// <summary>The ribbon with the icon on top of it, in the middle; taller than the others.</summary>
    CrestRibbon,

    /// <summary>A solid colour edge on the left, then a dark band that fades out to the right.</summary>
    SideFade,

    /// <summary>A big round icon in a coloured ring on a slim rounded bar.</summary>
    Medallion,

    /// <summary>Outlined text on a soft dark haze with one tapered line under it.</summary>
    Underline,

    /// <summary>A bright streak of light behind outlined text.</summary>
    LightStreak,

    /// <summary>A soft cloud of the banner's colour behind the text.</summary>
    ColorHaze,
}

/// <summary>Reads <see cref="BannerStyle"/> leniently: an unknown value loads as <see cref="BannerStyle.Classic"/>.</summary>
public sealed class LenientBannerStyleConverter() : LenientEnumConverter<BannerStyle>(BannerStyle.Classic);
