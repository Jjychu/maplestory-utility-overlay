namespace MapleOverlay.Core.Alerts;

/// <summary>
/// One module's tagged glows and screen glows, shown through an <see cref="IFlashService"/> but remembered with when each
/// one ends, so they can be paused and resumed: <see cref="Pause"/> takes every glow still showing off the screen and
/// keeps the time it had left, and <see cref="Resume"/> shows each again for that time (a screen glow's motion starts
/// over). While paused, a new glow is kept for later with its whole length and a cancelled one is forgotten. Used while
/// the quickslot bar is hidden (a cutscene): a glow on a cell that isn't on screen means nothing, but it should still be
/// there when the bar comes back. Times are the caller's (event timestamps or the clock); nothing here reads a clock.
/// </summary>
public sealed class ResumableGlows
{
    /// <summary>Glows paused longer than this don't come back (the login screen, character select, a long cash shop visit).</summary>
    public static readonly TimeSpan ResumeLimit = TimeSpan.FromSeconds(30);

    private readonly Func<IFlashService?> _flash;
    private readonly Func<TimeSpan> _defaultLength;

    /// <summary>Each tag's glows, the first shown alone and the rest layered over it.</summary>
    private readonly Dictionary<string, List<GlowRecord>> _glows = new(StringComparer.Ordinal);

    /// <summary>The screen glows, likewise.</summary>
    private readonly List<BorderRecord> _borders = [];

    /// <param name="flash">The flash service to show glows with (null: none, nothing is shown).</param>
    /// <param name="defaultLength">How long a glow asked for without a length or tuning lasts (the Alerts page's length).</param>
    public ResumableGlows(Func<IFlashService?> flash, Func<TimeSpan> defaultLength)
    {
        _flash = flash ?? throw new ArgumentNullException(nameof(flash));
        _defaultLength = defaultLength ?? throw new ArgumentNullException(nameof(defaultLength));
    }

    /// <summary>Between <see cref="Pause"/> and <see cref="Resume"/>.</summary>
    public bool IsPaused => PausedAt is not null;

    /// <summary>When the glows were paused; null while they aren't.</summary>
    public TimeSpan? PausedAt { get; private set; }

    /// <summary>How a glow joins one already tagged the same.</summary>
    public enum Join
    {
        /// <summary>Replaces it (<see cref="IFlashService.Flash"/>).</summary>
        Replace,

        /// <summary>Leaves it running if it hasn't ended (<see cref="IFlashService.FlashOrKeep"/>).</summary>
        Keep,

        /// <summary>Shows over it (<see cref="IFlashService.FlashLayered"/>).</summary>
        Layer,
    }

    /// <summary>A glow, as <see cref="IFlashService.Flash"/>, started at <paramref name="now"/>.</summary>
    public void Flash(
        TimeSpan now, ClientRect target, AlertColor color, GlowStyle? style, string skillId, TimeSpan? length = null,
        GlowTuning? tuning = null, Join join = Join.Replace)
    {
        ArgumentNullException.ThrowIfNull(skillId);
        var total = length ?? (tuning is null ? _defaultLength() : TimeSpan.FromMilliseconds(tuning.Milliseconds));
        var record = new GlowRecord(target, color, style, tuning, PausedAt ?? now, total);
        if (!_glows.TryGetValue(skillId, out var list))
        {
            _glows[skillId] = list = [];
        }
        // A paused glow counts as still going until its time is up, as it will be once resumed.
        var going = list.Any(g => g.Left(PausedAt ?? now) > TimeSpan.Zero);
        if (join != Join.Keep || !going) // kept: the one going stays as it is
        {
            if (join != Join.Layer || !going)
            {
                list.Clear();
            }
            list.Add(record);
        }
        // The service is asked all the same: it knows best what is on screen.
        if (IsPaused || _flash() is not { } flash)
        {
            return;
        }
        switch (join)
        {
            case Join.Keep:
                flash.FlashOrKeep(target, color, style, skillId, length, tuning);
                break;
            case Join.Layer:
                flash.FlashLayered(target, color, style, skillId, length, tuning);
                break;
            default:
                flash.Flash(target, color, style, skillId, length, tuning);
                break;
        }
    }

    /// <summary>Ends the glows tagged <paramref name="skillId"/>, as <see cref="IFlashService.Cancel"/>; a paused one is forgotten.</summary>
    public void Cancel(string skillId)
    {
        ArgumentNullException.ThrowIfNull(skillId);
        _glows.Remove(skillId);
        if (!IsPaused)
        {
            _flash()?.Cancel(skillId);
        }
    }

