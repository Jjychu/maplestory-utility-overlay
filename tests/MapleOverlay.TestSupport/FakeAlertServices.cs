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

    void IBannerService.Show(string text) => Banners.Add(text);

    /// <summary>The tag of every glow asked for, in the same order as <see cref="Glows"/> (null = untagged).</summary>
    public List<string?> GlowSkillIds { get; } = [];

    /// <summary>Every <see cref="IFlashService.Cancel"/> call, in order.</summary>
    public List<string> CancelledGlows { get; } = [];

    void IFlashService.Flash(ClientRect target, AlertColor color, GlowStyle? style, string? skillId)
    {
        Glows.Add((target, color));
        GlowStyles.Add(style);
        GlowSkillIds.Add(skillId);
    }

    void IFlashService.Cancel(string skillId) => CancelledGlows.Add(skillId);

    void ISoundService.Play() => Sounds++;
}
