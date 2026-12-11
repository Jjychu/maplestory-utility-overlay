using MapleOverlay.Core.Alerts;

namespace MapleOverlay.TestSupport;

/// <summary>Records alert calls instead of showing anything.</summary>
public sealed class FakeAlertServices : IAlertServices, IBannerService, IFlashService, ISoundService
{
    public IBannerService Banner => this;

    public IFlashService Flash => this;

    public ISoundService Sound => this;

    public List<string> Banners { get; } = [];

    public int Flashes { get; private set; }

    public int Sounds { get; private set; }

    void IBannerService.Show(string text) => Banners.Add(text);

    void IFlashService.Flash() => Flashes++;

    void ISoundService.Play() => Sounds++;
}
