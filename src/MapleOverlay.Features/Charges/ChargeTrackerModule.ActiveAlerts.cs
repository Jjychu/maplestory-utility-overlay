using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Charges;

// What is switched on, for the Home page.
public sealed partial class ChargeTrackerModule : IActiveAlertSource
{
    private readonly CalibratedIcons _calibrated = new();

    public IReadOnlyList<ActiveAlert> ActiveAlerts =>
    [
        .. Skills.Where(s => s.IsWatched).Select(ActiveAlertOf).Where(a => a.Kinds != AlertKinds.None),
    ];

    private ActiveAlert ActiveAlertOf(ChargeSkill skill)
    {
        var alert = skill.Alert;
        var kinds = AlertKinds.None;
        if (alert.Banner)
        {
            kinds |= AlertKinds.Banner;
        }
        if (alert.Sound && alert.SoundVolume > 0)
        {
            kinds |= AlertKinds.Sound;
        }
        if (alert.Glow && (alert.GlowTracker || alert.GlowGame))
        {
            kinds |= AlertKinds.Glow;
        }
        var ready = skill.IsBuff
            ? _calibrated.Has(_context?.TemplateImages, skill.Id)
            : skill.Slot is { } slot && _context?.Quickslots is { IsSetUp: true } bar && slot.Column < bar.Columns;
        var note = $"at {alert.At}" + (skill.BossFightsOnly ? ", boss fights" : "");
        return new ActiveAlert(skill.Name, kinds, note, ready);
    }
}
