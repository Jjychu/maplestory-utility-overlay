using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests;

public class EventBusTests
{
    private readonly ManualUiDispatcher _ui = new();
    private readonly List<Exception> _errors = [];
    private readonly EventBus _bus;

    public EventBusTests()
    {
        _bus = new EventBus(_ui, _errors.Add);
    }

    [Fact]
    public void Handlers_run_only_when_the_ui_dispatcher_runs()
    {
        var received = new List<BuffAppeared>();
        _bus.Subscribe<BuffAppeared>(received.Add);

        _bus.Publish(new BuffAppeared("fatal", TimeSpan.FromSeconds(1)));

        Assert.Empty(received);
        Assert.Equal(1, _ui.PendingCount);

        _ui.RunPending();

        Assert.Equal(new[] { new BuffAppeared("fatal", TimeSpan.FromSeconds(1)) }, received);
    }

    [Fact]
    public void Events_published_on_another_thread_are_delivered_on_the_ui_thread()
    {
        int? handlerThread = null;
        _bus.Subscribe<SkillReady>(_ => handlerThread = Environment.CurrentManagedThreadId);

        var publisher = new Thread(() => _bus.Publish(new SkillReady("r", TimeSpan.Zero)));
        publisher.Start();
        publisher.Join();
        _ui.RunPending();

        Assert.Equal(Environment.CurrentManagedThreadId, handlerThread);
    }

    [Fact]
    public void Handlers_only_receive_their_own_event_type()
    {
        var appeared = 0;
        var disappeared = 0;
        _bus.Subscribe<BuffAppeared>(_ => appeared++);
        _bus.Subscribe<BuffDisappeared>(_ => disappeared++);

        _bus.Publish(new BuffDisappeared("fatal", TimeSpan.Zero));
        _bus.Publish(new BossFightStarted(TimeSpan.Zero));
        _ui.RunPending();

        Assert.Equal(0, appeared);
        Assert.Equal(1, disappeared);
    }

    [Fact]
    public void Publishing_through_the_interface_type_still_reaches_the_concrete_subscribers()
    {
        var received = 0;
        _bus.Subscribe<BossFightEnded>(_ => received++);

        IOverlayEvent evt = new BossFightEnded(TimeSpan.Zero);
        _bus.Publish(evt);
        _ui.RunPending();

        Assert.Equal(1, received);
    }

    [Fact]
    public void Every_subscriber_gets_events_in_subscription_order()
    {
        var calls = new List<string>();
        _bus.Subscribe<BuffTimerRead>(_ => calls.Add("first"));
        _bus.Subscribe<BuffTimerRead>(_ => calls.Add("second"));

        _bus.Publish(new BuffTimerRead("hs", TimeSpan.FromSeconds(28), TimeSpan.Zero));
        _ui.RunPending();

        Assert.Equal(new[] { "first", "second" }, calls);
    }

    [Fact]
    public void Disposing_a_subscription_stops_delivery_including_events_already_queued()
    {
        var received = 0;
        var subscription = _bus.Subscribe<BuffAppeared>(_ => received++);

        _bus.Publish(new BuffAppeared("fatal", TimeSpan.Zero));
        subscription.Dispose();
        _bus.Publish(new BuffAppeared("fatal", TimeSpan.Zero));
        _ui.RunPending();

        Assert.Equal(0, received);
        subscription.Dispose(); // idempotent
    }

    [Fact]
    public void A_throwing_handler_is_reported_and_does_not_stop_the_others()
    {
        var boom = new InvalidOperationException("boom");
        var reached = false;
        _bus.Subscribe<SkillReady>(_ => throw boom);
        _bus.Subscribe<SkillReady>(_ => reached = true);

        _bus.Publish(new SkillReady("r", TimeSpan.Zero));
        _ui.RunPending();

        Assert.True(reached);
        Assert.Same(boom, Assert.Single(_errors));
    }

    [Fact]
    public void Publishing_with_no_subscribers_is_a_no_op()
    {
        _bus.Publish(new BossFightStarted(TimeSpan.Zero));

        Assert.Equal(1, _ui.RunPending());
        Assert.Empty(_errors);
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => new EventBus(null!));
        Assert.Throws<ArgumentNullException>(() => _bus.Publish(null!));
        Assert.Throws<ArgumentNullException>(() => _bus.Subscribe<BuffAppeared>(null!));
    }
}
