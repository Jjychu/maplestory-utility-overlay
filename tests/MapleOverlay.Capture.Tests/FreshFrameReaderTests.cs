namespace MapleOverlay.Capture.Tests;

public class FreshFrameReaderTests
{
    private readonly FakeTime _time = new();
    private readonly FakeQueue _queue;
    private readonly FreshFrameReader _reader;

    public FreshFrameReaderTests()
    {
        _queue = new FakeQueue(_time);
        _reader = new FreshFrameReader(_time);
    }

    [Fact]
    public void Old_waiting_frames_are_given_back_for_the_next_one_to_arrive()
    {
        _queue.Waiting(1, age: 60);
        _queue.Waiting(2, age: 45);
        _queue.Arrives(3, after: 6);

        Assert.Equal(3, _reader.Take(_queue, behind: false, out var waited));

        Assert.Equal([1, 2], _queue.Discarded);
        Assert.Equal(Ms(6), waited);
    }

    [Fact]
    public void The_newest_waiting_frame_is_delivered_when_nothing_arrives_in_time()
    {
        _queue.Waiting(1, age: 180);
        _queue.Waiting(2, age: 80);

        Assert.Equal(2, _reader.Take(_queue, behind: false, out var waited));

        Assert.Equal([1], _queue.Discarded);
        Assert.Equal(FreshFrameReader.MaxWait, waited);
    }

    [Fact]
    public void Older_waiting_frames_are_given_back_before_the_wait_so_the_next_has_a_buffer()
    {
        _queue.Waiting(1, age: 60);
        _queue.Waiting(2, age: 45);
        _queue.Arrives(3, after: 6);
        IReadOnlyList<nint>? discardedAtWait = null;
        _queue.OnWait = () => discardedAtWait ??= [.. _queue.Discarded];

        _reader.Take(_queue, behind: false, out _);

        Assert.Equal([1], discardedAtWait);
    }

    [Fact]
    public void With_nothing_waiting_it_waits_and_returns_none_at_the_limit()
    {
        Assert.Equal(0, _reader.Take(_queue, behind: false, out var waited));

        Assert.Equal(FreshFrameReader.MaxWait, waited);
        Assert.Empty(_queue.Discarded);
    }

    [Fact]
    public void A_frame_that_only_just_arrived_is_taken_without_waiting()
    {
        _queue.Waiting(1, age: 27);
        _queue.Waiting(2, age: 10);

        Assert.Equal(2, _reader.Take(_queue, behind: false, out var waited));

        Assert.Equal([1], _queue.Discarded);
        Assert.Equal(TimeSpan.Zero, waited);
        Assert.Equal(0, _queue.Waits);
    }

    [Fact]
    public void Running_behind_takes_an_old_waiting_frame_without_waiting()
    {
        _queue.Waiting(1, age: 45);

        Assert.Equal(1, _reader.Take(_queue, behind: true, out _));

        Assert.Equal(0, _queue.Waits);
    }

    [Fact]
    public void Running_behind_with_nothing_waiting_still_waits_for_a_frame()
    {
        _queue.Arrives(1, after: 12);

        Assert.Equal(1, _reader.Take(_queue, behind: true, out var waited));

        Assert.Equal(Ms(12), waited);
    }

    [Fact]
    public void A_signal_for_a_frame_already_taken_does_not_end_the_wait()
    {
        _queue.Waiting(1, age: 45);
        _queue.SignalsWithoutFrame(after: 2);
        _queue.Arrives(2, after: 8);

        Assert.Equal(2, _reader.Take(_queue, behind: false, out var waited));

        Assert.Equal(2, _queue.Waits);
        Assert.Equal(Ms(8), waited);
    }

    [Fact]
    public void Signals_without_frames_cannot_stretch_the_wait()
    {
        for (var at = 5; at < 500; at += 5)
        {
            _queue.SignalsWithoutFrame(after: at);
        }

        Assert.Equal(0, _reader.Take(_queue, behind: false, out var waited));

        Assert.Equal(FreshFrameReader.MaxWait, waited);
    }

    [Fact]
    public void An_error_during_the_wait_gives_the_kept_frame_back()
    {
        _queue.Waiting(1, age: 45);
        _queue.OnWait = () => throw new InvalidOperationException("window gone");

        Assert.Throws<InvalidOperationException>(() => _reader.Take(_queue, behind: false, out _));

        Assert.Equal([1], _queue.Discarded);
    }

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    private sealed class FakeTime : TimeProvider
    {
        public TimeSpan Now { get; set; } = TimeSpan.FromHours(1);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }

    private sealed class FakeQueue(FakeTime time) : IFrameQueue
    {
        private readonly Queue<nint> _waiting = new();
        private readonly Dictionary<nint, TimeSpan> _capturedAt = [];
        private readonly Queue<(nint Frame, TimeSpan At)> _coming = new(); // frame 0: a signal alone

        public List<nint> Discarded { get; } = [];

        public int Waits { get; private set; }

        public Action? OnWait { get; set; }

        public void Waiting(nint frame, double age)
        {
            _capturedAt[frame] = time.Now - Ms(age);
            _waiting.Enqueue(frame);
        }

        public void Arrives(nint frame, double after) => _coming.Enqueue((frame, time.Now + Ms(after)));

        public void SignalsWithoutFrame(double after) => _coming.Enqueue((0, time.Now + Ms(after)));

        public nint TryTakeNext() => _waiting.TryDequeue(out var frame) ? frame : 0;

        public void Discard(nint frame) => Discarded.Add(frame);

        public TimeSpan AgeOf(nint frame) => time.Now - _capturedAt[frame];

        public void ResetArrival()
        {
        }

        public bool WaitForArrival(TimeSpan timeout)
        {
            Waits++;
            OnWait?.Invoke();
            if (!_coming.TryPeek(out var next) || next.At > time.Now + timeout)
            {
                time.Now += timeout;
                return false;
            }
            _coming.Dequeue();
            time.Now = next.At;
            if (next.Frame != 0)
            {
                Waiting(next.Frame, age: 0);
            }
            return true;
        }
    }
}
