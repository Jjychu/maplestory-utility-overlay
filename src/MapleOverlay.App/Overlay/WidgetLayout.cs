using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Saved widget positions, in the global <c>overlay-layout</c> section, keyed by module id. A position is
/// the widget's top-left corner in physical pixels from the top-left of the game's client area, so it
/// doesn't depend on where the game window is or on Windows' display scaling.
/// </summary>
internal sealed class WidgetLayout(ISettingsSection section)
{
    public const string SectionKey = "overlay-layout";

    /// <summary>Where widgets without a saved position go: a column down the left edge.</summary>
    public const int DefaultMargin = 16;
    public const int DefaultStep = 64;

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

    public void SetPosition(string moduleId, PixelPoint position)
    {
        ArgumentNullException.ThrowIfNull(moduleId);
        var data = _section.Get<LayoutData>();
        if (data.Widgets.TryGetValue(moduleId, out var saved) && saved.X == position.X && saved.Y == position.Y)
        {
            return;
        }
        data.Widgets[moduleId] = new WidgetPosition { X = position.X, Y = position.Y };
        _section.Set(data);
    }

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

    /// <summary>The JSON shape of the section: <c>{ "widgets": { "fatal": { "x": 16, "y": 16 } } }</c>.</summary>
    public sealed class LayoutData
    {
        public Dictionary<string, WidgetPosition> Widgets { get; set; } = [];
    }

    public sealed class WidgetPosition
    {
        public int X { get; set; }

        public int Y { get; set; }
    }
}
