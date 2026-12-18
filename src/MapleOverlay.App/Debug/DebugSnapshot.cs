using System.Globalization;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Capture;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Debug;

internal enum DebugBoxKind
{
    /// <summary>A calibrated region.</summary>
    Region,

    /// <summary>The best match of a template that is currently counted as present.</summary>
    Hit,

    /// <summary>The best match of a template that is not present (score below its threshold).</summary>
    Miss,
}

/// <summary>A labelled box in client-area pixels.</summary>
internal sealed record DebugBox(DebugBoxKind Kind, string Label, int X, int Y, int Width, int Height);

/// <summary>
/// What the debug view draws: the calibrated region boxes, the latest detector hits and scores, and a few status
/// lines. Built from the pipeline's state, so it is plain data (no WPF) and easy to test.
/// </summary>
internal sealed record DebugSnapshot(IReadOnlyList<DebugBox> Boxes, IReadOnlyList<string> Lines)
{
    public static DebugSnapshot Create(PipelineController controller, CaptureService? capture = null)
    {
        ArgumentNullException.ThrowIfNull(controller);
        var inv = CultureInfo.InvariantCulture;
        var boxes = new List<DebugBox>();
        var lines = new List<string> { $"MapleOverlay debug: {controller.StatusText}" };

        var load = controller.Loaded;
        if (controller.LoadedSize is { } size)
        {
            lines.Add(load.Profile is null ? $"{size}: {load.Message}" : $"{size}, profile {load.Profile}");
        }
        foreach (var region in load.Regions)
        {
            boxes.Add(new DebugBox(DebugBoxKind.Region, region.Id, region.X, region.Y, region.Width, region.Height));
        }

        foreach (var detector in controller.Pipeline.Detectors)
        {
            if (detector is QuickslotBarDetector quickslotBar)
            {
                lines.Add(quickslotBar.Tracker.Visible ? "Quickslot bar: showing" : "Quickslot bar: gone (skill alerts held)");
                continue;
            }
            if (detector is QuickslotReadyFlashDetector quickslots)
            {
                if (quickslots.Covered && !quickslots.BarHidden)
                {
                    lines.Add("Quickslots covered: alerts held");
                }
                foreach (var cell in quickslots.LastCells)
                {
                    var ready = cell.ReadyLevel is { } level ? string.Create(inv, $" / ready {level:0}") : "";
                    boxes.Add(new DebugBox(
                        cell.Ready ? DebugBoxKind.Hit : DebugBoxKind.Miss,
                        string.Create(inv, $"{cell.Brightness:0}{ready}"), cell.Box.X, cell.Box.Y, cell.Box.Width, cell.Box.Height));
                }
                continue;
            }
            if (detector is BossHpBarDetector boss)
            {
                var seen = boss.LastSighting;
                var missing = boss.Tracker.InFight && seen is null
                    ? string.Create(inv, $", bar gone {boss.Tracker.Missing.TotalSeconds:0} s of {boss.Tracker.EndAfter.TotalSeconds:0}")
                    : "";
                var bar = seen is { } s ? (s.Cue == BossBarCue.RightEnd ? "bar seen (right end)" : "bar seen (portrait)") : "no bar";
                lines.Add($"Boss fight: {(boss.Tracker.InFight ? "yes" : "no")}, {bar}{missing}{(boss.UiHidden ? ", UI hidden" : "")}");
                if (seen is { } hit)
                {
                    boxes.Add(new DebugBox(DebugBoxKind.Hit, "boss bar", hit.Box.X, hit.Box.Y, hit.Box.Width, hit.Box.Height));
                }
                continue;
            }
            if (detector is not BuffBarDetector buffBar)
            {
                continue;
            }
            var matches = buffBar.LastMatches;
            if (matches.Count == 0)
            {
                lines.Add($"{detector.Id}: no frame yet");
            }
            foreach (var match in matches)
            {
                if (match.X < 0)
                {
                    lines.Add($"{match.BuffId}: no candidate");
                    continue;
                }
                var score = match.Score.ToString("0.00", inv);
                boxes.Add(new DebugBox(
                    match.Present ? DebugBoxKind.Hit : DebugBoxKind.Miss,
                    $"{match.BuffId} {score}", match.X, match.Y, match.Width, match.Height));
                lines.Add($"{match.BuffId}: {(match.Present ? "present" : "absent")}, score {score} in {match.RegionId}");
            }
        }

        if (controller.Pipeline.FramesProcessed > 0)
        {
            lines.Add(string.Create(inv,
                $"{controller.Pipeline.FramesProcessed} frames, {controller.Pipeline.AverageMilliseconds:0.0} ms per frame"));
            var perDetector = controller.Pipeline.DetectorAverages;
            if (perDetector.Count > 0)
            {
                lines.Add("Detectors: " + string.Join(", ",
                    perDetector.Select(d => string.Create(inv, $"{d.Id} {d.Milliseconds:0.00} ms"))));
            }
        }
        if (capture is { FramesDelivered: > 0 })
        {
            // Per frame on the capture thread: getting it, the detectors, and whatever else listens for frames.
            var detectors = controller.Pipeline.AverageMilliseconds;
            var others = Math.Max(0, capture.AverageDeliverMilliseconds - detectors);
            lines.Add(string.Create(inv,
                $"Per frame: grab {capture.AverageGrabMilliseconds:0.0} ms, detectors {detectors:0.0} ms, other {others:0.0} ms (at {capture.FramesPerSecond:0} fps)"));
        }
        lines.Add("Blue: region   Green: seen / ready   Red: not");
        return new DebugSnapshot(boxes, lines);
    }
}
