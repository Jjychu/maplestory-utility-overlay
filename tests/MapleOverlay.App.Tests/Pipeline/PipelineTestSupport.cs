using System.IO;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.App.Tests.Pipeline;

internal sealed class FakeCaptureRunner : ICaptureRunner
{
    public bool IsRunning { get; private set; }

    public int Starts { get; private set; }

    public int Stops { get; private set; }

    public void Start()
    {
        if (!IsRunning)
        {
            Starts++;
        }
        IsRunning = true;
    }

    public void Stop()
    {
        if (IsRunning)
        {
            Stops++;
        }
        IsRunning = false;
    }
}

internal sealed class FakeDetectorLoader : IDetectorLoader
{
    public List<PixelSize> Requests { get; } = [];

    /// <summary>What to return; null means no calibration.</summary>
    public Func<PixelSize, IReadOnlyList<IDetector>?> Detectors { get; set; } = _ => [new FakeDetector("fake")];

    public DetectorLoad Load(PixelSize clientSize)
    {
        Requests.Add(clientSize);
        var detectors = Detectors(clientSize);
        return detectors is null
            ? DetectorLoad.None("none")
            : new DetectorLoad(detectors, $"{clientSize}_default", [new RegionBox("buff-bar", 1, 2, 3, 4)], "ok");
    }
}

internal sealed class FakeDetector(
    string id, Action<CapturedFrame, IEventPublisher>? onProcess = null, Func<IReadOnlyList<MapleOverlay.Core.ClientRect>?>? regions = null) : IDetector
{
    public string Id { get; } = id;

    public IReadOnlyList<MapleOverlay.Core.ClientRect>? RegionsOfInterest => regions?.Invoke();

    public MapleOverlay.Core.Calibration.CalibrationRequirements CalibrationRequirements { get; } = new([], []);

    public int Frames { get; private set; }

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        Frames++;
        onProcess?.Invoke(frame, events);
    }
}

internal sealed class RecordingEvents : IEventPublisher
{
    public List<IOverlayEvent> Events { get; } = [];

    public void Publish(IOverlayEvent evt) => Events.Add(evt);
}

internal static class Frames
{
    public static CapturedFrame Blank(int width = 8, int height = 8, double seconds = 0) =>
        new(width, height, width * 4, new byte[width * height * 4], TimeSpan.FromSeconds(seconds));
}

internal static class GameStates
{
    public static GameWindowState Visible(int x = 100, int y = 50, int width = 1280, int height = 720) =>
        new(GameWindowStatus.Visible, new MapleOverlay.App.Overlay.PixelRect(x, y, width, height));

    public static GameWindowState Minimized(int width = 1280, int height = 720) =>
        new(GameWindowStatus.Minimized, new MapleOverlay.App.Overlay.PixelRect(100, 50, width, height));
}

/// <summary>Paths to the golden screenshots and dev profile definitions checked into the repo.</summary>
internal static class RepoFiles
{
    private static readonly Lazy<string> Root = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return dir.FullName;
            }
        }
        throw new InvalidOperationException("Can't find the repo root (MapleOverlay.sln) above the test output folder.");
    });

    public static string Screenshot(string name) => Path.Combine(Root.Value, "tests", "fixtures", "screenshots", name);

    public static string DevProfile(string name) => Path.Combine(Root.Value, "dev", "calibration-profiles", name);
}
