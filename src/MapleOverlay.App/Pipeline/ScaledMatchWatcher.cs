using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Tells when an icon that was scaled from another size's calibration (<see cref="TemplateScaling"/>) is recognised
/// only barely, so the player can be offered a calibration of their own at this size. Reads the buff bar detector's
/// matches after it has run on a frame (it must come after it in the pipeline) and reads no pixels itself. An icon
/// counts once it has been in view for <see cref="InView"/> without its best score reaching
/// <see cref="TemplateScaling.WeakScore"/>; the best score of the stay is used so an icon darkening (Fatal) isn't
/// held against the scaling. Each icon is reported once.
/// </summary>
internal sealed class ScaledMatchWatcher(Func<IReadOnlyList<BuffMatch>> matches, IEnumerable<string> scaledIds, Action<string> weak) : IDetector
{
    public ScaledMatchWatcher(BuffBarDetector buffBar, IEnumerable<string> scaledIds, Action<string> weak)
        : this(() => buffBar.LastMatches, scaledIds, weak)
    {
    }

    public ScaledMatchWatcher(BossBindDetector bind, IEnumerable<string> scaledIds, Action<string> weak)
        : this(() => bind.LastMatches, scaledIds, weak)
    {
    }

    /// <summary>How long an icon must stay in view before its best score is judged.</summary>
    public static readonly TimeSpan InView = TimeSpan.FromSeconds(2);

    private readonly Dictionary<string, (TimeSpan Since, float Best)> _seen = [];
    private readonly HashSet<string> _ids = new(scaledIds, StringComparer.Ordinal);
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    public string Id => "scaled-match-watcher";

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    // It reads the detector's results, not the frame.
    public IReadOnlyList<ClientRect>? RegionsOfInterest => [];

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var match in matches())
        {
            if (!match.Present || !_ids.Contains(match.BuffId) || _reported.Contains(match.BuffId))
            {
                continue;
            }
            present.Add(match.BuffId);
            var (since, best) = _seen.TryGetValue(match.BuffId, out var state) ? state : (frame.Timestamp, float.MinValue);
            best = Math.Max(best, match.Score);
            _seen[match.BuffId] = (since, best);
            if (frame.Timestamp - since >= InView)
            {
                if (best < TemplateScaling.WeakScore)
                {
                    _reported.Add(match.BuffId);
                    weak(match.BuffId);
                }
            }
        }
        foreach (var gone in _seen.Keys.Where(k => !present.Contains(k)).ToList())
        {
            _seen.Remove(gone); // out of view: the next stay starts over
        }
    }
}
