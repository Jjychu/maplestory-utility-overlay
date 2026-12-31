using MapleOverlay.Core;

namespace MapleOverlay.Features.Summons;

// What is switched on, for the Home page.
public sealed partial class SummonTimersModule : IActiveAlertSource
{
    public IReadOnlyList<ActiveAlert> ActiveAlerts =>
    [
        .. Settings.Summons.Where(s => s.Enabled).Select(ActiveAlertOf).Where(a => a.Kinds != AlertKinds.None),
    ];

    private ActiveAlert ActiveAlertOf(Summon summon)
    {
        var counts = summon.CountdownSeconds > 0;
        var kinds = AlertKinds.None;
        if (summon.ShowBanner && (counts || summon.WarnTimes.Any(t => !summon.BannerOff.Contains(t))))
        {
            kinds |= AlertKinds.Banner;
        }
        if ((summon.PlaySound && summon.SoundVolume > 0 && summon.WarnTimes.Any(t => !summon.SoundOff.Contains(t)))
            || (counts && summon.TickSound && summon.TickSoundVolume > 0))
        {
            kinds |= AlertKinds.Sound;
        }
        if (summon.Glow && summon.Slot is not null)
        {
            kinds |= AlertKinds.Glow;
        }
        if (summon.BorderGlow)
        {
            kinds |= AlertKinds.ScreenGlow;
        }
        // The warnings are read off the buff icon; the glow that waits for the skill goes by its slot alone.
        var onBar = summon.Slot is { } slot && _context?.Quickslots is { IsSetUp: true } bar && slot.Column < bar.Columns;
        var ready = IconOf(IconIdOf(summon)) is not null || (summon is { Glow: true, GlowWhenReady: true } && onBar);
        return new ActiveAlert(summon.Name, kinds, summon.WaitsForBossFight ? "boss fights" : "", ready);
    }
}
