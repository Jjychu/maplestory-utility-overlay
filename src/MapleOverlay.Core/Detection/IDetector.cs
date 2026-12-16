using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Core.Detection;

/// <summary>
/// Turns frames into events. Shared detectors live in Vision; a feature may ship its own for a screen area
/// no shared detector reads. Runs on the capture thread, once per frame, so keep it cheap.
/// </summary>
public interface IDetector
{
    /// <summary>Stable id, for logs and the debug view.</summary>
    string Id { get; }

    /// <summary>Regions and icons this detector needs calibrated.</summary>
    CalibrationRequirements CalibrationRequirements { get; }

    /// <summary>
    /// The client-area rectangles this detector reads pixels from, or null (the default) for "anywhere in the frame".
    /// Capture reads back only the union of every active detector's rectangles (see <see cref="ReadRegions"/>), so a
    /// detector that lists them must list everything it touches, with the room its own search or guard reaches past
    /// the box. A pixel outside them is not valid in the frame: it may be stale or empty. Read when the detector is
    /// set up or its configuration changes, not for every frame.
    /// </summary>
    IReadOnlyList<ClientRect>? RegionsOfInterest => null;

    /// <summary>Reads one frame and publishes any events it finds.</summary>
    void Process(CapturedFrame frame, IEventPublisher events);
}
