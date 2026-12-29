using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>A rectangle in client-area pixels (top-left origin), e.g. one quickslot cell.</summary>
public readonly record struct QuickslotBox(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>True if the whole box lies inside a frame of the given size.</summary>
    public bool FitsInside(int frameWidth, int frameHeight) =>
        !IsEmpty && X >= 0 && Y >= 0 && (long)X + Width <= frameWidth && (long)Y + Height <= frameHeight;
}

/// <summary>
/// One of the skills that can show on a cell that holds two (a skill and its alternative look): the id published when it
/// is the one showing at the ready moment, its saved picture of the cell and its level at rest.
/// </summary>
/// <param name="SkillId">Published as <c>SkillReady.SkillId</c> (and <c>SkillUsed.SkillId</c>) when this look is picked.</param>
/// <param name="Picture">The cell as it looked when saved; null if there is none, so this look can't be matched.</param>
/// <param name="ReadyLevel">As <see cref="WatchedQuickslotCell.ReadyLevel"/>, for this look; null uses the cell's.</param>
public sealed record QuickslotLook(string SkillId, TemplateImageData? Picture, double? ReadyLevel = null);

/// <summary>One quickslot cell the player chose to watch.</summary>
/// <param name="SkillId">Icon template id of the skill; published as <c>SkillReady.SkillId</c>.</param>
/// <param name="Box">The cell in client-area pixels, from calibration.</param>
/// <param name="ReadyThreshold">
/// Mean grey level (0–255) at or above which the cell counts as showing the ready flash, calibrated from the
/// player's own captures with <see cref="ReadyFlashCalibrator"/>. Null uses <see cref="QuickslotWatchConfig.DefaultReadyThreshold"/>.
/// </param>
/// <param name="ReadyLevel">
/// The cell's level while ready and at rest, as the mean of each pixel's brightest channel
/// (<see cref="QuickslotBrightness.MeanValue(CapturedFrame, QuickslotBox)"/>), e.g. measured on the calibration
/// template (<see cref="QuickslotBrightness.ReadyLevelOfTemplate"/>). It lets a use be seen from the moment of the
/// ready flash, before the cell has been seen at rest. Null: unknown, so a use is only seen once the flash has faded
/// and the cell has been seen at rest.
/// </param>
/// <param name="ReadsCooldown">
/// The skill's cooldown can reset some time after it is used: the cooldown number on the cell is read, so such a reset
/// counts as a skip (see <see cref="QuickslotReadyFlashDetector"/>). Off unless the player asks, as reading costs CPU.
/// </param>
/// <param name="Looks">
/// Only for a cell that holds two skills: both of them (the first is <see cref="SkillId"/>, used when none matches). When
/// the cell becomes ready, the detector compares the cell as it was at rest just before with each look's picture and
/// publishes the id of the one that matches. Null or fewer than two: the cell is <see cref="SkillId"/>'s alone, with no
/// extra work.
/// </param>
/// <param name="RecordOnly">Nothing alerts for the skill: <c>SkillsUpAtFightStart</c> neither waits for it nor lists it.</param>
public sealed record WatchedQuickslotCell(
    string SkillId, QuickslotBox Box, double? ReadyThreshold = null, double? ReadyLevel = null, bool ReadsCooldown = false,
    IReadOnlyList<QuickslotLook>? Looks = null, bool RecordOnly = false);

/// <summary>
/// What the quickslot detector watches: the cells and their thresholds. Immutable; swap the whole config
/// through <see cref="IQuickslotWatchSource"/> to change it while running.
/// </summary>
public sealed class QuickslotWatchConfig
{
    /// <summary>
    /// Mean grey level used when a cell has no calibrated threshold. Measured on the golden screenshots:
    /// at rest ~110–140, last-5 s blink ~60–100, ready flash peak ~220–250 and still ~195 while fading.
    /// </summary>
    public const double DefaultReadyThreshold = 180;

    /// <summary>How far below its threshold a cell must drop before another flash can fire.</summary>
    public const double DefaultRearmMargin = 15;

    /// <summary>
    /// How much darker than its ready level (mean brightest channel, see <see cref="QuickslotBrightness.MeanValue"/>)
    /// a ready cell must get to count as used: 0.12 = 12 % darker. Measured on a recording of the game: using a
    /// skill darkens its cell by 16–37 %.
    /// </summary>
    public const double DefaultUsedDropShare = 0.12;

    /// <summary>How many frames in a row a ready cell must stay that dark to count as used (3 = 0.2 s at 15 fps).</summary>
    public const int DefaultUsedFrames = 2;