    /// <summary>A screen glow, as <see cref="IFlashService.FlashBorder(AlertColor, double, TimeSpan, ScreenGlowLook)"/>, started at <paramref name="now"/>.</summary>
    public void FlashBorder(TimeSpan now, AlertColor color, double intensity, TimeSpan length, ScreenGlowLook look)
    {
        var at = PausedAt ?? now;
        var going = _borders.Any(b => b.Left(at) > TimeSpan.Zero);
        if (!look.KeepIfShowing || !going) // kept: the one going stays as it is
        {
            if (!look.Layer || !going)
            {
                _borders.Clear();
            }
            _borders.Add(new BorderRecord(color, intensity, look, at, length));
        }
        if (!IsPaused)
        {
            _flash()?.FlashBorder(color, intensity, length, look);
        }
    }

    /// <summary>Ends the screen glows, as <see cref="IFlashService.CancelBorder"/>; paused ones are forgotten.</summary>
    public void CancelBorder()
    {
        _borders.Clear();
        if (!IsPaused)
        {
            _flash()?.CancelBorder();
        }
    }

    /// <summary>
    /// Takes every glow still showing off the screen, keeping the time it has left. Nothing happens if already paused.
    /// Returns how many tags and screen glows were paused (for the log).
    /// </summary>
    public int Pause(TimeSpan now)
    {
        if (IsPaused)
        {
            return 0;
        }
        var paused = 0;
        var flash = _flash();
        foreach (var (id, list) in _glows.ToList())
        {
            if (list.All(g => g.Left(now) <= TimeSpan.Zero))
            {
                _glows.Remove(id); // ended on its own
                continue;
            }
            flash?.Cancel(id);
            paused++;
        }
        if (_borders.Any(b => b.Left(now) > TimeSpan.Zero))
        {
            flash?.CancelBorder();
            paused++;
        }
        else
        {
            _borders.Clear();
        }
        PausedAt = now;
        return paused;
    }

    /// <summary>
    /// Shows each paused glow again for the time it had left, layered as before; one with no time left stays gone.
    /// Nothing happens if not paused. To drop the glows instead (paused too long), call <see cref="Clear"/>. Returns how
    /// many tags and screen glows came back (for the log).
    /// </summary>
    public int Resume(TimeSpan now)
    {
        if (PausedAt is not { } pausedAt)
        {
            return 0;
        }
        var resumed = 0;
        PausedAt = null;
        var flash = _flash();
        foreach (var (id, list) in _glows.ToList())
        {
            var left = list.Select(g => (Glow: g, Left: g.Left(pausedAt))).Where(x => x.Left > TimeSpan.Zero).ToList();
            if (left.Count == 0)
            {
                _glows.Remove(id);
                continue;
            }
            list.Clear();
            resumed++;
            for (var i = 0; i < left.Count; i++)
            {
                var (glow, remaining) = left[i];
                list.Add(glow with { Start = now, Length = remaining });
                if (i == 0)
                {
                    flash?.Flash(glow.Target, glow.Color, glow.Style, id, remaining, glow.Tuning);
                }
                else
                {
                    flash?.FlashLayered(glow.Target, glow.Color, glow.Style, id, remaining, glow.Tuning);
                }
            }
        }
        var borders = _borders.Where(b => b.Left(pausedAt) > TimeSpan.Zero).Select(b => b.Rest(pausedAt, now)).ToList();
        _borders.Clear();
        for (var i = 0; i < borders.Count; i++)
        {
            var look = borders[i].Look with { KeepIfShowing = false, Layer = i > 0 };
            _borders.Add(borders[i] with { Look = look });
            flash?.FlashBorder(borders[i].Color, borders[i].Intensity, borders[i].Length, look);
        }
        return resumed + (borders.Count > 0 ? 1 : 0);
    }

    /// <summary>Forgets every glow without touching the screen and ends a pause (the caller has stopped them, or they were paused too long).</summary>
    public void Clear()
    {
        _glows.Clear();
        _borders.Clear();
        PausedAt = null;
    }

    private sealed record GlowRecord(ClientRect Target, AlertColor Color, GlowStyle? Style, GlowTuning? Tuning, TimeSpan Start, TimeSpan Length)
    {
        public TimeSpan Left(TimeSpan now) => Start + Length - now;
    }

    private sealed record BorderRecord(AlertColor Color, double Intensity, ScreenGlowLook Look, TimeSpan Start, TimeSpan Length)
    {
        /// <summary>Until the longer of its two layers ends.</summary>
        public TimeSpan Left(TimeSpan now) => Start + (Look.Second is { } second && second.Length > Length ? second.Length : Length) - now;

        /// <summary>What is left of it, each layer by itself: a layer that had run out is dropped.</summary>
        public BorderRecord Rest(TimeSpan pausedAt, TimeSpan now)
        {
            var elapsed = pausedAt - Start;
            var first = Length - elapsed;
            var second = Look.Second is { } s && s.Length > elapsed ? s with { Length = s.Length - elapsed } : null;
            return first > TimeSpan.Zero || second is null
                ? this with { Look = Look with { Second = second }, Start = now, Length = first }
                : new BorderRecord(second.Color, second.Intensity, second.Look, now, second.Length);
        }
    }
}
