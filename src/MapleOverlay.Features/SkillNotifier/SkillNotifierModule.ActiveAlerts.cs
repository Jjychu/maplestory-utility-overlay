using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

// What is switched on, for the Home page.
public sealed partial class SkillNotifierModule : IActiveAlertSource
{
    public IReadOnlyList<ActiveAlert> ActiveAlerts =>
    [
        .. Settings.Skills.Concat(Settings.ReadyChecks).Where(s => s.Enabled)
            .Select(ActiveAlertOf).Where(a => a.Kinds != AlertKinds.None),
    ];

    private ActiveAlert ActiveAlertOf(WatchedSkill skill)
    {
        var burst = skill.IsReadyCheck;
        var countdown = burst && skill.CountdownSeconds > 0;
        var kinds = AlertKinds.None;
        if (skill.ShowBanner && (!burst || !skill.ReadyBannerOff || skill.BannerLeads.Count > 0 || countdown))
        {
            kinds |= AlertKinds.Banner;
        }
        var readySound = skill.PlaySound && !(burst && skill.ReadySoundOff) && skill.SoundVolume > 0;
        var warnSound = burst && skill.PlaySound && skill.SoundLeads.Count > 0 && skill.WarnSoundVolume > 0;
        var tickSound = countdown && skill.TickSound && skill.TickSoundVolume > 0;
        if (readySound || warnSound || tickSound)
        {
            kinds |= AlertKinds.Sound;
        }
        if (skill.Glow)
        {
            kinds |= AlertKinds.Glow;
        }
        if (skill.BorderGlow)
        {
            kinds |= AlertKinds.ScreenGlow;
        }

        var notes = new List<string>();
        if (burst ? Settings.BurstOnlyInBossFights : Settings.SkillsOnlyInBossFights)
        {
            notes.Add("boss fights");
        }
        else if (!burst && skill.BorderGlow && Settings.ScreenGlowOnlyInBossFights)
        {
            notes.Add("screen glow in boss fights");
        }
        if (!burst && skill.Glow && skill.GlowOnSkipOnly)
        {
            notes.Add("glow on skips");
        }
        if (!burst && skill.BorderGlow && skill.BorderOnSkipOnly)
        {
            notes.Add("screen glow on skips");
        }
        if (!burst && skill.BorderGlow && (skill.BorderInBurst || skill.BorderInMiniBurst))
        {
            notes.Add("screen glow in burst");
        }

        // A slot needs the bar set up and that column on it; a skill boxed during calibration needs its box.
        var ready = skill.Slot is { } slot
            ? _context?.Quickslots is { IsSetUp: true } bar && slot.Column < bar.Columns
            : !burst && CellOf(skill) is not null;
        return new ActiveAlert(skill.Name, kinds, string.Join(", ", notes), ready);
    }
}
