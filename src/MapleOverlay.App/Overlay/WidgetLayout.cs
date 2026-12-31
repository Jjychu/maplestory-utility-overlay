using System.Text.Json.Serialization;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Saved widget positions and sizes, in the global <c>overlay-layout</c> section, keyed by module id. A
/// position is the widget's top-left corner in physical pixels from the top-left of the game's client
/// area, so it doesn't depend on where the game window is or on Windows' display scaling. A size is the
/// player's scale factor on the widget's own size (1 = as the module draws it).
/// <para>
/// The layout follows the game's client size. Each entry records the client size its position was saved at, and
/// positions are converted from it when read: each axis keeps its distance from the near edge, the centre or the far
/// edge (whichever third of the client area it was in), times the ratio of client heights. Sizes are further
/// multiplied by the client height over <see cref="LayoutData.BaseHeight"/> (<see cref="SizeFactor"/>). The base
/// is the first client size seen; entries saved without a size of their own belong to it. Nothing saved is
/// rewritten when only the game window changes, so going back to a size gives exactly the same layout.
/// </para>
/// </summary>
internal sealed class WidgetLayout(ISettingsSection section)
{
    public const string SectionKey = "overlay-layout";

    /// <summary>Where widgets without a saved position go: a column down the left edge.</summary>
    public const int DefaultMargin = 16;
    public const int DefaultStep = 64;

    /// <summary>Smallest and largest widget scale the player can pick in edit-layout mode.</summary>
    public const double MinScale = 0.5;
    public const double MaxScale = 4.0;

    private readonly ISettingsSection _section = section ?? throw new ArgumentNullException(nameof(section));

    /// <summary>The game's client size now (only Width and Height are used); empty until it has been seen.</summary>
    private PixelRect _client;

    /// <summary>
    /// The Fatal tracker starts centred just above the player's HP bar: the game anchors that bar 678 UI units from
    /// the right edge and 55 from the bottom (measured on the 720p and 1440p screenshots).
    /// </summary>
    internal static PixelPoint AboveHpBar(PixelRect client)
    {
        const int size = 48, gap = 6;
        var ui = Math.Max(1.0, client.Height / 768.0);
        return new PixelPoint(
            Math.Max(0, (int)Math.Round(client.Width - 678 * ui) - size / 2),
            Math.Max(0, (int)Math.Round(client.Height - 55 * ui) - size - gap));
    }

    /// <summary>The Damage Graph's "REC" label starts centred between the boss's HP bar (ends 19 UI units down) and the
    /// boss timer (starts at 58). It can't disturb what is read there: only the game's own window is captured.</summary>
    internal static PixelPoint BelowBossBar(PixelRect client)
    {
        const int width = 56, height = 22;
        var ui = Math.Max(1.0, client.Height / 768.0);
        return new PixelPoint(Math.Max(0, (client.Width - width) / 2), (int)Math.Round(38 * ui) - height / 2);
    }

    /// <summary>A copy of the saved layout, to put back with <see cref="Restore"/>.</summary>
    public LayoutData Snapshot() => _section.Get<LayoutData>();

    public void Restore(LayoutData snapshot) => _section.Set(snapshot);

    /// <summary>Forgets every saved position and size: everything goes back to its default spot.</summary>
    public void Reset()
    {
        var data = _section.Get<LayoutData>();
        data.Widgets.Clear();
        data.Combined = null;
        _section.Set(data);
    }

    /// <summary>
    /// The game's client area is this big now: positions are read and saved for it from here on. An empty size
    /// (minimized or missing game) is ignored. The first size becomes the layout's base and is saved once; a size
    /// that an older entry (no size of its own) lies outside of can't be where it was saved, so it is passed over.
    /// </summary>
    public void SetClientSize(PixelRect client)
    {
        if (client.IsEmpty)
        {
            return;
        }
        _client = client;
        var data = _section.Get<LayoutData>();
        if (data.Widgets.Values.All(w => !OwnSize(w).IsEmpty || Fits(w, client)) && AdoptBase(data, client))
        {
            _section.Set(data);
        }
    }

    /// <summary>What widget sizes are multiplied by at the current client size, on top of the player's scale.</summary>
    public double SizeFactor
    {
        get
        {
            var height = _section.Get<LayoutData>().BaseHeight;
            return _client.IsEmpty || height <= 0 ? 1 : (double)_client.Height / height;
        }
    }

    /// <summary>The saved position, or a default slot based on the module's registration index, for the current client size.</summary>
    public PixelPoint GetPosition(string moduleId, int index)
    {
        if (TryGetPosition(moduleId) is { } saved)
        {
            return saved;
        }
        if (moduleId == "fatal" && !_client.IsEmpty)
        {
            return AboveHpBar(_client);
        }
        if (moduleId == "damage-graph" && !_client.IsEmpty)
        {
            return BelowBossBar(_client);
        }
        var data = _section.Get<LayoutData>();
        var slot = new PixelPoint(DefaultMargin, DefaultMargin + Math.Max(0, index) * DefaultStep);
        return Convert(slot, new PixelRect(0, 0, data.BaseWidth, data.BaseHeight), _client, (0, 0));
    }

