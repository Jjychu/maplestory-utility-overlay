using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Saved widget positions and sizes, in the global <c>overlay-layout</c> section, keyed by module id. A
/// position is the widget's top-left corner in physical pixels from the top-left of the game's client
/// area, so it doesn't depend on where the game window is or on Windows' display scaling. A size is a
/// scale factor on the widget's own size (1 = as the module draws it).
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

    /// <summary>The saved position, or a default slot based on the module's registration index.</summary>
    public PixelPoint GetPosition(string moduleId, int index)
    {
        if (_section.Get<LayoutData>().Widgets.TryGetValue(moduleId, out var saved))
        {
            return new PixelPoint(saved.X, saved.Y);
        }
        return new PixelPoint(DefaultMargin, DefaultMargin + Math.Max(0, index) * DefaultStep);
    }

    /// <summary>The saved position, or null if there is none.</summary>
    public PixelPoint? TryGetPosition(string id) =>
        _section.Get<LayoutData>().Widgets.TryGetValue(id, out var saved) ? new PixelPoint(saved.X, saved.Y) : null;

    public void SetPosition(string moduleId, PixelPoint position)
    {
        ArgumentNullException.ThrowIfNull(moduleId);
        var data = _section.Get<LayoutData>();
        if (data.Widgets.TryGetValue(moduleId, out var saved))
        {
            if (saved.X == position.X && saved.Y == position.Y)
            {
                return;
            }
            saved.X = position.X;
            saved.Y = position.Y;
        }
        else
        {
            data.Widgets[moduleId] = new WidgetPosition { X = position.X, Y = position.Y };
        }
        _section.Set(data);
    }

    /// <summary>The saved scale, or 1 for a widget with none (files that only have x/y, unknown widgets).</summary>
    public double GetScale(string moduleId) =>
        _section.Get<LayoutData>().Widgets.TryGetValue(moduleId, out var saved) ? ClampScale(saved.Scale) : 1;

    /// <summary>Saves a widget's scale (clamped to the allowed range), keeping its position.</summary>
    /// <param name="defaultPosition">Position to store if the widget has none saved yet, so the scale doesn't move it.</param>
    public void SetScale(string moduleId, double scale, PixelPoint defaultPosition)
    {
        ArgumentNullException.ThrowIfNull(moduleId);
        scale = ClampScale(scale);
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
            data.Widgets[moduleId] = new WidgetPosition { X = defaultPosition.X, Y = defaultPosition.Y, Scale = scale };
        }
        _section.Set(data);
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

    /// <summary>The JSON shape of the section: <c>{ "widgets": { "fatal": { "x": 16, "y": 16, "scale": 1.5 } } }</c>; <c>scale</c> is optional.</summary>
    public sealed class LayoutData
    {
        public Dictionary<string, WidgetPosition> Widgets { get; set; } = [];
    }

    public sealed class WidgetPosition
    {
        public int X { get; set; }

        public int Y { get; set; }

        /// <summary>Optional; files saved before widgets could be resized have none, which reads as 1.</summary>
        public double Scale { get; set; } = 1;
    }
}
