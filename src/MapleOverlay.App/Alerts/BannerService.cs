using System.Diagnostics;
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

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Shows banners styled like the game's own notifier: a wide dark semi-transparent rounded panel with a thin lighter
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

    /// <param name="focus">Whether the game is focused (null: banners ignore focus).</param>
    public BannerService(ISettingsSection settings, Func<PixelRect> area, Dispatcher dispatcher, BannerPosition position, IGameFocus? focus = null)
    {
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.area = area ?? throw new ArgumentNullException(nameof(area));
        this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        this.position = position ?? throw new ArgumentNullException(nameof(position));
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

    /// <summary>How many banners are live (not counting ones already fading away), for tests.</summary>
    internal int Count => _stack.Count;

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
                FadeAway(shown, FocusLossFadeTime);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Dismissing the banners failed: {ex.Message}");
        }
    }

    /// <summary>Shows a banner now (the caller is on the UI thread); <see cref="Show(string, TemplateImageData?, string?)"/> marshals here.</summary>
    internal void ShowNow(string text, TemplateImageData? icon, string? key) => ShowCore(text, icon, key);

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
                ShowCore(text, icon, key);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"Banner failed: {ex.Message}");
            }
        });
    }

    private void ShowCore(string text, TemplateImageData? icon, string? key)
    {
        var current = settings.Get<AlertSettings>();
        var bounds = area();
        EnsureWindow(bounds);
        var scale = Scale();

        var shown = new Shown(BuildContent(text, icon, position.MetricsFor(bounds), scale));
        _canvas!.Children.Add(shown.Element);
        if (_stack.Put(key, shown) is { } replaced)
        {
            FadeAway(replaced); // the same skill again: the old banner fades out where the new one fades in
        }
        if (current.BannerCombine == BannerCombine.OnTop)
        {
            foreach (var earlier in _stack.RemoveAllExcept(shown))
            {
                FadeAway(earlier);
            }
        }
        shown.Timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromSeconds(current.BannerSeconds) };
        shown.Timer.Tick += (_, _) => Expire(shown);
        shown.Timer.Start();
        Relayout();
    }

    /// <summary>Time is up: the banner fades out in its place, then leaves and the others slide up (or down) into its room.</summary>
    private void Expire(Shown shown)
    {
        shown.Timer?.Stop();
        if (!_stack.Expire(shown))
        {
            return;
        }
        FadeOut(shown, FadeOutTime, () =>
        {
            if (_stack.Remove(shown))
            {
                _canvas?.Children.Remove(shown.Element);
                Relayout();
            }
        });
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
        var places = BannerLayout.Arrange(sizes, anchor, current.BannerCombine, metrics.Gap,
            (int)Math.Round(metrics.Height * BannerLayout.OverlapShare), bounds.Width, bounds.Height);

        for (var i = 0; i < _stack.Count; i++)
        {
            var shown = _stack.Items[i].Item;
            Panel.SetZIndex(shown.Element, LiveZ + i);
            MoveTo(shown, places[i].X / scale, places[i].Y / scale);
        }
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
    internal static FrameworkElement BuildPreview(BannerMetrics metrics, double scale = 1)
    {
        var preview = BuildContent("Available", BannerEditItem.PlaceholderIcon(), metrics, scale);
        preview.BeginAnimation(UIElement.OpacityProperty, null);
        preview.Opacity = 1;
        preview.Width = metrics.MinWidth / scale;
        preview.Height = metrics.Height / scale;
        return preview;
    }

    /// <summary>
    /// One banner's look, sized from <paramref name="metrics"/> (physical pixels) for a window <paramref name="scale"/>
    /// pixels per unit. Plain WPF shapes; the icon is the player's own calibrated template, never shipped art.
    /// </summary>
    internal static FrameworkElement BuildContent(string text, TemplateImageData? icon, BannerMetrics metrics, double scale = 1)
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
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        var plate = new Border
        {
            MinWidth = U(metrics.MinWidth),
            MaxWidth = U(metrics.MaxWidth),
            MinHeight = h,
            CornerRadius = new CornerRadius(U(metrics.CornerRadius)),
            BorderThickness = new Thickness(border),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0xB4, 0xC0, 0xCC)),
            Background = new LinearGradientBrush(Color.FromArgb(0xC8, 0x2A, 0x30, 0x38), Color.FromArgb(0xC8, 0x14, 0x18, 0x1E), 90),
            Child = grid,
            IsHitTestVisible = false,
        };
        plate.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, FadeInTime));
        return plate;
    }

    /// <summary>The calibrated icon as a WPF image, or null without one (or an unusable one).</summary>
    internal static BitmapSource? ToImage(TemplateImageData? icon)
    {
        if (icon is null || icon.Width <= 0 || icon.Height <= 0 || icon.Bgra.Length < icon.Width * icon.Height * 4)
        {
            return null;
        }
        var bitmap = BitmapSource.Create(
            icon.Width, icon.Height, 96, 96, PixelFormats.Bgra32, null, icon.Bgra.ToArray(), icon.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private sealed class Shown(FrameworkElement element)
    {
        public FrameworkElement Element { get; } = element;

        public DispatcherTimer? Timer { get; set; }

        /// <summary>True once it has a place on the canvas (later moves slide).</summary>
        public bool Placed { get; set; }

        public int FadeToken { get; set; }
    }
}
