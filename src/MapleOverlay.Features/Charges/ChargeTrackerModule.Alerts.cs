using System.ComponentModel;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.Charges;

/// <summary>The banner, sound and glows of each tracked skill.</summary>
public sealed partial class ChargeTrackerModule
{
    private readonly Dictionary<string, (bool Reached, double Opacity)> _shown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ClientRect> _buffBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<ChargeAlert, PropertyChangedEventHandler> _watched = [];

    /// <summary>Saves the alert's changes and shows them at once.</summary>
    private void WatchAlerts()
    {
        foreach (var (alert, handler) in _watched)
        {
            alert.PropertyChanged -= handler;
        }
        _watched.Clear();
        foreach (var skill in Skills)
        {
            skill.Alert ??= new ChargeAlert();
            PropertyChangedEventHandler handler = (_, _) =>
            {
                OwnSection?.Set(_own);
                Saved?.Invoke(this, EventArgs.Empty);
                RefreshEffects(skill);
            };
            skill.Alert.PropertyChanged += handler;
            _watched[skill.Alert] = handler;
        }
    }

    /// <summary>A new count, or the game icon moved: fires what has just been reached and keeps the glows right.</summary>
    private void Evaluate(ChargeSkill skill)
    {
        if (Model(skill.Id).Count is not { } count || !Alerting(skill))
        {
            Forget(skill.Id);
            return;
        }
        var alert = skill.Alert;
        var was = _shown.GetValueOrDefault(skill.Id);
        var now = (Reached: alert.Reached(count), Opacity: alert.Opacity(count));
        _shown[skill.Id] = now;
        if (now.Reached && !was.Reached)
        {
            Announce(skill, count);
        }
        RefreshEffects(skill);
    }

    private bool Alerting(ChargeSkill skill) => IsRunning && skill.IsWatched && (_bossFight || !skill.BossFightsOnly);

    private void Announce(ChargeSkill skill, int count)
    {
        if (_context?.Alerts is not { } alerts)
        {
            return;
        }
        if (skill.Alert.Banner)
        {
            alerts.Banner.Show(count == 0 ? $"{skill.Name} is out" : $"{skill.Name}: {count}", IconOf(skill), skill.Id);
        }
        if (skill.Alert.Sound)
        {
            alerts.Sound.Play(skill.Alert.SoundPath, skill.Alert.SoundVolume);
        }
    }

    private static string[] Tags(string skillId) => [$"{skillId}:tracker", $"{skillId}:game"];

    /// <summary>Puts the glows up at the opacity the count calls for, or takes them down.</summary>
    private void RefreshEffects(ChargeSkill skill)
    {
        var opacity = _shown.TryGetValue(skill.Id, out var shown) && Alerting(skill) ? skill.Alert.Opacity(Model(skill.Id).Count ?? -1) : 0;
        if (shown.Opacity != opacity && _shown.ContainsKey(skill.Id))
        {
            _shown[skill.Id] = (shown.Reached, opacity);
        }
        Effects(skill, opacity);
    }

    private void Effects(ChargeSkill skill, double opacity)
    {
        if (_context?.Alerts is not { } alerts)
        {
            return;
        }
        var alert = skill.Alert;
        var tags = Tags(skill.Id);
        Glow(tags[0], alert.Glow && alert.GlowTracker && opacity > 0 ? TrackerBox(skill) : null);
        Glow(tags[1], alert.Glow && alert.GlowGame && opacity > 0 ? GameBox(skill) : null);
        void Glow(string tag, ClientRect? box)
        {
            if (box is { } at)
            {
                alerts.Flash.Sustain(tag, at, AlertColor.ParseOr(alert.GlowColor, AlertColor.DefaultGlow), alert.GlowStyle, opacity, alert.GlowSpeed, alert.GlowPlayOnce);
            }
            else
            {
                alerts.Flash.EndSustained(tag);
            }
        }
    }

    private ClientRect? TrackerBox(ChargeSkill skill) =>
        _views.TryGetValue(skill.Id, out var view) ? _context?.Actions.BoundsOf(view) : null;

    private ClientRect? GameBox(ChargeSkill skill) =>
        skill.IsBuff ? _buffBoxes.TryGetValue(skill.Id, out var box) ? box : null
        : skill.Slot is { } slot ? _context?.Quickslots.Cell(slot) : null;

    private void OnIconSeen(ChargeIconSeen seen)
    {
        if (Skills.FirstOrDefault(s => s.Id == seen.Id) is { } skill)
        {
            _buffBoxes[seen.Id] = seen.Box;
            RefreshEffects(skill);
        }
    }

    /// <summary>Ends a skill's glows; what it reaches next counts as new.</summary>
    private void Forget(string skillId)
    {
        if (_shown.Remove(skillId))
        {
            foreach (var tag in Tags(skillId))
            {
                _context?.Alerts?.Flash.EndSustained(tag);
            }
        }
    }

    private void EvaluateAll()
    {
        foreach (var id in _shown.Keys.Where(id => Skills.All(s => s.Id != id)).ToList())
        {
            Forget(id);
        }
        foreach (var skill in Skills)
        {
            Evaluate(skill);
        }
    }

    /// <summary>Everything the skill has switched on, at full strength, for three seconds: the settings page's Test button.</summary>
    public async Task Test(ChargeSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        // The settings window is in front, which hides the widgets, and one "only in boss fights" hides itself too.
        var shown = _context?.Actions.KeepWidgetsShown();
        var model = Model(skill.Id);
        model.IsVisible = true;
        Announce(skill, skill.Alert.At);
        Effects(skill, skill.Alert.ToPercent / 100.0);
        await Task.Delay(TimeSpan.FromSeconds(3));
        shown?.Dispose(); // first, so no glow is left where the widget was
        Apply(skill.Id, model);
        Effects(skill, _shown.GetValueOrDefault(skill.Id).Opacity); // back to what the count calls for
    }
}
