using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The graph's colours: the player's own, else the ready-made ones for a dark or a light theme.</summary>
internal sealed class GraphColors(GraphOptions options, bool dark)
{
    /// <summary>For the skills: as many as are told apart at a glance, and none like a line or a bar.</summary>
    private static readonly string[] Skills =
        ["#E05A8A", "#2BB39A", "#C9A227", "#EF5350", "#7BC043", "#4DB6E8", "#C77DFF", "#B08968"];

    /// <summary>For buffs that share a line: calmer than the skills. The first is what every buff has in a row of its own.</summary>
    private static readonly string[] Buffs = ["#8795B8", "#C98F6B", "#6DB3A2", "#AE8AC4", "#BDB064", "#C97F8C"],
        BuffsOnLight = ["#7D8DB5", "#BC7F58", "#4F9A88", "#9A72B3", "#A89A45", "#B8687A"];

    private readonly Dictionary<(string Key, double Opacity), Brush> _brushes = [];

    public static int SkillCount => Skills.Length;

    /// <summary>What says that only a section of the fight is looked at: around it on the graph, and over its stats.</summary>
    public Brush Section => Solid(dark ? "#57C0E8" : "#1789B5");

    /// <summary>In the stats: bursts with Origin, and the time outside of bursts.</summary>
    public Brush Origin => Solid(dark ? "#F08C3A" : "#D96F14");

    /// <inheritdoc cref="Origin"/>
    public Brush Normal => Solid(dark ? "#8D9AB3" : "#64718C");

    /// <param name="ink">The theme's text colour: light text means a dark theme.</param>
    public static GraphColors For(GraphOptions options, Brush ink) =>
        new(options, ink is not SolidColorBrush { Color: var c } || (0.3 * c.R) + (0.59 * c.G) + (0.11 * c.B) >= 128);

    /// <summary>The colour of a key as <c>#RRGGBB</c>.</summary>
    public string Hex(string key) => options.Colors.TryGetValue(key, out var own) && AlertColor.TryParse(own, out _) ? own : Default(key);

    public string Default(string key) => key switch
    {
        GraphKeys.Damage => dark ? "#4B9BF0" : "#1F6FD0",
        GraphKeys.Total => dark ? "#19B394" : "#0B8F73",
        GraphKeys.BossHp => dark ? "#D9742B" : "#C85A08",
        GraphKeys.Burst => dark ? "#F2C53C" : "#E0A800",
        GraphKeys.MiniBurst => dark ? "#9085E9" : "#7A6BE0",
        GraphKeys.Bind => dark ? "#5CB85C" : "#2E8B3D",
        GraphKeys.UnknownBurst or GraphKeys.NoDamage => dark ? "#A2A8B5" : "#62626B",
        _ when GraphKeys.IsBuff(key) => options.SharedLines.TryGetValue(key, out var place)
            ? (dark ? Buffs : BuffsOnLight)[place % Buffs.Length] : dark ? Buffs[0] : "#5F6F96",
        _ => Skills[SkillIndex(key)],
    };

    /// <summary>A key's colour as solid as the player wants it.</summary>
    /// <param name="opacityOf">The key its opacity is under, where that is another one.</param>
    public Brush Drawn(string key, string? opacityOf = null) => Brush(key, options.Opacity(opacityOf ?? key));

    private static SolidColorBrush Solid(string hex)
    {
        AlertColor.TryParse(hex, out var color);
        var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    public Brush Brush(string key, double opacity = 1)
    {
        if (!_brushes.TryGetValue((key, opacity), out var brush))
        {
            AlertColor.TryParse(Hex(key), out var color);
            brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)) { Opacity = opacity };
            brush.Freeze();
            _brushes[(key, opacity)] = brush;
        }
        return brush;
    }

    /// <summary>Slanted stripes of a key's colour.</summary>
    public Brush Stripes(string key)
    {
        var brush = new DrawingBrush(new GeometryDrawing(null, new Pen(Drawn(key), 2), new LineGeometry(new Point(0, 4), new Point(8, 4))))
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 8, 8), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 8, 8), ViewboxUnits = BrushMappingMode.Absolute, Transform = new RotateTransform(-45),
        };
        brush.Freeze();
        return brush;
    }

    private int SkillIndex(string key)
    {
        var id = key[(key.IndexOf(':') + 1)..];
        return options.SkillColors.TryGetValue(id, out var index) ? Math.Abs(index % Skills.Length) : 0;
    }
}
