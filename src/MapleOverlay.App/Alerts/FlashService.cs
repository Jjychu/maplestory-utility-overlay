using System.Diagnostics;
using MapleOverlay.Core.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>Where a glow window goes and how thick its ring is, in physical pixels.</summary>
/// <param name="Bounds">The glow window: the target box grown by <paramref name="Spread"/> on every side, on screen.</param>
/// <param name="Spread">How far the glow reaches outside the target box.</param>
/// <param name="Ring">Thickness of the solid coloured ring hugging the target box.</param>
internal readonly record struct GlowGeometry(PixelRect Bounds, int Spread, int Ring)
{
    /// <summary>How many real pixels there are to one of these: 1, except in a preview that is itself scaled with the display.</summary>
    public double Detail { get; init; } = 1;
}

/// <summary>Works out the glow around a box (pure arithmetic, so it is testable without windows).</summary>
internal static class GlowLayout
{
    public const int MinSpread = 8;
    public const int MaxSpread = 64;
    public const int MinRing = 2;
    public const int MaxRing = 8;
    /// <summary>How far Radiate reaches past the cell edge, as a share of the cell's shorter side. Tune here.</summary>
    public const double RadiateMarginShare = 0.3;
    public const int MinRadiateSpread = 6;
    public const int MaxRadiateSpread = 48;

    /// <summary>The styles kept tight round the cell (the margin is <see cref="RadiateMarginShare"/> of it): everything that is drawn as a halo, brackets, rings or sparks close to the icon.</summary>
    public static bool IsCompact(GlowStyle style) => style is GlowStyle.Radiate or GlowStyle.RadiateSquarePulse
        or GlowStyle.LockOn or GlowStyle.ShineSweep or GlowStyle.ThinRipples or GlowStyle.Sparkle
        or GlowStyle.RadarSweep or GlowStyle.ScanLine or GlowStyle.NeonFlicker or GlowStyle.ConfettiBurst or GlowStyle.FallingPetals or GlowStyle.Butterfly
        or GlowStyle.BladeCuts or GlowStyle.Constellation or GlowStyle.ConstellationDrift or GlowStyle.BladeFlurry or GlowStyle.SpeedLines;

    /// <summary>The styles whose slashes, sparks or shards fly further out (<see cref="Sketches.ReachShare"/> of the cell).</summary>
    public static bool ReachesOut(GlowStyle style) => style is GlowStyle.FrozenOver or GlowStyle.ClashingSteel or GlowStyle.Vortex
        or GlowStyle.ChaosBurst or GlowStyle.InkCircle or GlowStyle.CollapsingStar or GlowStyle.SpellCircle;

    public const int MaxReachSpread = 96;

    /// <summary>
    /// The glow for <paramref name="target"/> (client-area pixels) inside <paramref name="area"/> (the client area on
    /// screen). The glow reaches half the box's shorter side outside it (8-64 px), or for the Radiate styles
    /// (<see cref="GlowStyle.Radiate"/>, <see cref="GlowStyle.RadiateSquarePulse"/>),
    /// which are kept tight round the cell, <see cref="RadiateMarginShare"/> of it (6-48 px); the ring is a tenth of the
    /// side (2-8 px). Null for an empty box.
    /// </summary>
    public static GlowGeometry? For(PixelRect area, ClientRect target, GlowStyle style = GlowStyle.SoftGlow)
    {
        if (target.IsEmpty)
        {
            return null;
        }
        var side = Math.Min(target.Width, target.Height);
        var spread = ReachesOut(style)
            ? Math.Clamp((int)Math.Round(side * Sketches.ReachShare), MinRadiateSpread, MaxReachSpread)
            : IsCompact(style)
            ? Math.Clamp((int)Math.Round(side * RadiateMarginShare), MinRadiateSpread, MaxRadiateSpread)
            : Math.Clamp((int)Math.Round(side * 0.5), MinSpread, MaxSpread);
        var ring = Math.Clamp((int)Math.Round(side / 10.0), MinRing, MaxRing);
        var bounds = new PixelRect(
            area.X + target.X - spread, area.Y + target.Y - spread, target.Width + 2 * spread, target.Height + 2 * spread);
        return new GlowGeometry(bounds, spread, ring);
    }
}