    /// <summary>The saved position for the current client size, or null if there is none.</summary>
    public PixelPoint? TryGetPosition(string id) => TryGetPosition(id, _client);

    /// <summary>The saved position converted to a client area of <paramref name="client"/>'s size, or null if there is none.</summary>
    /// <param name="itemSize">
    /// The item's size at a given client size, so its centre picks the third it belongs to; without it the top-left
    /// corner does (fine for something small, and independent of whether it is showing).
    /// </param>
    public PixelPoint? TryGetPosition(string id, PixelRect client, Func<PixelRect, (int Width, int Height)>? itemSize = null)
    {
        var data = _section.Get<LayoutData>();
        if (!data.Widgets.TryGetValue(id, out var saved))
        {
            return null;
        }
        var reference = OwnSize(saved);
        if (reference.IsEmpty)
        {
            var baseSize = new PixelRect(0, 0, data.BaseWidth, data.BaseHeight);
            reference = Fits(saved, baseSize) ? baseSize : default;
        }
        var size = itemSize is null || reference.IsEmpty ? (0, 0) : itemSize(reference);
        return Convert(new PixelPoint(saved.X, saved.Y), reference, client, size);
    }

    /// <summary>Saves a position the player chose, in the pixels of the client size it was chosen at.</summary>
    /// <param name="client">That size; without one, the current size (<see cref="SetClientSize"/>).</param>
    public void SetPosition(string moduleId, PixelPoint position, PixelRect client = default)
    {
        ArgumentNullException.ThrowIfNull(moduleId);
        client = client.IsEmpty ? _client : client;
        var data = _section.Get<LayoutData>();
        var changed = AdoptBase(data, client);
        if (!data.Widgets.TryGetValue(moduleId, out var saved))
        {
            data.Widgets[moduleId] = saved = new WidgetPosition();
            changed = true;
        }
        if (saved.X != position.X || saved.Y != position.Y ||
            (!client.IsEmpty && (saved.ClientWidth != client.Width || saved.ClientHeight != client.Height)))
        {
            saved.X = position.X;
            saved.Y = position.Y;
            saved.ClientWidth = Math.Max(0, client.Width);
            saved.ClientHeight = Math.Max(0, client.Height);
            changed = true;
        }
        if (changed)
        {
            _section.Set(data);
        }
    }

    /// <summary>The player's saved scale, or 1 for a widget with none (files that only have x/y, unknown widgets).</summary>
    public double GetScale(string moduleId) =>
        _section.Get<LayoutData>().Widgets.TryGetValue(moduleId, out var saved) ? ClampScale(saved.Scale) : 1;

    /// <summary>Saves a widget's scale (clamped to the allowed range), keeping its position.</summary>
    /// <param name="defaultPosition">Position to store if the widget has none saved yet, so the scale doesn't move it.</param>
    /// <param name="client">The client size <paramref name="defaultPosition"/> is for; without one, the current size.</param>
    public void SetScale(string moduleId, double scale, PixelPoint defaultPosition, PixelRect client = default)
    {
        ArgumentNullException.ThrowIfNull(moduleId);
        scale = ClampScale(scale);
        client = client.IsEmpty ? _client : client;
        var data = _section.Get<LayoutData>();
        if (data.Widgets.TryGetValue(moduleId, out var saved))
        {
            if (saved.Scale == scale)
            {
                return;
            }
            saved.Scale = scale;
        }
        else
        {
            data.Widgets[moduleId] = new WidgetPosition
            {
                X = defaultPosition.X,
                Y = defaultPosition.Y,
                Scale = scale,
                ClientWidth = Math.Max(0, client.Width),
                ClientHeight = Math.Max(0, client.Height),
            };
        }
        AdoptBase(data, client);
        _section.Set(data);
    }

    /// <summary>
    /// The items <paramref name="id"/> is combined with, itself included, or an empty list. The first one's spot and size
    /// are the group's; the others keep their own saved, for when they are separated.
    /// </summary>
    public IReadOnlyList<string> GroupOf(string id) => Groups.FirstOrDefault(g => g.Contains(id)) ?? [];

    /// <summary>Every group of combined items.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Groups => GroupsIn(_section.Get<LayoutData>());

    /// <summary>Puts items on one spot with one size: those of the first. Groups any of them is in are joined whole.</summary>
    public void Combine(IReadOnlyList<string> ids)
    {
        var data = _section.Get<LayoutData>();
        var groups = GroupsIn(data);
        var all = ids.SelectMany(id => groups.FirstOrDefault(g => g.Contains(id)) ?? [id]).Distinct().ToList();
        if (all.Count < 2)
        {
            return;
        }
        data.Combined = [.. groups.Where(g => !g.Intersect(all).Any()).Select(g => g.ToList()), all];
        _section.Set(data);
    }

