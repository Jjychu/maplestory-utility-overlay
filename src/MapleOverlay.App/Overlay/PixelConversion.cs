namespace MapleOverlay.App.Overlay;

/// <summary>
/// Converts between physical pixels (what the game, the tracker and the saved layout use) and WPF
/// device-independent units (1/96 inch) for the monitor the overlay is on. <c>scale</c> is the monitor's
/// DPI / 96, e.g. 1.5 at 150 %.
/// </summary>
internal static class PixelConversion
{
    public static double ToDips(int pixels, double scale) => pixels / ValidScale(scale);

    public static int ToPixels(double dips, double scale) => (int)Math.Round(dips * ValidScale(scale), MidpointRounding.AwayFromZero);

    private static double ValidScale(double scale) =>
        double.IsFinite(scale) && scale > 0 ? scale : throw new ArgumentOutOfRangeException(nameof(scale), scale, "DPI scale must be positive.");
}
