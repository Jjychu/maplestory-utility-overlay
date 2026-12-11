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

    /// <summary>Reads one frame and publishes any events it finds.</summary>
    void Process(CapturedFrame frame, IEventPublisher events);
}
