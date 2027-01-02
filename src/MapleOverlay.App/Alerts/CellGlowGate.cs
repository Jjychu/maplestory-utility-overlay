using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Drops skill glows while the game can't be overlaid (minimized or closed). A tagged glow goes round a calibrated
/// cell of the game's client area, which is then nowhere on screen; the alert area's primary-monitor fallback would
/// draw it at a meaningless spot. Untagged glows (the Alerts page's "Test glow", a box made for that fallback) and
/// cancels always pass through.
/// </summary>
internal sealed class CellGlowGate(IFlashService inner, Func<bool> gameOnScreen) : IFlashService
{
    public void Flash(ClientRect target, AlertColor color, GlowStyle? style, string? skillId = null, TimeSpan? length = null, GlowTuning? tuning = null)
    {
        if (skillId is null || gameOnScreen())
        {
            inner.Flash(target, color, style, skillId, length, tuning);
        }
    }

    public void FlashOrKeep(ClientRect target, AlertColor color, GlowStyle? style, string skillId, TimeSpan? length = null, GlowTuning? tuning = null)
    {
        if (gameOnScreen())
        {
            inner.FlashOrKeep(target, color, style, skillId, length, tuning);
        }
    }

    public void FlashLayered(ClientRect target, AlertColor color, GlowStyle? style, string skillId, TimeSpan? length = null, GlowTuning? tuning = null)
    {
        if (gameOnScreen())
        {
            inner.FlashLayered(target, color, style, skillId, length, tuning);
        }
    }

    public void Cancel(string skillId) => inner.Cancel(skillId);

    public void FlashBorder(AlertColor color, double intensity, TimeSpan length)
    {
        if (gameOnScreen())
        {
            inner.FlashBorder(color, intensity, length);
        }
    }

    public void FlashBorder(AlertColor color, double intensity, TimeSpan length, ScreenGlowLook look)
    {
        if (gameOnScreen())
        {
            inner.FlashBorder(color, intensity, length, look);
        }
    }

    public void CancelBorder() => inner.CancelBorder();

    public void Sustain(string tag, ClientRect target, AlertColor color, GlowStyle? style, double strength, int? speedPercent = null, bool playOnce = false)
    {
        if (gameOnScreen())
        {
            inner.Sustain(tag, target, color, style, strength, speedPercent, playOnce);
        }
    }

    public void EndSustained(string tag) => inner.EndSustained(tag);
}
