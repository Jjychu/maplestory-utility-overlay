using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>Works out where a banner of a given size goes inside the game area, in physical pixels.</summary>
internal static class BannerLayout
{
    /// <summary>Gap between the banner and the edge of the area, in pixels at 100 % scale.</summary>
    public const int Margin = 24;

    public static PixelPoint Position(PixelRect area, int width, int height, BannerPlacement placement, double scale = 1)
    {
        var margin = (int)Math.Round(Margin * (double.IsFinite(scale) && scale > 0 ? scale : 1));
        var (column, row) = placement switch
        {
            BannerPlacement.TopLeft => (0, 0),
            BannerPlacement.TopCenter => (1, 0),
            BannerPlacement.TopRight => (2, 0),
            BannerPlacement.MiddleLeft => (0, 1),
            BannerPlacement.Center => (1, 1),
            BannerPlacement.MiddleRight => (2, 1),
            BannerPlacement.BottomLeft => (0, 2),
            BannerPlacement.BottomCenter => (1, 2),
            BannerPlacement.BottomRight => (2, 2),
            _ => (1, 0),
        };
        var x = Axis(area.X, area.Width, width, column, margin);
        var y = Axis(area.Y, area.Height, height, row, margin);
        return new PixelPoint(x, y);
    }

    /// <summary>Which side banners of different widths line up on in a stack: 0 left, 1 centre, 2 right.</summary>
    public static int Column(BannerPlacement placement) => placement switch
    {
        BannerPlacement.TopLeft or BannerPlacement.MiddleLeft or BannerPlacement.BottomLeft => 0,
        BannerPlacement.TopRight or BannerPlacement.MiddleRight or BannerPlacement.BottomRight => 2,
        _ => 1,
    };

    // 0 = near edge, 1 = centered, 2 = far edge. Never starts left/above the area, even if the banner is larger.
    private static int Axis(int origin, int available, int size, int slot, int margin)
    {
        var offset = slot switch
        {
            0 => margin,
            1 => (available - size) / 2,
            _ => available - size - margin,
        };
        return origin + Math.Max(0, offset);
    }
}

/// <summary>
/// A banner's sizes in physical pixels, scaled with the game's client-area height like the game's own notifier
/// (at 720p: a panel 42 px tall and at least 190 px wide, a 34 px icon frame, 22 px text). Pure arithmetic.
/// </summary>
/// <param name="Height">Panel height (a text-only banner whose text wraps grows taller).</param>
/// <param name="MinWidth">Panel width at least; longer text widens it up to <paramref name="MaxWidth"/>.</param>
/// <param name="IconSize">The icon frame's side.</param>
/// <param name="FontSize">Text size in pixels.</param>
/// <param name="CornerRadius">Panel corner radius.</param>
/// <param name="Border">Panel and icon-frame border thickness.</param>
/// <param name="Gap">Space between stacked banners.</param>
internal readonly record struct BannerMetrics(
    int Height, int MinWidth, int MaxWidth, int IconSize, double FontSize, int CornerRadius, int Border, int Gap)
{
    /// <summary>Panel height as a share of the client-area height.</summary>
    public const double HeightShare = 42.0 / 720;

    public const int MinHeight = 24;
    public const int MaxHeight = 160;

    /// <summary>The sizes for a client area <paramref name="clientHeight"/> pixels tall.</summary>
    public static BannerMetrics For(int clientHeight)
    {
        var h = Math.Clamp((int)Math.Round(Math.Max(0, clientHeight) * HeightShare), MinHeight, MaxHeight);
        return new BannerMetrics(
            Height: h,
            MinWidth: (int)Math.Round(h * 4.5),
            MaxWidth: h * 16,
            IconSize: (int)Math.Round(h * 0.8),
            FontSize: Math.Round(h * 0.52, 1),
            CornerRadius: Math.Max(2, (int)Math.Round(h * 0.16)),
            Border: Math.Max(1, (int)Math.Round(h / 30.0)),
            Gap: Math.Max(2, (int)Math.Round(h * 0.14)));
    }
}

/// <summary>
/// The banners on screen, oldest first, one per key: a banner with a key already shown replaces that one in place;
/// a new key goes to the end. Pure bookkeeping, used by <see cref="BannerService"/>.
/// </summary>
internal sealed class BannerStack<T>
    where T : class
{
    /// <summary>The key used for banners shown without one: they replace each other.</summary>
    public const string UntaggedKey = "";

    private readonly List<(string Key, T Item)> _items = [];

    public IReadOnlyList<(string Key, T Item)> Items => _items;

    public int Count => _items.Count;

    public static string KeyOf(string? key) => key ?? UntaggedKey;

    /// <summary>Shows <paramref name="item"/> under <paramref name="key"/>; returns the banner it replaced, if any.</summary>
    public T? Put(string? key, T item)
    {
        var k = KeyOf(key);
        var index = _items.FindIndex(e => e.Key == k);
        if (index < 0)
        {
            _items.Add((k, item));
            return null;
        }
        var replaced = _items[index].Item;
        _items[index] = (k, item);
        return replaced;
    }

    /// <summary>Removes <paramref name="item"/> (when it is still the banner shown for its key); false if it was already replaced or gone.</summary>
    public bool Remove(T item)
    {
        var index = _items.FindIndex(e => ReferenceEquals(e.Item, item));
        if (index < 0)
        {
            return false;
        }
        _items.RemoveAt(index);
        return true;
    }

    public void Clear() => _items.Clear();
}
