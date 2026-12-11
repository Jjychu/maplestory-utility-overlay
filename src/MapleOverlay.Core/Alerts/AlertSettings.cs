namespace MapleOverlay.Core.Alerts;

/// <summary>Where the banner sits inside the game window.</summary>
public enum BannerPlacement
{
    TopLeft,
    TopCenter,
    TopRight,
    MiddleLeft,
    Center,
    MiddleRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

/// <summary>
/// The user's alert look and sound, stored in the global settings section <see cref="SectionKey"/>.
/// Numeric values are clamped to their range when set, so a hand-edited file can't break the alerts.
/// </summary>
public sealed class AlertSettings
{
    public const string SectionKey = "alerts";

    private int _bannerSeconds = 4;
    private int _flashMilliseconds = DefaultFlashMilliseconds;
    private double _flashIntensity = 0.6;
    private double _volume = 0.7;

    public BannerPlacement BannerPlacement { get; set; } = BannerPlacement.TopCenter;

    /// <summary>How long the banner stays, 1-15 s.</summary>
    public int BannerSeconds
    {
        get => _bannerSeconds;
        set => _bannerSeconds = Math.Clamp(value, 1, 15);
    }

    public const int MinFlashMilliseconds = 100;
    public const int MaxFlashMilliseconds = 10000;
    public const int DefaultFlashMilliseconds = 3000;

    /// <summary>
    /// Total length of the glow alert (<see cref="IFlashService"/>), 100-10000 ms, default 3000: it holds near full
    /// strength and fades out over its last ~450 ms. Saved files keep their value (clamped).
    /// </summary>
    public int FlashMilliseconds
    {
        get => _flashMilliseconds;
        set => _flashMilliseconds = Math.Clamp(value, MinFlashMilliseconds, MaxFlashMilliseconds);
    }

    /// <summary>Peak opacity of the glow alert, 0.1-1.</summary>
    public double FlashIntensity
    {
        get => _flashIntensity;
        set => _flashIntensity = ClampUnit(value, 0.1, 0.6);
    }

    /// <summary>Sound volume, 0 (silent) to 1.</summary>
    public double Volume
    {
        get => _volume;
        set => _volume = ClampUnit(value, 0, 0.7);
    }

    /// <summary>A .wav or .mp3 to play instead of the bundled sound. Empty or missing file: the default plays.</summary>
    public string? CustomSoundPath { get; set; }

    private static double ClampUnit(double value, double min, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, 1) : fallback;
}
