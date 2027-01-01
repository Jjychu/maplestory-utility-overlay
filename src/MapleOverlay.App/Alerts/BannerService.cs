using System.Diagnostics;
using MapleOverlay.Core.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Shows banners in the style picked for their source (<see cref="BannerStyle"/>). The usual one is like the game's own notifier: a wide dark semi-transparent rounded panel with a thin lighter
/// border, an optional icon in a small rounded frame on the left and large bold white text centred in the rest.
/// Banners are drawn in one click-through, never-activated window covering <c>area</c> (the game's client area), at
/// the banner's spot (<see cref="BannerPosition"/>: a preset placement or where the player dragged it), sized from
/// the client-area height (<see cref="BannerMetrics"/>). One banner per key (<see cref="BannerStack{T}"/>); how
/// banners for different keys share the spot is the player's choice (<see cref="BannerCombine"/>: stacked, a slight
/// overlap, or each new one on top replacing the one before). Banners fade in, and fade out (panel, icon and text
/// together) when their time is up, when the same key replaces them or when a new one takes the spot; the others
/// then slide to their new places. Like the glows, every banner showing when the game loses focus to another
/// program goes away with a quick fade (<see cref="FocusLossFadeTime"/>; this app's own windows count as focused, and
/// the overlay's hide setting doesn't matter); a banner raised while the game is unfocused still shows for its time.
/// The window only redraws while something fades or slides. Must be created on, and is used from, the UI thread;
/// calls from other threads are marshalled.
/// </summary>
/// <summary>Which banner a <see cref="BannerService"/> is.</summary>
internal enum BannerKind
{
    Skill,
    Burst,
    Summon,

    /// <summary>The character detection note: no settings of its own, fixed time and look.</summary>
    Character,

    /// <summary>The boss bind warning: its own card on the Banners page (spot, time, how banners combine); 1.5 s by default.</summary>
    BossBind,

    /// <summary>The note that a fight is being recorded: its own card, as the boss bind's.</summary>
    Fight,
}

internal sealed class BannerService : IBannerService, IDisposable
{
    public static readonly TimeSpan FadeInTime = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan FadeOutTime = TimeSpan.FromMilliseconds(350);
    public static readonly TimeSpan SlideTime = TimeSpan.FromMilliseconds(220);

    /// <summary>How quickly banners fade when the game loses focus: as fast as a stopped glow.</summary>
    public static readonly TimeSpan FocusLossFadeTime = FlashService.CancelFade;

    private readonly ISettingsSection settings;
    private readonly Func<PixelRect> area;
    private readonly Dispatcher dispatcher;
    private readonly BannerPosition position;
    private readonly FocusLossTrigger _focusLoss;
    private readonly IGameFocus? _focus;
    private readonly BannerKind _kind;

    /// <summary>How long the character detection note stays: it is longer text than a skill banner, and has no setting.</summary>
    internal const double CharacterSeconds = 3;

    private static BannerCombine CombineOf(AlertSettings s, BannerKind kind) => kind switch
    {
        BannerKind.Burst => s.BurstBanner.Combine,
        BannerKind.Summon => s.SummonBanner.Combine,
        BannerKind.BossBind => s.BossBindBanner.Combine,
        BannerKind.Fight => s.FightBanner.Combine,
        BannerKind.Character => BannerCombine.OnTop,
        _ => s.BannerCombine,
    };

    private static double SecondsOf(AlertSettings s, BannerKind kind) => kind switch
    {
        BannerKind.Burst => s.BurstBanner.Seconds,
        BannerKind.Summon => s.SummonBanner.Seconds,
        BannerKind.BossBind => s.BossBindBanner.Seconds,
        BannerKind.Fight => s.FightBanner.Seconds,
        BannerKind.Character => CharacterSeconds,
        _ => s.BannerSeconds,
    };

