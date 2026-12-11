using MapleOverlay.Core.Threading;

namespace MapleOverlay.Core.Tests;

public class SynchronizationContextUiDispatcherTests
{
    [Fact]
    public void Post_goes_through_the_synchronization_context()
    {
        var context = new RecordingContext();
        var dispatcher = new SynchronizationContextUiDispatcher(context);
        var ran = false;

        dispatcher.Post(() => ran = true);

        Assert.False(ran);
        context.RunAll();
        Assert.True(ran);
    }

    [Fact]
    public void FromCurrent_uses_the_current_context_and_throws_without_one()
    {
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            Assert.Throws<InvalidOperationException>(SynchronizationContextUiDispatcher.FromCurrent);

            var context = new RecordingContext();
            SynchronizationContext.SetSynchronizationContext(context);
            var ran = false;
            SynchronizationContextUiDispatcher.FromCurrent().Post(() => ran = true);
            context.RunAll();
            Assert.True(ran);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private sealed class RecordingContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

        public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

        public void RunAll()
        {
            while (_posted.TryDequeue(out var item))
            {
                item.Callback(item.State);
            }
        }
    }
}
