using MapleOverlay.App.Settings;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Charges;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Pipeline;

/// <summary>The groups of detectors that share one check rate.</summary>
internal enum DetectorFamily
{
    Quickslots,
    BuffBar,
    BossBar,
}

/// <summary>
/// How often the screen is read and how often each group of detectors looks at a frame, from the player's settings.
/// A group checks every n-th captured frame, n being the read rate over the group's own rate (1 by default, every frame);
/// the group's <see cref="ReadRate"/> is the rate it then sees frames at, which its time-based counts follow. Values are
/// plain fields written by <see cref="Update"/> and read on the capture thread.
/// </summary>
internal sealed class DetectionRates
{
    private readonly int[] _every = [1, 1, 1];
    private double _missingBuffSearches = ReadRateSettings.DefaultMissingBuffSearches;
    private double _fatalSearches = ReadRateSettings.DefaultFatalSearches;
    private double _bindEndWait = ReadRateSettings.DefaultBindEndWait;

    public DetectionRates(ReadRateSettings? settings = null) => Update(settings ?? new ReadRateSettings());

    /// <summary>How often the screen is read.</summary>
    public ReadRate Capture { get; } = new();

    private ReadRate[] Rates { get; } = [new(), new(), new()];

    /// <summary>The rate a group's detectors see frames at.</summary>
    public ReadRate For(DetectorFamily family) => Rates[(int)family];

    /// <summary>A group checks every this-many-th captured frame (1: every frame).</summary>
    public int Every(DetectorFamily family) => Volatile.Read(ref _every[(int)family]);

    /// <summary>
    /// The group a detector belongs to; null for one that sees every frame: the scaled-icon watcher only reads results, and
    /// Battle Analysis times its own looks and asks for the whole frame for a single one, which has to reach it.
    /// </summary>
    public static DetectorFamily? FamilyOf(string detectorId) => detectorId switch
    {
        QuickslotReadyFlashDetector.DetectorId or CooldownReadyDetector.DetectorId or QuickslotBarDetector.DetectorId
            or ChargeSlotDetector.DetectorId or CooldownRestartDetector.DetectorId => DetectorFamily.Quickslots,
        BuffBarDetector.DetectorId => DetectorFamily.BuffBar,
        BossHpBarDetector.DetectorId or BossBindDetector.DetectorId or BossHpDetector.DetectorId => DetectorFamily.BossBar,
        BattleAnalysisDetector.DetectorId => null,
        _ => null,
    };

    /// <summary>The n of <see cref="Every"/> for a detector, 1 if it is in no group.</summary>
    public int EveryFor(string detectorId) => FamilyOf(detectorId) is { } family ? Every(family) : 1;

    /// <summary>Takes the saved values (also while running); each group is held to the read rate, never above it.</summary>
    public void Update(ReadRateSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var capture = settings.Rate;
        Capture.FramesPerSecond = capture;
        Apply(DetectorFamily.Quickslots, capture, settings.QuickslotChecks);
        Apply(DetectorFamily.BuffBar, capture, settings.BuffBarChecks);
        Apply(DetectorFamily.BossBar, capture, settings.BossBarChecks);
        _missingBuffSearches = settings.MissingBuffSearches;
        _fatalSearches = settings.FatalSearches;
        _bindEndWait = settings.BindEndWait;
    }

    private void Apply(DetectorFamily family, double capture, double checksPerSecond)
    {
        var every = Math.Max(1, (int)Math.Round(capture / Math.Min(checksPerSecond, capture), MidpointRounding.AwayFromZero));
        Rates[(int)family].FramesPerSecond = capture / every;
        Volatile.Write(ref _every[(int)family], every);
    }

    /// <summary>The wait before a missing buff is searched for again, as frames at 15 fps (15 over the searches a second).</summary>
    public double? SearchEveryFramesAt15(string buffId) =>
        ReadRate.Default / (buffId == Features.Fatal.FatalModule.FatalIconId ? _fatalSearches : _missingBuffSearches);

    /// <summary>The wait before the bind icon counts as gone, as frames at 15 fps.</summary>
    public double? BindEndWaitFramesAt15() => _bindEndWait * ReadRate.Default;
}