    /// <summary>How solid this banner is, 0-1; the character detection banner has no setting for it.</summary>
    internal static double OpacityOf(AlertSettings s, BannerKind kind) => kind switch
    {
        BannerKind.Burst => s.BurstBanner.Opacity,
        BannerKind.Summon => s.SummonBanner.Opacity,
        BannerKind.BossBind => s.BossBindBanner.Opacity,
        BannerKind.Fight => s.FightBanner.Opacity,
        BannerKind.Character => AlertSettings.MaxBannerOpacity,
        _ => s.BannerOpacity,
    } / 100.0;

    /// <summary>
    /// A finished banner made see-through as a whole. In a box of its own: the banner's and the outer element's own
    /// opacity are the fades'.
    /// </summary>
    internal static FrameworkElement AtOpacity(FrameworkElement banner, double opacity) =>
        opacity >= 1 ? banner : new Grid { IsHitTestVisible = false, Children = { new Grid { Opacity = opacity, Children = { banner } } } };

    /// <summary>The other banners always replace themselves: one banner each.</summary>
    private static BannerRepeat RepeatOf(AlertSettings s, BannerKind kind) => kind == BannerKind.Skill ? s.BannerRepeat : BannerRepeat.Replace;

    /// <summary>
    /// For banners the player combined: the service whose spot and size they share, which draws them all (each with its
    /// own colour, time and repeats), and whether there is such a group. Null: this banner is never combined.
    /// </summary>
    internal Func<(BannerService Host, bool Combined)>? Group { get; set; }

    private BannerService Host => Group?.Invoke().Host ?? this;

    private bool Combined => Group?.Invoke().Combined ?? false;

    /// <summary>Where the last held banner went, so it can be taken down after the player combined or separated banners.</summary>
    private BannerService? _heldIn;

    // Sources can share a stack, and their keys are only their own.
    private static string KeyFor(BannerKind kind, string? key) => $"{kind}|{key}";

    /// <param name="focus">Whether the game is focused (null: banners ignore focus).</param>
    /// <param name="kind">Which banner this is: each source reads its own time and combine choice; all but the skill banner replace a repeat (one banner), and the character detection banner has fixed values.</param>
    public BannerService(ISettingsSection settings, Func<PixelRect> area, Dispatcher dispatcher, BannerPosition position, IGameFocus? focus = null, BannerKind kind = BannerKind.Skill)
    {
        _kind = kind;
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.area = area ?? throw new ArgumentNullException(nameof(area));
        this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        this.position = position ?? throw new ArgumentNullException(nameof(position));
        _focus = focus;
        _focusLoss = new FocusLossTrigger(focus, () =>
        {
            if (dispatcher.CheckAccess())
            {
                DismissAll();
            }
            else
            {
                dispatcher.InvokeAsync(DismissAll);
            }
        });
    }

    /// <summary>What is drawn now, for tests; null while nothing shows.</summary>
    internal Canvas? Drawn => _canvas;

    /// <summary>How many banners are live (not counting ones already fading away), for tests.</summary>
    internal int Count => _stack.Count;

    /// <summary>For tests: the live banner under <paramref name="key"/>: its repeat count and how many copies show (itself included).</summary>
    internal (int Count, int Copies, bool HasCounter)? Inspect(string? key) =>
        Host._stack.Find(KeyFor(_kind, key)) is { } s ? (s.Count, s.Earlier.Count + 1, s.Counter is not null) : null;

    public void Dispose() => _focusLoss.Dispose();

