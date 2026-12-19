namespace MapleOverlay.Core.Detection;

/// <summary>
/// How often the app reads the screen, shared by the capture and the detectors. Detector counts were tuned at
/// <see cref="Default"/> fps; <see cref="Frames"/> turns such a count into one that spans the same time at the current rate.
/// Counts that confirm something appeared (two frames showing a ready flash) are left in frames on purpose: a faster
/// rate then confirms sooner, which is what the setting is for. Counts that wait something out (an icon blinking out of
/// the match, a fading window, a search throttle that saves CPU) are in time and go through <see cref="Frames"/>.
/// </summary>
public sealed class ReadRate
{
    public const double Default = 15;
    public const double Min = 8;
    public const double Max = 30;

    private double _fps = Default;

    public ReadRate(double framesPerSecond = Default) => FramesPerSecond = framesPerSecond;

    /// <summary>The rate; read on any thread. Set with a value outside the range, it becomes the nearest limit.</summary>
    public double FramesPerSecond
    {
        get => Volatile.Read(ref _fps);
        set => Volatile.Write(ref _fps, Clamp(value));
    }

    /// <summary>The rate for a saved value: whole frames per second within the range, else <see cref="Default"/>.</summary>
    public static double Valid(double? saved) =>
        saved is { } v && !double.IsNaN(v) && v >= Min && v <= Max ? Math.Round(v) : Default;

    private static double Clamp(double v) => double.IsNaN(v) ? Default : Math.Clamp(v, Min, Max);

    /// <summary>
    /// <paramref name="framesAt15"/> frames at the default rate, as frames at this one (at least 1). Exactly the same
    /// number at the default rate.
    /// </summary>
    public int Frames(int framesAt15) =>
        Math.Max(1, (int)Math.Round(framesAt15 * FramesPerSecond / Default, MidpointRounding.AwayFromZero));

    /// <summary><see cref="Frames"/> for a possibly missing rate (the default rate when null).</summary>
    public static int Scale(ReadRate? rate, int framesAt15) => rate is null ? framesAt15 : rate.Frames(framesAt15);
}