    /// <summary>Takes the group <paramref name="id"/> is in apart: each goes back to its own spot and size.</summary>
    public void Separate(string id)
    {
        var data = _section.Get<LayoutData>();
        var left = GroupsIn(data).Where(g => !g.Contains(id)).Select(g => g.ToList()).ToList();
        data.Combined = left.Count > 0 ? left : null;
        _section.Set(data);
    }

    // A hand-edited file can hold anything: no empty names, no item twice, no group of one.
    private static List<IReadOnlyList<string>> GroupsIn(LayoutData data)
    {
        var seen = new HashSet<string>();
        return [.. (data.Combined ?? []).Select(g => (IReadOnlyList<string>)[.. (g ?? []).Where(id => !string.IsNullOrEmpty(id) && seen.Add(id))])
            .Where(g => g.Count > 1)];
    }

    private static bool AdoptBase(LayoutData data, PixelRect client)
    {
        if (client.IsEmpty || data.BaseWidth > 0 && data.BaseHeight > 0)
        {
            return false;
        }
        data.BaseWidth = client.Width;
        data.BaseHeight = client.Height;
        return true;
    }

    private static PixelRect OwnSize(WidgetPosition w) => new(0, 0, w.ClientWidth, w.ClientHeight);

    private static bool Fits(WidgetPosition w, PixelRect client) => w.X < client.Width && w.Y < client.Height;

    /// <summary>A position in a client area of size <paramref name="from"/>, moved to one of size <paramref name="to"/>.</summary>
    private static PixelPoint Convert(PixelPoint p, PixelRect from, PixelRect to, (int Width, int Height) item)
    {
        if (from.IsEmpty || to.IsEmpty || from.Width == to.Width && from.Height == to.Height)
        {
            return p;
        }
        var ratio = (double)to.Height / from.Height;
        return new PixelPoint(
            ConvertAxis(p.X, item.Width, from.Width, to.Width, ratio),
            ConvertAxis(p.Y, item.Height, from.Height, to.Height, ratio));
    }

    private static int ConvertAxis(int value, int size, int from, int to, double ratio)
    {
        // 0, 1 or 2: the third the item's centre is in, so it is anchored to the near edge, the centre or the far edge.
        var centre = value + size / 2.0;
        var third = centre < from / 3.0 ? 0 : centre >= from * 2 / 3.0 ? 2 : 1;
        return (int)Math.Round(third * to / 2.0 + (value - third * from / 2.0) * ratio);
    }

    /// <summary>Clamps to [<see cref="MinScale"/>, <see cref="MaxScale"/>]; a missing, zero, negative or non-finite value means 1.</summary>
    public static double ClampScale(double scale) =>
        double.IsFinite(scale) && scale > 0 ? Math.Clamp(scale, MinScale, MaxScale) : 1;

    /// <summary>
    /// Keeps a widget of <paramref name="widgetWidth"/> x <paramref name="widgetHeight"/> inside an area of
    /// <paramref name="areaWidth"/> x <paramref name="areaHeight"/> (any unit). If the widget is bigger than
    /// the area, its top-left corner stays visible.
    /// </summary>
    public static (double X, double Y) Clamp(double x, double y, double widgetWidth, double widgetHeight, double areaWidth, double areaHeight) =>
        (ClampAxis(x, widgetWidth, areaWidth), ClampAxis(y, widgetHeight, areaHeight));

    private static double ClampAxis(double value, double size, double area)
    {
        var max = Math.Max(0, area - Math.Max(0, size));
        return double.IsFinite(value) ? Math.Clamp(value, 0, max) : 0;
    }

    /// <summary>
    /// The JSON shape of the section: <c>{ "baseWidth": 1280, "baseHeight": 720, "widgets": { "fatal": { "x": 16, "y": 16,
    /// "scale": 1.5, "clientWidth": 1280, "clientHeight": 720 } } }</c>; all but x and y are optional.
    /// </summary>
    public sealed class LayoutData
    {
        public Dictionary<string, WidgetPosition> Widgets { get; set; } = [];

        /// <summary>The first client size seen (0 = none yet): where saved scales are true to size. Never changes once set.</summary>
        public int BaseWidth { get; set; }

        public int BaseHeight { get; set; }

        /// <summary>Banners put on one spot, a list of ids for each group (see <see cref="GroupOf"/>); null for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<List<string>>? Combined { get; set; }
    }

    public sealed class WidgetPosition
    {
        public int X { get; set; }

        public int Y { get; set; }

        /// <summary>Optional; files saved before widgets could be resized have none, which reads as 1.</summary>
        public double Scale { get; set; } = 1;

        /// <summary>The client size <see cref="X"/>/<see cref="Y"/> were saved at; 0 in older files (they use the base size).</summary>
        public int ClientWidth { get; set; }

        public int ClientHeight { get; set; }
    }
}
