using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.BossBind;

// What is switched on, for the Home page.
public sealed partial class BossBindModule : IActiveAlertSource
{
    private readonly CalibratedIcons _calibrated = new();

    public IReadOnlyList<ActiveAlert> ActiveAlerts
    {
        get
        {
            var times = Settings.WarnSeconds.Concat(Settings.AlertAtEnd ? [0] : Array.Empty<int>()).ToList();
            var counts = Settings.CountdownSeconds > 0;
            var kinds = AlertKinds.None;
            if (Settings.ShowBanner && (counts || times.Any(t => !Settings.BannerOffTimes.Contains(t))))
            {
                kinds |= AlertKinds.Banner;
            }
            if ((Settings.PlaySound && Settings.SoundVolume > 0 && times.Any(t => !Settings.SoundOffTimes.Contains(t)))
                || (counts && Settings.TickSound && Settings.TickSoundVolume > 0))
            {
                kinds |= AlertKinds.Sound;
            }
            if (Settings.ScreenGlow && times.Count > 0)
            {
                kinds |= AlertKinds.ScreenGlow;
            }
            return kinds == AlertKinds.None
                ? []
                : [new ActiveAlert("Bind Ending", kinds, "", _calibrated.Has(_context?.TemplateImages, IconId))];
        }
    }
}
