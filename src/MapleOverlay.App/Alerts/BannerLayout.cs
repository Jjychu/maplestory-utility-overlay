using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>Works out where a banner of a given size goes inside the game area, in physical pixels.</summary>
internal static class BannerLayout
{
    /// <summary>Gap between the banner and the edge of the area, in pixels at 100 % scale.</summary>
    public const int Margin = 24;

    /// <summary>How far down the game window the two near-centre placements are.</summary>
    public const double AboveCenterShare = 0.35;

    public const double BelowCenterShare = 0.65;

    public static PixelPoint Position(PixelRect area, int width, int height, BannerPlacement placement, double scale = 1)
    {
        var margin = (int)Math.Round(Margin * (double.IsFinite(scale) && scale > 0 ? scale : 1));
        if (placement is BannerPlacement.AboveCenter or BannerPlacement.BelowCenter)
        {
            // By the banner's middle, as a share of the height: close to the centre, clear of the character.
            var share = placement == BannerPlacement.AboveCenter ? AboveCenterShare : BelowCenterShare;
            return new PixelPoint(
                Axis(area.X, area.Width, width, 1, margin),
                area.Y + Math.Max(0, (int)Math.Round((area.Height * share) - (height / 2.0))));
        }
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

    /// <summary>Which band a placement's row is in: 0 top, 1 middle, 2 bottom.</summary>
    public static int Row(BannerPlacement placement) => placement switch
    {
        BannerPlacement.MiddleLeft or BannerPlacement.Center or BannerPlacement.MiddleRight
            or BannerPlacement.AboveCenter or BannerPlacement.BelowCenter => 1,
        BannerPlacement.BottomLeft or BannerPlacement.BottomCenter or BannerPlacement.BottomRight => 2,
        _ => 0,
    };

    /// <summary>
    /// Newer banners in <see cref="BannerCombine.Overlap"/> mode sit this share of the panel height further along
    /// than the one before, so a strip of the earlier banner (its top or bottom edge) still shows.
    /// </summary>
    public const double OverlapShare = 0.3;

    /// <summary>
    /// The banner's spot: a reference banner (<see cref="BannerMetrics.MinWidth"/> x <see cref="BannerMetrics.Height"/>,
    /// the size of the edit-layout placeholder) in pixels relative to the client area's top-left, plus the side
    /// banners of other widths line up on (column) and the direction a group grows from (row). A preset placement
    /// uses its own column and row; a custom position (<see cref="BannerPlacement.Custom"/> with a saved spot) is
    /// clamped inside the area and takes the column and row of the third of the area its centre is in, so a banner
    /// dragged to the right edge grows to the left and one near the bottom stacks upwards. Custom without a saved
    /// spot is <see cref="BannerPlacement.AboveCenter"/>.
    /// </summary>
    public static BannerAnchor Anchor(
        int areaWidth, int areaHeight, BannerMetrics metrics, BannerPlacement placement, PixelPoint? custom, double scale = 1)
    {
        var w = metrics.MinWidth;
        var h = metrics.Height;
        if (placement == BannerPlacement.Custom && custom is { } spot)
        {
            var x = Math.Clamp(spot.X, 0, Math.Max(0, areaWidth - w));
            var y = Math.Clamp(spot.Y, 0, Math.Max(0, areaHeight - h));
            return new BannerAnchor(new PixelRect(x, y, w, h), Third(x + w / 2.0, areaWidth), Third(y + h / 2.0, areaHeight));
        }
        if (placement == BannerPlacement.Custom || !Enum.IsDefined(placement))
        {
            placement = BannerPlacement.AboveCenter;
        }
        var p = Position(new PixelRect(0, 0, areaWidth, areaHeight), w, h, placement, scale);
        return new BannerAnchor(new PixelRect(p.X, p.Y, w, h), Column(placement), Row(placement));
    }

    /// <summary>
    /// Where each banner goes (top-left, pixels relative to the client area), oldest first, for banners of the given
    /// sizes at <paramref name="anchor"/>. Stacked: one after another with <paramref name="gap"/> between them;
    /// Overlap: each newer one <paramref name="overlapStep"/> further along (drawn on top by the caller); OnTop: all
    /// at the spot. The group starts at the spot's top (row 0), is centred on it (row 1) or ends at its bottom (row 2),
    /// so with bottom placements newer banners appear at the spot and older ones move up. Each banner is lined up with
    /// the spot by the column (left edges, centres or right edges) and everything is kept inside the area.
    /// </summary>
    public static PixelPoint[] Arrange(
        IReadOnlyList<(int Width, int Height)> sizes, BannerAnchor anchor, BannerCombine combine, int gap, int overlapStep,
        int areaWidth, int areaHeight)
    {
        var n = sizes.Count;
        var result = new PixelPoint[n];
        if (n == 0)
        {
            return result;
        }

        var offsets = new int[n];
        for (var i = 1; i < n; i++)
        {
            var step = combine switch
            {
                BannerCombine.Overlap => Math.Max(1, overlapStep),
                BannerCombine.OnTop => 0,
                _ => sizes[i - 1].Height + gap,
            };
            offsets[i] = offsets[i - 1] + step;
        }
        var block = 0;
        for (var i = 0; i < n; i++)
        {
            block = Math.Max(block, offsets[i] + sizes[i].Height);
        }

        var a = anchor.Rect;
        var top = anchor.Row switch
        {
            0 => a.Y,
            1 => a.Y + a.Height / 2 - block / 2,
            _ => a.Y + a.Height - block,
        };
        top = Math.Clamp(top, 0, Math.Max(0, areaHeight - block));

        for (var i = 0; i < n; i++)
        {
            var (w, h) = sizes[i];
            var x = anchor.Column switch
            {
                0 => a.X,
                1 => a.X + a.Width / 2 - w / 2,
                _ => a.X + a.Width - w,
            };
            x = Math.Clamp(x, 0, Math.Max(0, areaWidth - w));
            result[i] = new PixelPoint(x, top + offsets[i]);
        }
        return result;
    }

    /// <summary>
    /// In <see cref="BannerRepeat.SidewaysOverlap"/> mode each repeat of a skill's banner sits this share of the panel
    /// height further sideways than the one before, drawn over it, so a strip of the earlier copy shows.
    /// </summary>
    public const double RepeatShare = 0.4;

    /// <summary>At most this many copies of one skill's banner show side by side; a further repeat drops the oldest.</summary>
    public const int MaxRepeatCopies = 3;

    /// <summary>
    /// The left edge of each copy of one skill's banner (oldest first) when it repeats: the oldest at
    /// <paramref name="baseX"/>, each newer one <paramref name="step"/> further along. They go right for banners lined
    /// up on the left or centre and left for ones lined up on the right, and the other way if that would leave the
    /// area; every copy is kept inside it.
    /// </summary>
    public static int[] RepeatOffsets(int baseX, int width, int copies, int step, int column, int areaWidth)
    {
        var xs = new int[Math.Max(0, copies)];
        if (xs.Length == 0)
        {
            return xs;
        }
        var spread = (xs.Length - 1) * Math.Max(0, step);
        var dir = column == 2 ? -1 : 1;
        if (dir > 0 && baseX + width + spread > areaWidth && baseX - spread >= 0)
        {
            dir = -1;
        }
        else if (dir < 0 && baseX - spread < 0 && baseX + width + spread <= areaWidth)
        {
            dir = 1;
        }
        for (var k = 0; k < xs.Length; k++)
        {
            xs[k] = Math.Clamp(baseX + dir * k * step, 0, Math.Max(0, areaWidth - width));
        }
        return xs;
    }

    /// <summary>
    /// Where the "2x"/"3x" counter goes for a banner at <paramref name="x"/>: just left of it, or just right of it when
    /// there isn't room on the left, never outside the area.
    /// </summary>
    public static int CounterX(int x, int width, int counterWidth, int gap, int areaWidth)
    {
        var left = x - gap - counterWidth;
        if (left >= 0)
        {
            return left;
        }
        return Math.Clamp(x + width + gap, 0, Math.Max(0, areaWidth - counterWidth));
    }

    // 0, 1 or 2 by the third of the length the point is in.
    private static int Third(double point, int length) =>
        length <= 0 ? 0 : point < length / 3.0 ? 0 : point >= length * 2 / 3.0 ? 2 : 1;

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
/// The banner's spot (see <see cref="BannerLayout.Anchor"/>): a reference banner's rectangle relative to the client
/// area, the column banners line up on (0 left edges, 1 centres, 2 right edges) and the row (0 the group hangs down
/// from the spot, 1 it is centred on it, 2 it ends at the spot's bottom).
/// </summary>
internal readonly record struct BannerAnchor(PixelRect Rect, int Column, int Row);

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
    public static BannerMetrics For(int clientHeight) => ForScaled(clientHeight, 1);

    /// <summary>
    /// The sizes for a client area <paramref name="clientHeight"/> pixels tall, times the player's banner scale
    /// (set by resizing the placeholder in edit-layout mode; clamped to 0.5-4, a bad value means 1). Every size,
    /// gaps included, comes from the scaled height, so text is drawn at its real size and stays sharp.
    /// </summary>
    public static BannerMetrics ForScaled(int clientHeight, double scale)
    {
        var baseHeight = Math.Clamp((int)Math.Round(Math.Max(0, clientHeight) * HeightShare), MinHeight, MaxHeight);
        var h = Math.Max(1, (int)Math.Round(baseHeight * WidgetLayout.ClampScale(scale)));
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
/// a new key goes to the end. A banner whose time is up can be marked leaving (<see cref="Expire"/>): it keeps its
/// place while it fades out, so the others only move once it is gone (<see cref="Remove"/>), and showing its key
/// again takes over its place. Pure bookkeeping, used by <see cref="BannerService"/>.
/// </summary>
internal sealed class BannerStack<T>
    where T : class
{
    /// <summary>The key used for banners shown without one: they replace each other.</summary>
    public const string UntaggedKey = "";

    private readonly List<(string Key, T Item)> _items = [];
    private readonly HashSet<T> _leaving = new(ReferenceEqualityComparer.Instance);

    /// <summary>True if <paramref name="item"/> is fading out after its time ran out (it still holds its place).</summary>
    public bool IsLeaving(T item) => _leaving.Contains(item);

    /// <summary>Marks <paramref name="item"/> as leaving; false if it isn't in the stack (already replaced or gone).</summary>
    public bool Expire(T item)
    {
        if (_items.FindIndex(e => ReferenceEquals(e.Item, item)) < 0)
        {
            return false;
        }
        _leaving.Add(item);
        return true;
    }

    /// <summary>The banner shown (or fading out after its time) under <paramref name="key"/>, or null.</summary>
    public T? Find(string? key)
    {
        var k = KeyOf(key);
        var index = _items.FindIndex(e => e.Key == k);
        return index < 0 ? null : _items[index].Item;
    }

    /// <summary>Takes every banner but <paramref name="keep"/> out of the stack and returns them (oldest first).</summary>
    public List<T> RemoveAllExcept(T keep) => RemoveAll(item => !ReferenceEquals(item, keep));

    /// <summary>Takes the banners <paramref name="match"/> picks out of the stack and returns them (oldest first).</summary>
    public List<T> RemoveAll(Func<T, bool> match)
    {
        var removed = _items.Where(e => match(e.Item)).Select(e => e.Item).ToList();
        _items.RemoveAll(e => removed.Contains(e.Item));
        foreach (var item in removed)
        {
            _leaving.Remove(item);
        }
        return removed;
    }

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
        _leaving.Remove(replaced);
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
        _leaving.Remove(item);
        return true;
    }

    public void Clear()
    {
        _items.Clear();
        _leaving.Clear();
    }
}