/// <summary>When the glow is fully in and when it starts fading out, for a given total length.</summary>
internal readonly record struct GlowTimeline(TimeSpan FadeInEnd, TimeSpan FadeOutStart, TimeSpan Total)
{
    /// <summary>Fade-in length for a normal glow: quick, so it still catches the eye.</summary>
    public static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(150);

    /// <summary>Fade-out length for a normal glow: the glow lingers, then fades over this.</summary>
    public static readonly TimeSpan FadeOut = TimeSpan.FromMilliseconds(450);

    /// <summary>
    /// Fade in over 150 ms, hold at full strength, fade out over the last 450 ms. Glows too short for that
    /// (under 1 s) shrink both fades to 15 % and 40 % of the length, so there is always a hold.
    /// </summary>
    public static GlowTimeline For(TimeSpan total)
    {
        if (total <= TimeSpan.Zero)
        {
            total = TimeSpan.FromMilliseconds(1);
        }
        var fadeIn = TimeSpan.FromTicks(Math.Min(FadeIn.Ticks, (long)(total.Ticks * 0.15)));
        var fadeOut = TimeSpan.FromTicks(Math.Min(FadeOut.Ticks, (long)(total.Ticks * 0.4)));
        return new GlowTimeline(fadeIn, total - fadeOut, total);
    }
}

/// <summary>How many windows and entries <see cref="FlashService"/> holds (<see cref="FlashService.Holdings"/>).</summary>
internal readonly record struct FlashHoldings(int Glows, int Tagged, int LayeredSkills, int LayeredGlows, int ScreenGlows, int Followers);

/// <summary>
/// A coloured glow around a box of the game's client area (a watched skill's quickslot cell), like the Kanna skip
/// effect: a ring hugging the box with a soft halo that fades in quickly, lingers at the configured strength for
/// most of the configured length, then fades out (<see cref="GlowTimeline"/>). Each glow is its own click-through,
/// never-activated window (<see cref="IGlowWindow"/>: a still picture where the look allows it, which costs next to nothing to fade); a new glow on the same box (the same skill ready again) replaces and restarts it instead
/// of stacking, while glows on other boxes stay. Calls from other threads are marshalled to the UI thread. When the
/// game loses focus every glow fades out like a cancelled one, and a glow asked for while it is unfocused gets the
/// Alerts page's length (<see cref="GlowFocusGuard"/>).
/// </summary>
internal sealed partial class FlashService : IFlashService
{
    /// <summary>
    /// How quickly a cancelled glow fades away: the Alerts page's fade-out time (nearly at once by default, so it
    /// goes as soon as the skill is used).
    /// </summary>
    internal static TimeSpan GlowCancelFade(AlertSettings settings) => TimeSpan.FromMilliseconds(settings.GlowStopFadeMilliseconds);

    /// <summary>How quickly banners fade when the game loses focus (<see cref="BannerService.FocusLossFadeTime"/>).</summary>
    public static readonly TimeSpan CancelFade = TimeSpan.FromMilliseconds(150);

    private readonly Dictionary<ClientRect, IGlowWindow> _windows = [];
    /// <summary>Every screen glow showing: one, or more when a glow is layered over another.</summary>
    private readonly List<IGlowWindow> _borders = [];

    /// <summary>Glows layered over a skill's glow, by skill: ended with it.</summary>
    private readonly Dictionary<string, List<IGlowWindow>> _layered = new(StringComparer.Ordinal);
    /// <summary>How to place each showing glow window against the game's current area, so they follow it when it moves.</summary>
    private readonly Dictionary<IGlowWindow, Func<PixelRect, PixelRect?>> _followers = [];
    private readonly Dictionary<string, (ClientRect Target, IGlowWindow Window)> _tagged = new(StringComparer.Ordinal);
    private readonly ISettingsSection settings;
    private readonly Func<PixelRect> area;
    private readonly Dispatcher dispatcher;
    private readonly GlowFocusGuard _focusGuard;

