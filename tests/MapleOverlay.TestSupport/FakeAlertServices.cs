using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.TestSupport;

/// <summary>Records alert calls instead of showing anything.</summary>
public sealed class FakeAlertServices : IAlertServices, IBannerService, IFlashService, ISoundService
{
    public IBannerService Banner => this;

    public IFlashService Flash => this;

    public ISoundService Sound => this;

    public List<string> Banners { get; } = [];

    /// <summary>Every glow asked for: its target box and colour.</summary>
    public List<(ClientRect Target, AlertColor Color)> Glows { get; } = [];

    /// <summary>The style of every glow asked for, in the same order as <see cref="Glows"/> (null = the Alerts page's choice).</summary>
    public List<GlowStyle?> GlowStyles { get; } = [];

    public int Flashes => Glows.Count;

    public int Sounds { get; private set; }

    /// <summary>The icon of every banner shown, in the same order as <see cref="Banners"/> (null = text only).</summary>
    public List<TemplateImageData?> BannerIcons { get; } = [];

    /// <summary>The key of every banner shown, in the same order as <see cref="Banners"/> (null = untagged).</summary>
    public List<string?> BannerKeys { get; } = [];

    void IBannerService.Show(string text, TemplateImageData? icon, string? key)
    {
        Banners.Add(text);
        BannerIcons.Add(icon);
        BannerKeys.Add(key);
    }

    /// <summary>The tag of every glow asked for, in the same order as <see cref="Glows"/> (null = untagged).</summary>
    public List<string?> GlowSkillIds { get; } = [];

    /// <summary>Every <see cref="IFlashService.Cancel"/> call, in order.</summary>
    public List<string> CancelledGlows { get; } = [];

    /// <summary>The length asked for with every glow, in the same order as <see cref="Glows"/> (null = the Alerts page's length).</summary>
    public List<TimeSpan?> GlowLengths { get; } = [];

    /// <summary>The caller's own glow settings with every glow (null = the alert settings).</summary>
    public List<GlowTuning?> GlowTunings { get; } = [];

    public GlowTuning GlowDefaults { get; set; } = GlowTuning.From(new AlertSettings());

    public GlowStyle DefaultGlowStyle { get; set; } = Core.Alerts.GlowStyle.SoftGlow;

    void IFlashService.Flash(ClientRect target, AlertColor color, GlowStyle? style, string? skillId, TimeSpan? length, GlowTuning? tuning)
    {
        Glows.Add((target, color));
        GlowStyles.Add(style);
        GlowSkillIds.Add(skillId);
        GlowLengths.Add(length);
        GlowTunings.Add(tuning);
    }

    void IFlashService.Cancel(string skillId) => CancelledGlows.Add(skillId);

    /// <summary>Every screen border asked for.</summary>
    public List<(AlertColor Color, double Intensity, TimeSpan Length)> Borders { get; } = [];

    public int CancelledBorders { get; private set; }

    void IFlashService.FlashBorder(AlertColor color, double intensity, TimeSpan length) => Borders.Add((color, intensity, length));

    void IFlashService.CancelBorder() => CancelledBorders++;

    /// <summary>The file and volume of every sound, in order.</summary>
    public List<(string? File, double Volume)> PlayedSounds { get; } = [];

    void ISoundService.Play(string? file, double volume)
    {
        Sounds++;
        PlayedSounds.Add((file, volume));
    }
}
