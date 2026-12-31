using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Fatal;

// What is switched on, for the Home page.
public sealed partial class FatalModule : IActiveAlertSource
{
    private readonly CalibratedIcons _calibrated = new();

    public IReadOnlyList<ActiveAlert> ActiveAlerts
    {
        get
        {
            if (!Settings.PlaySound || Settings.SoundVolume <= 0 || (!Settings.PlaySoundAtZero && Settings.LeadAlertSeconds.Count == 0))
            {
                return [];
            }
            var times = Settings.LeadAlertSeconds.Concat(Settings.PlaySoundAtZero ? [0] : Array.Empty<int>());
            return
            [
                new ActiveAlert("Countdown", AlertKinds.Sound, $"at {string.Join(", ", times)} s", _calibrated.Has(_context?.TemplateImages, FatalIconId)),
            ];
        }
    }
}