    /// <param name="focus">Whether the game is focused (null: always counts as focused).</param>
    public FlashService(ISettingsSection settings, Func<PixelRect> area, Dispatcher dispatcher, IGameFocus? focus = null)
    {
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.area = area ?? throw new ArgumentNullException(nameof(area));
        this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _focusGuard = new GlowFocusGuard(focus, () => dispatcher.InvokeAsync(() =>
        {
            try
            {
                StopAllCore();
                PauseSustained();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Stopping the glows failed: {ex.Message}");
            }
        }), () => dispatcher.InvokeAsync(ResumeSustained));
    }

    /// <summary>What the service still holds on to, for tests: all zero once every glow and screen glow has closed.</summary>
    internal FlashHoldings Holdings => new(
        _windows.Count, _tagged.Count, _layered.Count, _layered.Values.Sum(l => l.Count), _borders.Count, _followers.Count);

    /// <summary>Shortest and longest glow a caller can ask for (<c>length</c>); the Alerts page's length is clamped by its own settings.</summary>
    public static readonly TimeSpan MinLength = TimeSpan.FromMilliseconds(100);

    /// <inheritdoc cref="MinLength"/>
    public static readonly TimeSpan MaxLength = TimeSpan.FromHours(1);

    public void Flash(ClientRect target, AlertColor color, GlowStyle? style, string? skillId = null, TimeSpan? length = null, GlowTuning? tuning = null)
    {
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                var perf = PerfProbe.Start();
                FlashCore(target, color, style, skillId, length, tuning);
                PerfProbe.Stop("glow.start", perf);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Glow failed: {ex.Message}");
            }
        });
    }

    /// <inheritdoc />
    public void FlashOrKeep(ClientRect target, AlertColor color, GlowStyle? style, string skillId, TimeSpan? length = null, GlowTuning? tuning = null)
    {
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                if (IsShowing(skillId))
                {
                    return;
                }
                var perf = PerfProbe.Start();
                FlashCore(target, color, style, skillId, length, tuning);
                PerfProbe.Stop("glow.start", perf);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Glow failed: {ex.Message}");
            }
        });
    }

    /// <summary>A glow tagged <paramref name="skillId"/> is up on screen.</summary>
    private bool IsShowing(string skillId) =>
        _tagged.TryGetValue(skillId, out var tagged)
        && _windows.TryGetValue(tagged.Target, out var shown) && ReferenceEquals(shown, tagged.Window) && shown.IsVisible;

    /// <inheritdoc />
    public void FlashLayered(ClientRect target, AlertColor color, GlowStyle? style, string skillId, TimeSpan? length = null, GlowTuning? tuning = null)
    {
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                var perf = PerfProbe.Start();
                FlashCore(target, color, style, skillId, length, tuning, layered: true);
                PerfProbe.Stop("glow.start", perf);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Glow failed: {ex.Message}");
            }
        });
    }

    public void Cancel(string skillId)
    {
        ArgumentNullException.ThrowIfNull(skillId);
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                var perf = PerfProbe.Start();
                CancelCore(skillId);
                PerfProbe.Stop("glow.stop", perf);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Stopping a glow failed: {ex.Message}");
            }
        });
    }

    public void FlashBorder(AlertColor color, double intensity, TimeSpan length) =>
        FlashBorder(color, intensity, length, default);

    /// <summary>A screen effect has just started (on the UI thread): a timeline showing that layer moves its line along.</summary>
    internal static event Action<AlertColor, ScreenGlowPattern>? BorderShown;

    public void FlashBorder(AlertColor color, double intensity, TimeSpan length, ScreenGlowLook look)
    {
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                BorderShown?.Invoke(color, look.Pattern);
                var perf = PerfProbe.Start();
                FlashBorderCore(color, intensity, length, look);
                PerfProbe.Stop("screen-glow.start", perf);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Screen border flash failed: {ex.Message}");
            }
        });
    }

    public void CancelBorder()
    {
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                var perf = PerfProbe.Start();
                CancelBorderCore();
                PerfProbe.Stop("screen-glow.stop", perf);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Stopping the screen border failed: {ex.Message}");
            }
        });
    }

    /// <summary>The game window moved or resized: the showing glows and screen border move with it.</summary>
    public void AreaChanged()
    {
        dispatcher.InvokeAsync(() =>
        {
            var bounds = area();
            if (bounds.IsEmpty)
            {
                return;
            }
            foreach (var (window, place) in _followers.ToList())
            {
                if (place(bounds) is { } rect)
                {
                    window.PlaceInPixels(rect);
                }
            }
        });
    }

    /// <summary>
    /// Has the glow window follow the game's area while it is open, and drops everything held for it when it closes,
    /// however it was closed (ran out, stopped, replaced).
    /// </summary>
    private void Track(IGlowWindow window, Func<PixelRect, PixelRect?> place)
    {
        _followers[window] = place;
        window.Closed += (_, _) => Forget(window);
    }

    private void Forget(IGlowWindow window)
    {
        ForgetSustained(window);
        _followers.Remove(window);
        _borders.Remove(window);
        foreach (var target in _windows.Where(p => ReferenceEquals(p.Value, window)).Select(p => p.Key).ToList())
        {
            _windows.Remove(target);
        }
        foreach (var skill in _tagged.Where(p => ReferenceEquals(p.Value.Window, window)).Select(p => p.Key).ToList())
        {
            _tagged.Remove(skill);
        }
        foreach (var (skill, extra) in _layered.ToList())
        {
            extra.Remove(window);
            if (extra.Count == 0)
            {
                _layered.Remove(skill);
            }
        }
    }

    private void FlashBorderCore(AlertColor color, double intensity, TimeSpan length, ScreenGlowLook look)
    {
        if (look.KeepIfShowing && _borders.Any(b => b.IsVisible))
        {
            return; // the early warning's screen glow goes on into the ready alert
        }
        if (!look.Layer)
        {
            foreach (var old in _borders.ToList())
            {
                old.Close();
            }
        }
        var bounds = area();
        if (bounds.IsEmpty)
        {
            return;
        }
        List<(AlertColor Color, double Intensity, TimeSpan Length, ScreenGlowLook Look)> layers = [(color, intensity, length, look)];
        for (var next = look.Second; next is not null; next = next.Look.Second)
        {
            layers.Add((next.Color, next.Intensity, next.Length, next.Look));
        }
        // Each goes over those opened before it.
        foreach (var layer in layers.OrderBy(l => ScreenGlowLimits.DrawOrder(l.Look.Pattern)))
        {
            ShowBorder(bounds, layer.Color, layer.Intensity, layer.Length, layer.Look);
        }
    }

    private void ShowBorder(PixelRect bounds, AlertColor color, double intensity, TimeSpan length, ScreenGlowLook look)
    {
        // Its own fade is how fast it goes if the skill is used.
        var window = Composed(bounds, color, look) ?? Open(bounds, ScreenBorder.IsStill(look.Pattern), _ => ScreenBorder.Build(color, look.Pattern, look.BarPercent, look.Repeat, look.PatternSpeed, look.Corners, look.SizePercent, look.Sides, look.Area), look.FadeMilliseconds);
        _borders.Add(window);
        Track(window, b => b);
        var animation = ScreenBorder.Animation(Math.Clamp(intensity, 0.1, 1), ResolveLength(length, settings.Get<AlertSettings>()), look);
        animation.Completed += (_, _) =>
        {
            if (_borders.Remove(window))
            {
                window.Close();
            }
        };
        window.Fade(animation);
    }

    /// <summary>Off, WPF draws every moving glow (to measure one against the other).</summary>
    internal static bool UseComposition { get; set; } = true;

    private static bool _compositionFailed;

    /// <summary>
    /// Opens and closes a glow that Windows moves, out of sight, so the first real one doesn't wait for its graphics device (about 0.2 s). On the UI thread.
    /// </summary>
    internal static void WarmUp() =>
        Composed(new PixelRect(-32000, -32000, 64, 64), new AlertColor(255, 255, 255), new ScreenGlowLook(ScreenGlowPattern.Rain))?.Close();

    /// <summary>A screen glow that Windows moves, or null if its look has to be drawn by WPF, or Windows can't show it.</summary>
    /// <param name="make">Makes the look instead of <see cref="ScreenBorder.Composed"/> (for tests).</param>
    internal static CompositionGlowWindow? Composed(
        PixelRect bounds, AlertColor color, ScreenGlowLook look, Func<CompositionStage, PixelRect, CompositionLook>? make = null)
    {
        return Composed(bounds, make ?? ScreenBorder.Composed(color, look.Pattern, look.Repeat, look.PatternSpeed, look.Corners, look.BarPercent, look.Area), look.FadeMilliseconds, look.Choppy);
    }

    /// <summary>A glow round an icon: moved by Windows if its look can be, else a still picture or drawn by WPF.</summary>
    private static IGlowWindow OpenIcon(GlowStyle style, AlertColor color, GlowGeometry glow, ClientRect target, double speed, bool once, int? stopFade) =>
        Composed(glow.Bounds, GlowVisuals.Composed(style, color, glow, target, speed, once), stopFade)
        ?? Open(glow.Bounds, IsStill(style), scale => BuildVisual(style, color, glow, target, scale, speed, once), stopFade);

    private static CompositionGlowWindow? Composed(PixelRect bounds, Func<CompositionStage, PixelRect, CompositionLook>? build, int? stopFade, bool choppy = false)
    {
        if (!UseComposition || build is null)
        {
            return null;
        }
        for (var again = false; ; again = true)
        {
            var start = PerfProbe.Start();
            try
            {
                var window = new CompositionGlowWindow(bounds, build, choppy) { StopFadeMilliseconds = stopFade };
                PerfProbe.Stop("glow.window-create-show", start);
                return window;
            }
            catch (Exception ex)
            {
                CompositionStage.Drop(); // its graphics device may be gone: a new one may work
                if (!again)
                {
                    continue;
                }
                if (!_compositionFailed)
                {
                    _compositionFailed = true;
                    Trace.TraceWarning($"Windows could not show a moving glow, so WPF draws them: {ex.Message}");
                }
                return null;
            }
        }
    }

    private void CancelBorderCore()
    {
        var borders = _borders.ToList();
        _borders.Clear();
        foreach (var border in borders)
        {
            FadeAndClose(border);
        }
    }

    /// <summary>
    /// Fades the glow tagged <paramref name="skillId"/> out over <see cref="GlowCancelFade"/> from wherever it is, then
    /// closes it. It leaves the box's slot at once, so a new glow there isn't affected. The glows layered over it end
    /// too, also when it has already gone itself (ran out, or another skill took the box).
    /// </summary>
    private void CancelCore(string skillId)
    {
        if (_tagged.Remove(skillId, out var tagged)
            && _windows.TryGetValue(tagged.Target, out var shown) && ReferenceEquals(shown, tagged.Window))
        {
            _windows.Remove(tagged.Target);
            FadeAndClose(tagged.Window);
        }
        EndLayered(skillId);
    }

    /// <summary>Fades out the glows layered over <paramref name="skillId"/>'s.</summary>
    private void EndLayered(string skillId)
    {
        if (_layered.Remove(skillId, out var extra))
        {
            foreach (var window in extra)
            {
                FadeAndClose(window);
            }
        }
    }

    /// <summary>The game lost focus: every glow, tagged or not, fades out over <see cref="GlowCancelFade"/>.</summary>
    private void StopAllCore()
    {
        var windows = _windows.Values.ToList();
        _windows.Clear();
        _tagged.Clear();
        foreach (var window in windows)
        {
            FadeAndClose(window);
        }
        foreach (var skill in _layered.Keys.ToList())
        {
            EndLayered(skill);
        }
        CancelBorderCore();
    }

    private void FadeAndClose(IGlowWindow window)
    {
        // A glow with its own settings carries its fade; the others follow the current setting.
        var duration = window.StopFadeMilliseconds is { } own ? TimeSpan.FromMilliseconds(own) : GlowCancelFade(settings.Get<AlertSettings>());
        if (duration <= TimeSpan.Zero)
        {
            window.Close();
            return;
        }
        var fade = new DoubleAnimation { To = 0, Duration = duration };
        fade.Completed += (_, _) => window.Close();
        window.Fade(fade);
    }

    /// <summary>
    /// Opens a glow's window at <paramref name="bounds"/>, not to be seen until <see cref="IGlowWindow.Fade"/> brings it up.
    /// A <paramref name="still"/> look (nothing in it moves) becomes a <see cref="StillGlowWindow"/>; if Windows won't
    /// take its picture, and for all other looks, WPF draws it.
    /// </summary>
    /// <param name="build">Makes the look, for a screen of this many pixels per unit.</param>
    private static IGlowWindow Open(PixelRect bounds, bool still, Func<double, FrameworkElement> build, int? stopFade)
    {
        var start = PerfProbe.Start();
        if (still)
        {
            try
            {
                var picture = new StillGlowWindow(bounds, build) { StopFadeMilliseconds = stopFade };
                PerfProbe.Stop("glow.window-create-show", start);
                return picture;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"A glow could not be shown as a picture, so WPF draws it: {ex.Message}");
            }
        }
        var root = new Grid { Opacity = 0 };
        var window = new LiveGlowWindow { Content = root, StopFadeMilliseconds = stopFade };
        window.PlaceInPixels(bounds);
        window.Show();
        window.PlaceInPixels(bounds); // again after Show, in case the DPI change resized it
        PerfProbe.Stop("glow.window-create-show", start);
        var visualStart = PerfProbe.Start();
        root.Children.Add(build(window.PixelScale is > 0 and var s && double.IsFinite(s) ? s : 1));
        PerfProbe.Stop("glow.build-visual", visualStart);
        return window;
    }

    /// <summary>The glow's total length: the caller's (clamped to <see cref="MinLength"/>-<see cref="MaxLength"/>), else the Alerts page's.</summary>
    internal static TimeSpan ResolveLength(TimeSpan? requested, AlertSettings settings) =>
        requested is { } length
            ? TimeSpan.FromTicks(Math.Clamp(length.Ticks, MinLength.Ticks, MaxLength.Ticks))
            : TimeSpan.FromMilliseconds(settings.FlashMilliseconds);

    private void FlashCore(ClientRect target, AlertColor color, GlowStyle? requested, string? skillId, TimeSpan? length, GlowTuning? tuning, bool layered = false)
    {
        if (!layered && _windows.Remove(target, out var previous))
        {
            previous.Close();
        }
        // The same skill glowing somewhere else (its cell was boxed again) loses its old glow: one glow per skill.
        if (!layered && skillId is not null && _tagged.Remove(skillId, out var old)
            && _windows.TryGetValue(old.Target, out var shown) && ReferenceEquals(shown, old.Window))
        {
            _windows.Remove(old.Target);
            old.Window.Close();
        }
        var current = settings.Get<AlertSettings>();
        var style = ResolveStyle(requested, current);
        var bounds = area();
        if (bounds.IsEmpty || GlowLayout.For(bounds, target, style) is not { } glow)
        {
            return;
        }

        var speed = (tuning?.SpeedPercent ?? current.GlowSpeedPercent) / 100.0;
        var window = OpenIcon(style, color, glow, target, speed, tuning?.PlayOnce == true, tuning?.StopFadeMilliseconds);
        Track(window, b => GlowLayout.For(b, target, style)?.Bounds);
        if (layered && skillId is not null)
        {
            if (!_layered.TryGetValue(skillId, out var extra))
            {
                _layered[skillId] = extra = [];
            }
            extra.Add(window); // over the one showing, which keeps its place
        }
        else
        {
            _windows[target] = window;
            if (skillId is not null)
            {
                _tagged[skillId] = (target, window);
            }
        }

        var intensity = tuning?.Intensity ?? current.FlashIntensity;
        // Unfocused (another app in front): the normal fixed length, so an "until used" glow can't linger over it.
        TimeSpan? ownLength = tuning is null ? null : TimeSpan.FromMilliseconds(tuning.Milliseconds);
        var timeline = GlowTimeline.For(ResolveLength(_focusGuard.LengthFor(length) ?? ownLength, current));
        var animation = new DoubleAnimationUsingKeyFrames { Duration = timeline.Total };
        Timeline.SetDesiredFrameRate(animation, AlertAnimations.FrameRate);
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(intensity, KeyTime.FromTimeSpan(timeline.FadeInEnd)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(intensity, KeyTime.FromTimeSpan(timeline.FadeOutStart)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(timeline.Total)));
        animation.Completed += (_, _) =>
        {
            if (layered && skillId is not null && _layered.TryGetValue(skillId, out var extraWindows) && extraWindows.Remove(window))
            {
                window.Close();
                return;
            }
            // A glow replaced by a newer one on the same box was already closed; leave the newer one alone.
            if (_windows.TryGetValue(target, out var shown) && ReferenceEquals(shown, window))
            {
                _windows.Remove(target);
                window.Close();
            }
            if (skillId is not null && _tagged.TryGetValue(skillId, out var tagged) && ReferenceEquals(tagged.Window, window))
            {
                _tagged.Remove(skillId);
            }
        };
        window.Fade(animation);
    }

    /// <summary>Whether nothing in <paramref name="style"/> moves, so it is one picture for as long as it is up.</summary>
    internal static bool IsStill(GlowStyle style) => style == GlowStyle.SoftGlow;

    /// <summary>One glow's look in <paramref name="style"/>, without its fade; also the settings card's preview.</summary>
    /// <param name="once">Play once, then hold, if the style can (<see cref="GlowStyles.CanPlayOnce"/>).</param>
    internal static FrameworkElement BuildVisual(GlowStyle style, AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1, bool once = false) => style switch
    {
        GlowStyle.Radiate => GlowVisuals.BuildRadiate(color, glow, target, scale, speed, once),
        GlowStyle.RadiateSquarePulse => GlowVisuals.BuildRadiateSquarePulse(color, glow, target, scale, speed),
        GlowStyle.Orbit => GlowVisuals.BuildOrbit(color, glow, target, scale, spots: 1, speed: speed),
        GlowStyle.OrbitTwin => GlowVisuals.BuildOrbit(color, glow, target, scale, spots: 2, speed: speed),
        GlowStyle.LockOn => GlowVisuals.BuildLockOn(color, glow, target, scale, speed, once),
        GlowStyle.ShineSweep => GlowVisuals.BuildShineSweep(color, glow, target, scale, speed, once),
        GlowStyle.ThinRipples => GlowVisuals.BuildThinRipples(color, glow, target, scale, speed, once),
        GlowStyle.Sparkle => GlowVisuals.BuildSparkle(color, glow, target, scale, speed),
        GlowStyle.RadarSweep => GlowVisuals.BuildRadarSweep(color, glow, target, scale, speed),
        GlowStyle.ScanLine => GlowVisuals.BuildScanLine(color, glow, target, scale, speed),
        GlowStyle.NeonFlicker => GlowVisuals.BuildNeonFlicker(color, glow, target, scale, speed),
        GlowStyle.ConfettiBurst => GlowVisuals.BuildConfettiBurst(color, glow, target, scale, speed, once),
        GlowStyle.FallingPetals => GlowVisuals.BuildFallingPetals(color, glow, target, scale, speed),
        GlowStyle.Butterfly => GlowVisuals.BuildButterfly(color, glow, target, scale, speed),
        GlowStyle.BladeCuts or GlowStyle.Constellation or GlowStyle.ConstellationDrift or GlowStyle.BladeFlurry or GlowStyle.SpeedLines
            or GlowStyle.FrozenOver or GlowStyle.ClashingSteel or GlowStyle.Vortex or GlowStyle.ChaosBurst or GlowStyle.InkCircle
            or GlowStyle.CollapsingStar or GlowStyle.SpellCircle
            => Sketches.Icon(style, color, target.Width / scale, glow.Spread / scale, speed, once),
        _ => BuildGlow(color, glow, scale),
    };

    /// <summary>The style to draw: the caller's (e.g. a skill's own choice), else the player's default.</summary>
    internal static GlowStyle ResolveStyle(GlowStyle? requested, AlertSettings settings) =>
        requested is { } style && Enum.IsDefined(style) ? style : settings.GlowStyle;

    /// <summary>The soft-glow ring and halo, sized in device-independent units for a window <paramref name="scale"/> pixels per unit.</summary>
    internal static FrameworkElement BuildGlow(AlertColor color, GlowGeometry glow, double scale)
    {
        var wpfColor = Color.FromRgb(color.R, color.G, color.B);
        var ring = glow.Ring / scale;
        return new Border
        {
            Margin = new Thickness((glow.Spread - glow.Ring) / scale),
            BorderThickness = new Thickness(ring),
            CornerRadius = new CornerRadius(ring * 1.5),
            BorderBrush = new SolidColorBrush(wpfColor),
            Effect = new DropShadowEffect
            {
                Color = wpfColor,
                ShadowDepth = 0,
                BlurRadius = Math.Max(4, glow.Spread / scale),
                Opacity = 1,
            },
        };
    }
}
