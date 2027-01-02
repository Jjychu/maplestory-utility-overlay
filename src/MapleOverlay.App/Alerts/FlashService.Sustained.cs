using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Glows that stay up until ended. Their window is opened once and only its strength changes, so
/// nothing restarts. They are hidden while the game is unfocused and come back with it.
/// </summary>
internal sealed partial class FlashService
{
    /// <summary>How quickly a change of strength is taken up.</summary>
    private static readonly TimeSpan StrengthChange = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<string, Sustained> _sustained = new(StringComparer.Ordinal);

    private sealed class Sustained(ClientRect target, AlertColor color, GlowStyle? style, double strength, int? speed, bool playOnce)
    {
        /// <summary>Everything but the strength: a change of any of it needs a new window.</summary>
        public (ClientRect, AlertColor, GlowStyle?, int?, bool) Picture => (target, color, style, speed, playOnce);

        public ClientRect Target => target;

        public AlertColor Color => color;

        public GlowStyle? Style => style;

        public int? Speed => speed;

        public bool PlayOnce => playOnce;

        public double Strength { get; set; } = strength;

        public IGlowWindow? Window { get; set; }
    }

    public void Sustain(string tag, ClientRect target, AlertColor color, GlowStyle? style, double strength, int? speedPercent = null, bool playOnce = false) =>
        Guarded(() => Keep(tag, new Sustained(target, color, style, Math.Clamp(strength, 0, 1), speedPercent, playOnce)));

    public void EndSustained(string tag) => Guarded(() =>
    {
        if (_sustained.Remove(tag, out var ended) && ended.Window is { } window)
        {
            FadeAndClose(window);
        }
    });

    private void Guarded(Action action) => dispatcher.InvokeAsync(() =>
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"A lasting glow failed: {ex.Message}");
        }
    });

    private void Keep(string tag, Sustained wanted)
    {
        if (_sustained.TryGetValue(tag, out var kept))
        {
            if (kept.Picture == wanted.Picture && kept.Window is not null)
            {
                if (kept.Strength != wanted.Strength)
                {
                    kept.Strength = wanted.Strength;
                    Strengthen(kept);
                }
                return;
            }
            _sustained.Remove(tag);
            kept.Window?.Close();
        }
        _sustained[tag] = wanted;
        Raise(wanted);
    }

    private void Raise(Sustained glow)
    {
        var bounds = area();
        if (bounds.IsEmpty || !_focusGuard.IsGameFocused)
        {
            return;
        }
        var target = glow.Target;
        var current = settings.Get<AlertSettings>();
        var style = ResolveStyle(glow.Style, current);
        if (GlowLayout.For(bounds, target, style) is not { } layout)
        {
            return;
        }
        glow.Window = OpenIcon(style, glow.Color, layout, target, (glow.Speed ?? current.GlowSpeedPercent) / 100.0, glow.PlayOnce, stopFade: null);
        Track(glow.Window, b => GlowLayout.For(b, target, style)?.Bounds);
        Strengthen(glow);
    }

    private static void Strengthen(Sustained glow)
    {
        if (glow.Window is not { } window)
        {
            return;
        }
        var animation = new DoubleAnimation { To = glow.Strength, Duration = StrengthChange };
        Timeline.SetDesiredFrameRate(animation, AlertAnimations.FrameRate);
        window.Fade(animation);
    }

    private void PauseSustained()
    {
        foreach (var glow in _sustained.Values)
        {
            if (glow.Window is { } window)
            {
                glow.Window = null;
                FadeAndClose(window);
            }
        }
    }

    private void ResumeSustained()
    {
        foreach (var glow in _sustained.Values.Where(g => g.Window is null).ToList())
        {
            try
            {
                Raise(glow);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"A lasting glow failed: {ex.Message}");
            }
        }
    }

    private void ForgetSustained(IGlowWindow window)
    {
        foreach (var glow in _sustained.Values)
        {
            if (ReferenceEquals(glow.Window, window))
            {
                glow.Window = null;
            }
        }
    }
}
