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

    public int Flashes => Glows.Count;

    public int Sounds { get; private set; }

    void IBannerService.Show(string text) => Banners.Add(text);

    void IFlashService.Flash(ClientRect target, AlertColor color) => Glows.Add((target, color));

    void ISoundService.Play() => Sounds++;
}