    /// <summary>The game lost focus: every banner fades away quickly where it is.</summary>
    internal void DismissAll()
    {
        try
        {
            if (_stack.Count == 0)
            {
                return;
            }
            var all = _stack.Items.Select(i => i.Item).ToList();
            _stack.Clear();
            foreach (var shown in all)
            {
                FadeAwayGroup(shown, FocusLossFadeTime);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Dismissing the banners failed: {ex.Message}");
        }
    }

    /// <summary>Shows a banner now (the caller is on the UI thread); <see cref="Show(string, TemplateImageData?, string?)"/> marshals here.</summary>
    internal void ShowNow(string text, TemplateImageData? icon, string? key) => Host.ShowCore(text, icon, key, _kind);

    // Live banners are drawn at LiveZ + their place in the stack; banners fading away go below every live one.
    private const int LiveZ = 1000;

    private readonly BannerStack<Shown> _stack = new();
    private AlertWindow? _window;
    private Canvas? _canvas;
    private PixelRect _placed;

    public void Show(string text) => Show(text, icon: null, key: null);

    public void Show(string text, TemplateImageData? icon, string? key)
    {
        ArgumentNullException.ThrowIfNull(text);
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                var perf = PerfProbe.Start();
                Host.ShowCore(text, icon, key, _kind);
                PerfProbe.Stop("banner.show", perf);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Banner failed: {ex.Message}");
            }
        });
    }

    public void Hold(string text, string key)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(key);
        dispatcher.InvokeAsync(() =>
        {
            try
            {
                // Not over another program; the next call after the game is back shows it.
                var host = Host;
                if (_focus is not { IsGameFocused: false } && host._stack.Find(KeyFor(_kind, key)) is not { Held: true })
                {
                    DropHeld(key); // still up where it was before banners were combined or separated
                    host.ShowCore(text, icon: null, key, _kind, held: true);
                    _heldIn = host;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Banner failed: {ex.Message}");
            }
        });
    }

    public void Dismiss(string key) => dispatcher.InvokeAsync(() =>
    {
        try
        {
            DropHeld(key);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Dismissing a banner failed: {ex.Message}");
        }
    });

    private void DropHeld(string key)
    {
        if (_heldIn?._stack.Find(KeyFor(_kind, key)) is { Held: true } shown)
        {
            _heldIn.Expire(shown);
        }
    }

    /// <param name="kind">The banner's source: this one's own, or another combined with it.</param>
    private void ShowCore(string text, TemplateImageData? icon, string? key, BannerKind kind, bool held = false)
    {
        var current = settings.Get<AlertSettings>();
        var bounds = area();
        EnsureWindow(bounds);
        var scale = Scale();
        var metrics = position.MetricsFor(bounds);

        // The same skill again while its banner shows: untagged banners (text-only callers) always replace.
        var repeat = key is null ? BannerRepeat.Replace : RepeatOf(current, kind);
        key = KeyFor(kind, key);
        var previous = _stack.Find(key);
        var count = 1;
        List<Shown> earlier = [];
        if (previous is not null && repeat == BannerRepeat.Counter)
        {
            count = previous.Count + 1;
        }
        else if (previous is not null && repeat == BannerRepeat.SidewaysOverlap)
        {
            earlier = [.. previous.Earlier, previous];
            previous.Earlier = [];
            Revive(previous);
            foreach (var copy in earlier)
            {
                copy.Timer?.Stop(); // the group's time restarts with the newest copy
            }
            while (earlier.Count > BannerLayout.MaxRepeatCopies - 1)
            {
                FadeAway(earlier[0]);
                earlier.RemoveAt(0);
            }
        }

        var banner = BuildBanner(text, icon, metrics, scale, count, out var counter, out var solid, urgent: held, look: BannerLook.Of(current, kind));
        var shown = new Shown(AtOpacity(banner, OpacityOf(current, kind))) { Kind = kind, Counter = counter, Solid = solid, Count = count, Earlier = earlier, Held = held };
        _canvas!.Children.Add(shown.Element);
        _stack.Put(key, shown);
        if (previous is not null && repeat != BannerRepeat.SidewaysOverlap)
        {
            FadeAwayGroup(previous); // replaced or counted: the old banner fades out where the new one fades in
        }
        // Combined: that choice is about the other sources; one that shows one banner at a time still does.
        var alone = CombineOf(current, kind) == BannerCombine.OnTop;
        var clearsAll = Combined ? current.CombinedBanners == BannerCombine.OnTop : alone;
        if (clearsAll || alone)
        {
            foreach (var other in _stack.RemoveAll(s => !ReferenceEquals(s, shown) && (clearsAll || s.Kind == kind)))
            {
                FadeAwayGroup(other);
            }
        }
        if (!held)
        {
            shown.Timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromSeconds(SecondsOf(current, kind)) };
            shown.Timer.Tick += (_, _) => Expire(shown);
            shown.Timer.Start();
        }
        Relayout();
    }

    /// <summary>A banner fading out after its time is shown again as an earlier copy: its fade stops and it is fully visible.</summary>
    private static void Revive(Shown shown)
    {
        shown.Timer?.Stop();
        shown.FadeToken++;
        shown.Element.BeginAnimation(UIElement.OpacityProperty, null);
        shown.Element.Opacity = 1;
    }

    /// <summary>Time is up: the banner (with any repeat copies) fades out in its place, then leaves and the others slide into its room.</summary>
    private void Expire(Shown shown)
    {
        shown.Timer?.Stop();
        if (!_stack.Expire(shown))
        {
            return;
        }
        foreach (var copy in shown.Earlier)
        {
            FadeAway(copy);
        }
        shown.Earlier = [];
        FadeOut(shown, FadeOutTime, () =>
        {
            if (_stack.Remove(shown))
            {
                _canvas?.Children.Remove(shown.Element);
                Relayout();
            }
        });
    }

    /// <summary>A banner and its repeat copies fade away together.</summary>
    private void FadeAwayGroup(Shown shown, TimeSpan? duration = null)
    {
        foreach (var copy in shown.Earlier)
        {
            FadeAway(copy, duration);
        }
        shown.Earlier = [];
        FadeAway(shown, duration);
    }

    /// <summary>The banner was replaced or pushed off the spot: it fades out where it is, below the live banners, and is then dropped.</summary>
    private void FadeAway(Shown shown, TimeSpan? duration = null)
    {
        shown.Timer?.Stop();
        Panel.SetZIndex(shown.Element, Panel.GetZIndex(shown.Element) - LiveZ);
        FadeOut(shown, duration ?? FadeOutTime, () =>
        {
            _canvas?.Children.Remove(shown.Element);
            CloseIfIdle();
        });
    }

    private static void FadeOut(Shown shown, TimeSpan duration, Action done)
    {
        var token = ++shown.FadeToken; // a later fade on the same banner wins; the earlier one's callback is ignored
        var fade = new DoubleAnimation { To = 0, Duration = duration, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        fade.Completed += (_, _) =>
        {
            if (token == shown.FadeToken)
            {
                done();
            }
        };
        shown.Element.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private void EnsureWindow(PixelRect bounds)
    {
        if (_window is not null)
        {
            return;
        }
        _canvas = new Canvas { IsHitTestVisible = false };
        _window = new AlertWindow { Content = _canvas };
        _placed = bounds;
        _window.PlaceInPixels(bounds); // lands the window on the game's monitor, so DPI is right
        _window.Show();
        _window.PlaceInPixels(bounds);
    }

    private double Scale() => _window?.PixelScale is > 0 and var s && double.IsFinite(s) ? s : 1;

    private void CloseIfIdle()
    {
        if (_window is not null && _canvas is { Children.Count: 0 })
        {
            _window.Close();
            _window = null;
            _canvas = null;
        }
    }

    /// <summary>Moves the window over the game, works out each live banner's place and slides banners already shown there.</summary>
    private void Relayout()
    {
        if (_window is null || _canvas is null)
        {
            return;
        }
        if (_canvas.Children.Count == 0)
        {
            CloseIfIdle();
            return;
        }

        var current = settings.Get<AlertSettings>();
        var bounds = area();
        if (bounds != _placed)
        {
            _placed = bounds;
            _window.PlaceInPixels(bounds);
        }
        var scale = Scale();
        var metrics = position.MetricsFor(bounds);
        var anchor = position.AnchorFor(bounds, scale);

        var sizes = new (int Width, int Height)[_stack.Count];
        for (var i = 0; i < _stack.Count; i++)
        {
            var element = _stack.Items[i].Item.Element;
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            sizes[i] = ((int)Math.Ceiling(element.DesiredSize.Width * scale), (int)Math.Ceiling(element.DesiredSize.Height * scale));
        }
        var places = BannerLayout.Arrange(sizes, anchor, Combined ? current.CombinedBanners : CombineOf(current, _kind), metrics.Gap,
            (int)Math.Round(metrics.Height * BannerLayout.OverlapShare), bounds.Width, bounds.Height);

        var step = (int)Math.Round(metrics.Height * BannerLayout.RepeatShare);
        for (var i = 0; i < _stack.Count; i++)
        {
            var shown = _stack.Items[i].Item;
            var (w, _) = sizes[i];
            var copies = shown.Earlier.Count + 1;
            var xs = BannerLayout.RepeatOffsets(places[i].X, w, copies, step, anchor.Column, bounds.Width);
            for (var k = 0; k < copies; k++)
            {
                var copy = k < shown.Earlier.Count ? shown.Earlier[k] : shown;
                Panel.SetZIndex(copy.Element, LiveZ + i * BannerLayout.MaxRepeatCopies + k); // newer copies on top
                MoveTo(copy, xs[k] / scale, places[i].Y / scale);
            }
            if (shown.Counter is { } counter)
            {
                counter.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var cw = (int)Math.Ceiling(counter.DesiredSize.Width * scale);
                var x = xs[copies - 1];
                // Beside the part that isn't faded out.
                var (left, right) = ((int)Math.Round(shown.Solid.Left * scale), (int)Math.Round(shown.Solid.Right * scale));
                Canvas.SetLeft(counter, (BannerLayout.CounterX(x + left, w - left - right, cw, metrics.Gap, bounds.Width) - x) / scale);
            }
        }
    }

    /// <summary>
    /// A banner as drawn on the canvas: the panel (<see cref="BuildContent"/>) and, from the second time in a row,
    /// a "2x"/"3x" counter in a matching small panel beside it (placed by <see cref="Relayout"/>, outside the banner's
    /// own size so the layout isn't changed). Fading the returned element fades both.
    /// </summary>
    internal static FrameworkElement BuildBanner(string text, TemplateImageData? icon, BannerMetrics metrics, double scale, int count, out FrameworkElement? counter, out BannerSolidPart solid, bool urgent = false, BannerLook look = default)
    {
        solid = default;
        var root = new Grid { IsHitTestVisible = false };
        root.Children.Add(look.Style == BannerStyle.Classic
            ? BuildContent(text, icon, metrics, scale, urgent: urgent, color: look.Color, skipEntry: look.SkipEntry)
            : BannerLooks.Build(text, ToImage(icon), metrics, scale, look, urgent, compact: false, out solid));
        counter = null;
        if (count >= 2)
        {
            counter = look.Style == BannerStyle.Classic ? BuildCounter(count, metrics, scale, look.SkipEntry) : BannerLooks.BuildCounter(count, metrics, scale, look, urgent);
            Canvas.SetTop(counter, solid.Top); // level with the band
            var layer = new Canvas { Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
            layer.Children.Add(counter);
            root.Children.Add(layer);
        }
        return root;
    }

    /// <summary>The "Nx" counter: bold white text on the banner's dark panel, as tall as the banner, so it reads over the game.</summary>
    internal static FrameworkElement BuildCounter(int count, BannerMetrics metrics, double scale = 1, bool skipEntry = false)
    {
        double U(double pixels) => pixels / scale;
        var h = U(metrics.Height);
        var label = new TextBlock
        {
            Text = $"{count}x",
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = U(metrics.FontSize),
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var badge = new Border
        {
            Height = h,
            MinWidth = h,
            Padding = new Thickness(h * 0.2, 0, h * 0.2, 0),
            CornerRadius = new CornerRadius(U(metrics.CornerRadius)),
            BorderThickness = new Thickness(U(metrics.Border)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xC0, 0xE8, 0xC8, 0x60)),
            Background = new LinearGradientBrush(Color.FromArgb(0xE0, 0x2A, 0x30, 0x38), Color.FromArgb(0xE0, 0x14, 0x18, 0x1E), 90),
            Child = label,
            IsHitTestVisible = false,
        };
        if (!skipEntry)
        {
            badge.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, FadeInTime));
        }
        return badge;
    }

    /// <summary>A new banner appears at its place; one already shown slides there.</summary>
    private static void MoveTo(Shown shown, double x, double y)
    {
        var element = shown.Element;
        if (!shown.Placed)
        {
            shown.Placed = true;
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            return;
        }
        Slide(element, Canvas.LeftProperty, x);
        Slide(element, Canvas.TopProperty, y);
    }

    private static void Slide(UIElement element, DependencyProperty property, double to)
    {
        if (Math.Abs((double)element.GetValue(property) - to) < 0.01)
        {
            return;
        }
        // From wherever it is now (even mid-slide) to the new place; the end value is held.
        element.BeginAnimation(property, new DoubleAnimation
        {
            To = to,
            Duration = SlideTime,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    /// <summary>
    /// The placeholder banner shown in edit-layout mode: "Available" with a blank icon frame, exactly
    /// <see cref="BannerMetrics.MinWidth"/> wide (the reference size <see cref="BannerLayout.Anchor"/> places).
    /// </summary>
    internal static FrameworkElement BuildPreview(BannerMetrics metrics, double scale = 1, string text = "Available", BannerLook look = default)
    {
        if (look.Style != BannerStyle.Classic)
        {
            return BannerLooks.Build(text, ToImage(BannerEditItem.PlaceholderIcon()), metrics, scale, look, urgent: false, compact: true, out _);
        }
        var preview = BuildContent(text, BannerEditItem.PlaceholderIcon(), metrics, scale, shrinkText: true, color: look.Color);
        preview.BeginAnimation(UIElement.OpacityProperty, null);
        preview.Opacity = 1;
        preview.Width = metrics.MinWidth / scale;
        preview.Height = metrics.Height / scale;
        return preview;
    }

    /// <summary>
    /// One banner's look in the classic style (the others are <see cref="BannerLooks"/>'), sized from <paramref name="metrics"/> (physical pixels) for a window <paramref name="scale"/>
    /// pixels per unit. Plain WPF shapes; the icon is the player's own calibrated template, never shipped art.
    /// </summary>
    /// <param name="shrinkText">Keep the text on one line, made smaller if need be: for a box of fixed size.</param>
    /// <param name="skipEntry">Show it at once instead of fading it in.</param>
    internal static FrameworkElement BuildContent(
        string text, TemplateImageData? icon, BannerMetrics metrics, double scale = 1, bool shrinkText = false, bool urgent = false, string? color = null, bool skipEntry = false)
    {
        double U(double pixels) => pixels / scale;
        var h = U(metrics.Height);
        var border = U(metrics.Border);
        var pad = (h - U(metrics.IconSize)) / 2;

        var label = new TextBlock
        {
            Text = text,
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = U(metrics.FontSize),
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(pad * 2, 0, pad * 2, 0),
        };

        var grid = new Grid { MinHeight = h - 2 * border };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (ToImage(icon) is { } image)
        {
            var frame = new Border
            {
                Width = U(metrics.IconSize),
                Height = U(metrics.IconSize),
                Margin = new Thickness(pad - border, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(U(metrics.CornerRadius) * 0.6),
                BorderThickness = new Thickness(border),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0xC8, 0xD4, 0xE0)),
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x10, 0x14, 0x1A)),
                ClipToBounds = true,
                Child = new Image { Source = image, Stretch = Stretch.UniformToFill },
            };
            RenderOptions.SetBitmapScalingMode(frame.Child, BitmapScalingMode.HighQuality);
            grid.Children.Add(frame);
        }
        if (shrinkText)
        {
            label.TextWrapping = TextWrapping.NoWrap;
            label.Margin = new Thickness(pad, 0, pad, 0);
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // What the icon frame and the border leave of the narrowest banner.
            var room = U(metrics.MinWidth) - U(metrics.IconSize) - pad - border;
            if (label.DesiredSize.Width > room)
            {
                label.FontSize *= (room - 2 * pad) / (label.DesiredSize.Width - 2 * pad);
            }
        }
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        var (edge, fill) = PlateBrushes(urgent, color);
        var plate = new Border
        {
            MinWidth = U(metrics.MinWidth),
            MaxWidth = U(metrics.MaxWidth),
            MinHeight = h,
            CornerRadius = new CornerRadius(U(metrics.CornerRadius)),
            BorderThickness = new Thickness(border),
            BorderBrush = edge,
            Background = fill,
            Child = grid,
            IsHitTestVisible = false,
        };
        if (!skipEntry)
        {
            plate.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, FadeInTime));
        }
        return plate;
    }

    // A chosen colour is darkened for the panel, so the white text reads on any of them, and shown in full on its edge.
    private static (Brush Edge, Brush Fill) PlateBrushes(bool urgent, string? color)
    {
        if (urgent)
        {
            return (new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x9A, 0x3C)),
                new LinearGradientBrush(Color.FromArgb(0xEC, 0xA8, 0x26, 0x1E), Color.FromArgb(0xEC, 0x6A, 0x10, 0x10), 90));
        }
        if (!AlertColor.TryParse(color, out var chosen))
        {
            return (new SolidColorBrush(Color.FromArgb(0x90, 0xB4, 0xC0, 0xCC)),
                new LinearGradientBrush(Color.FromArgb(0xC8, 0x2A, 0x30, 0x38), Color.FromArgb(0xC8, 0x14, 0x18, 0x1E), 90));
        }
        Color Shade(double part) => Color.FromArgb(0xE0, (byte)(chosen.R * part), (byte)(chosen.G * part), (byte)(chosen.B * part));
        return (new SolidColorBrush(Color.FromRgb(chosen.R, chosen.G, chosen.B)), new LinearGradientBrush(Shade(0.55), Shade(0.3), 90));
    }

    /// <summary>The calibrated icon as a WPF image, or null without one (or an unusable one).</summary>
    internal static BitmapSource? ToImage(TemplateImageData? icon)
    {
        if (icon is null || icon.Width <= 0 || icon.Height <= 0 || icon.Bgra.Length < icon.Width * icon.Height * 4)
        {
            return null;
        }
        return IconBitmap.From(icon);
    }

    private sealed class Shown(FrameworkElement element)
    {
        public FrameworkElement Element { get; } = element;

        /// <summary>The source it is from; more than one can share a stack.</summary>
        public BannerKind Kind { get; init; }

        public DispatcherTimer? Timer { get; set; }

        /// <summary>No time of its own: it stays until dismissed.</summary>
        public bool Held { get; init; }

        /// <summary>True once it has a place on the canvas (later moves slide).</summary>
        public bool Placed { get; set; }

        public int FadeToken { get; set; }

        /// <summary>How many times in a row this skill was ready while its banner showed (counter mode).</summary>
        public int Count { get; init; } = 1;

        /// <summary>The "Nx" counter beside the banner, if any.</summary>
        public FrameworkElement? Counter { get; init; }

        /// <summary>The part of the banner the counter goes beside.</summary>
        public BannerSolidPart Solid { get; init; }

        /// <summary>Earlier copies of this skill's banner still showing beneath it (sideways mode), oldest first.</summary>
        public List<Shown> Earlier { get; set; } = [];
    }
}