    public QuickslotWatchConfig(
        IEnumerable<WatchedQuickslotCell> cells,
        double? thresholdOverride = null,
        double rearmMargin = DefaultRearmMargin,
        int? expectedFrameWidth = null,
        int? expectedFrameHeight = null,
        double usedDropShare = DefaultUsedDropShare,
        int usedFrames = DefaultUsedFrames,
        IEnumerable<QuickslotBox>? barCells = null)
    {
        ArgumentNullException.ThrowIfNull(cells);
        Cells = [.. cells];
        BarCells = barCells is null ? [] : [.. barCells];

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cell in Cells)
        {
            if (cell is null)
            {
                throw new ArgumentException("Cells must not contain null.", nameof(cells));
            }
            if (string.IsNullOrWhiteSpace(cell.SkillId))
            {
                throw new ArgumentException("Skill id must not be empty.", nameof(cells));
            }
            if (!ids.Add(cell.SkillId))
            {
                throw new ArgumentException($"Skill '{cell.SkillId}' is watched twice.", nameof(cells));
            }
            if (cell.Looks is { Count: > 1 } looks)
            {
                if (looks[0].SkillId != cell.SkillId)
                {
                    throw new ArgumentException($"The first look of '{cell.SkillId}' must be the skill itself.", nameof(cells));
                }
                foreach (var look in looks.Skip(1))
                {
                    if (string.IsNullOrWhiteSpace(look.SkillId) || !ids.Add(look.SkillId))
                    {
                        throw new ArgumentException($"Skill '{look.SkillId}' is watched twice.", nameof(cells));
                    }
                }
            }
            if (cell.Box.IsEmpty)
            {
                throw new ArgumentException($"Skill '{cell.SkillId}' has an empty cell box.", nameof(cells));
            }
            if (cell.ReadyThreshold is { } t)
            {
                CheckLevel(t, nameof(cells));
            }
            if (cell.ReadyLevel is { } r)
            {
                CheckLevel(r, nameof(cells));
            }
        }

        if (thresholdOverride is { } o)
        {
            CheckLevel(o, nameof(thresholdOverride));
        }
        if (double.IsNaN(rearmMargin) || rearmMargin < 0 || rearmMargin > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(rearmMargin), rearmMargin, "Re-arm margin must be 0–255.");
        }
        if (expectedFrameWidth.HasValue != expectedFrameHeight.HasValue)
        {
            throw new ArgumentException("Give both expected frame width and height, or neither.");
        }
        if (expectedFrameWidth <= 0 || expectedFrameHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedFrameWidth), "Expected frame size must be positive.");
        }

        if (double.IsNaN(usedDropShare) || usedDropShare <= 0 || usedDropShare >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(usedDropShare), usedDropShare, "The used darkening must be between 0 and 1.");
        }
        if (usedFrames < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(usedFrames), usedFrames, "At least one dark frame is needed.");
        }

        ThresholdOverride = thresholdOverride;
        RearmMargin = rearmMargin;
        UsedDropShare = usedDropShare;
        UsedFrames = usedFrames;
        ExpectedFrameWidth = expectedFrameWidth;
        ExpectedFrameHeight = expectedFrameHeight;
    }

    /// <summary>Watches nothing.</summary>
    public static QuickslotWatchConfig Empty { get; } = new([]);

    public IReadOnlyList<WatchedQuickslotCell> Cells { get; }

    /// <summary>
    /// Every cell of the bar, watched or not, to tell when the bar is covered. Empty: only the watched cells are known.
    /// </summary>
    public IReadOnlyList<QuickslotBox> BarCells { get; }

    /// <summary>Player/config override: when set, used for every cell instead of the calibrated thresholds.</summary>
    public double? ThresholdOverride { get; }

    public double RearmMargin { get; }

    /// <summary>How much darker than its ready level a ready cell must get to count as used (share, 0-1 exclusive).</summary>
    public double UsedDropShare { get; }

    /// <summary>How many frames in a row a ready cell must stay dark to count as used.</summary>
    public int UsedFrames { get; }

    /// <summary>
    /// Client-area size the cell boxes were calibrated at. When set, frames of any other size are ignored,
    /// because the boxes no longer point at the quickslots.
    /// </summary>
    public int? ExpectedFrameWidth { get; }

    public int? ExpectedFrameHeight { get; }

    /// <summary>The threshold actually used for <paramref name="cell"/>: override, then calibrated, then default.</summary>
    public double ThresholdFor(WatchedQuickslotCell cell) =>
        ThresholdOverride ?? cell.ReadyThreshold ?? DefaultReadyThreshold;

    private static void CheckLevel(double value, string paramName)
    {
        if (double.IsNaN(value) || value <= 0 || value > 255)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "A ready threshold must be a grey level in (0, 255].");
        }
    }
}

/// <summary>
/// Supplies the current watch config. The App builds it from the calibration profile and settings; the
/// detector reads <see cref="Current"/> once per frame, so changes apply from the next frame.
/// </summary>
public interface IQuickslotWatchSource
{
    QuickslotWatchConfig Current { get; }
}

/// <summary>A watch source holding one config that can be replaced from any thread.</summary>
public sealed class QuickslotWatchSource : IQuickslotWatchSource
{
    private QuickslotWatchConfig _current;

    public QuickslotWatchSource(QuickslotWatchConfig? initial = null)
    {
        _current = initial ?? QuickslotWatchConfig.Empty;
    }

    public QuickslotWatchConfig Current
    {
        get => Volatile.Read(ref _current);
        set => Volatile.Write(ref _current, value ?? throw new ArgumentNullException(nameof(value)));
    }
}
