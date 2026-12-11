using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Watches the player's chosen quickslot cells and publishes <see cref="SkillReady"/> when one shows the
/// bright white ready flash. Each cell's mean grey level is tracked frame to frame: the flash fires once
/// when the level rises to the cell's threshold, and the cell is re-armed only after it drops back below
/// the threshold minus the re-arm margin. The optional last-5 s cooldown blink stays at or below the
/// at-rest level, far under the threshold, so it never fires. A cell is not armed until it has been seen
/// below the re-arm level, so an icon that is already bright when watching starts doesn't fire.
/// </summary>
public sealed class QuickslotReadyFlashDetector : IDetector
{
    public const string DetectorId = "quickslot-ready-flash";

    private readonly IQuickslotWatchSource _source;
    private readonly Dictionary<string, CellState> _states = new(StringComparer.Ordinal);
    private QuickslotWatchConfig? _config;

    public QuickslotReadyFlashDetector(IQuickslotWatchSource source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public string Id => DetectorId;

    /// <summary>
    /// Only the quickslot region. The watched skill icons are declared by the module that lets the player
    /// pick them (the skill notifier).
    /// </summary>
    public CalibrationRequirements CalibrationRequirements { get; } = new(
        [new RegionRequirement(KnownRegions.Quickslots, "Quickslots")],
        []);

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);

        var config = _source.Current;
        if (!ReferenceEquals(config, _config))
        {
            ApplyConfig(config);
        }

        if (config.ExpectedFrameWidth is { } w && config.ExpectedFrameHeight is { } h
            && (frame.Width != w || frame.Height != h))
        {
            // Wrong resolution: the boxes don't point at the quickslots. Start over once it matches again.
            DisarmAll();
            return;
        }

        foreach (var cell in config.Cells)
        {
            var state = _states[cell.SkillId];
            if (!cell.Box.FitsInside(frame.Width, frame.Height))
            {
                state.Armed = false;
                continue;
            }

            var mean = QuickslotBrightness.MeanGrey(frame, cell.Box);
            var threshold = config.ThresholdFor(cell);
            if (mean >= threshold)
            {
                if (state.Armed)
                {
                    state.Armed = false;
                    events.Publish(new SkillReady(cell.SkillId, frame.Timestamp));
                }
            }
            else if (mean < threshold - config.RearmMargin)
            {
                state.Armed = true;
            }
        }
    }

    private void ApplyConfig(QuickslotWatchConfig config)
    {
        // Keep the armed state of cells whose box and threshold are unchanged, so swapping the config
        // (e.g. the player adds a skill) doesn't make the others miss a flash.
        var next = new Dictionary<string, CellState>(StringComparer.Ordinal);
        foreach (var cell in config.Cells)
        {
            var threshold = config.ThresholdFor(cell);
            next[cell.SkillId] = _states.TryGetValue(cell.SkillId, out var old)
                && old.Box == cell.Box && old.Threshold.Equals(threshold)
                    ? old
                    : new CellState(cell.Box, threshold);
        }
        _states.Clear();
        foreach (var (id, state) in next)
        {
            _states[id] = state;
        }
        _config = config;
    }

    private void DisarmAll()
    {
        foreach (var state in _states.Values)
        {
            state.Armed = false;
        }
    }

    private sealed class CellState(QuickslotBox box, double threshold)
    {
        public QuickslotBox Box { get; } = box;

        public double Threshold { get; } = threshold;

        public bool Armed { get; set; }
    }
}
