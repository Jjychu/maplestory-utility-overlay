using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>A detector that changes what it reads while it runs (<see cref="IMovingRegions"/>).</summary>
public class MovingRegionsTests
{
    private static readonly PixelSize Client = new(1000, 500);
    private static readonly ClientRect First = new(10, 10, 20, 20);
    private static readonly ClientRect Second = new(300, 200, 20, 20);

    private readonly List<IReadOnlyList<ClientRect>?> _told = [];
    private readonly DetectionPipeline _pipeline;

    public MovingRegionsTests() => _pipeline = new DetectionPipeline(new RecordingEvents()) { RegionsChanged = _told.Add };

    /// <summary>
    /// Moves to the next rectangles when told to, raising the event as the contract says: inside Process. It holds a lock
    /// while it does, which reading its rectangles needs too.
    /// </summary>
    private sealed class MovingDetector(IReadOnlyList<ClientRect>? regions) : IDetector, IMovingRegions
    {
        private readonly object _gate = new();
        private IReadOnlyList<ClientRect>? _regions = regions;
        private EventHandler? _changed;

        public Func<IReadOnlyList<ClientRect>?>? MoveTo { get; set; }

        public Action? WhileMoving { get; set; }

        public int Frames { get; private set; }

        public int Handlers => _changed?.GetInvocationList().Length ?? 0;

        public string Id => "moving";

        public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

        public IReadOnlyList<ClientRect>? RegionsOfInterest
        {
            get
            {
                lock (_gate)
                {
                    return _regions;
                }
            }
        }

        public event EventHandler? RegionsChanged
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public void Process(CapturedFrame frame, IEventPublisher events)
        {
            Frames++;
            if (MoveTo is { } next)
            {
                lock (_gate)
                {
                    _regions = next();
                    WhileMoving?.Invoke();
                    _changed?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    // As capture does it: each frame is read for the rectangles last asked for.
    private void Frame() => _pipeline.OnFrame(
        new CapturedFrame(1000, 500, 4000, new byte[1000 * 500 * 4], TimeSpan.Zero, _pipeline.Regions));

    private static ClientRect Grown(ClientRect r) => new(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4);

    [Fact]
    public void Capture_is_told_after_the_frame_in_which_the_rectangles_changed()
    {
        var moving = new MovingDetector([First]);
        var after = new FakeDetector("after", regions: () => []);
        _pipeline.SetDetectors([moving, after], Client);
        _told.Clear();
        var toldDuringFrame = -1;
        moving.MoveTo = () => [Second];
        moving.WhileMoving = () => toldDuringFrame = _told.Count;

        Frame();

        Assert.Equal(0, toldDuringFrame);
        Assert.Equal([Grown(Second)], Assert.Single(_told));
        Assert.Equal(1, after.Frames); // the frame still reached the others
        moving.MoveTo = null;
        Frame();
        Assert.Equal(2, moving.Frames);
        Assert.Single(_told);
    }

    [Fact]
    public void Looking_everywhere_for_one_frame_and_then_nowhere_reads_the_whole_frame_once()
    {
        var moving = new MovingDetector(null);
        _pipeline.SetDetectors([moving], Client);
        Assert.Null(_pipeline.Regions);
        moving.MoveTo = () => [];

        Frame();

        Assert.Empty(_pipeline.Regions!);
    }

    [Fact]
    public void Swapped_detectors_are_let_go_of()
    {
        var old = new MovingDetector([First]);
        var kept = new MovingDetector([First]);
        _pipeline.SetDetectors([old, kept], Client);
        _pipeline.RefreshRegions();
        Assert.Equal((1, 1), (old.Handlers, kept.Handlers));

        _pipeline.Restart([kept], Client, resumes: true);
        Assert.Equal((0, 1), (old.Handlers, kept.Handlers));

        _pipeline.SetDetectors([]);
        Assert.Equal(0, kept.Handlers);
    }

    [Fact]
    public void A_change_while_the_ui_thread_works_out_the_rectangles_does_not_deadlock()
    {
        var moving = new MovingDetector([First]);
        _pipeline.SetDetectors([moving], Client);
        using var refreshing = new ManualResetEventSlim();
        using var inFrame = new ManualResetEventSlim();
        _pipeline.ExtraRegions = _ => [];
        // The other thread holds the pipeline's plan and waits for the detector's lock, which the frame's thread holds.
        var blocker = new FakeDetector("blocker", regions: () =>
        {
            refreshing.Set();
            inFrame.Wait(TimeSpan.FromSeconds(10));
            return [];
        });
        inFrame.Set();
        _pipeline.SetDetectors([blocker, moving], Client);
        inFrame.Reset();
        refreshing.Reset();
        moving.MoveTo = () => [Second];
        moving.WhileMoving = () =>
        {
            inFrame.Set();
            Thread.Sleep(100); // time for the other thread to reach the detector's lock
        };

        var ui = new Thread(_pipeline.RefreshRegions) { IsBackground = true };
        ui.Start();
        Assert.True(refreshing.Wait(TimeSpan.FromSeconds(10)));
        var capture = new Thread(Frame) { IsBackground = true };
        capture.Start();

        Assert.True(capture.Join(TimeSpan.FromSeconds(10)), "the frame never finished");
        Assert.True(ui.Join(TimeSpan.FromSeconds(10)), "the refresh never finished");
        Assert.Equal([Grown(Second)], _pipeline.Regions);
    }
}
