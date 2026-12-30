using System.Runtime.ExceptionServices;

// One test at a time. xUnit would otherwise build WPF windows and themes on many threads at once, which the app never
// does (it has one UI thread) and which now and then left several tests waiting on each other for good.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MapleOverlay.App.Tests;

/// <summary>Runs WPF code on its own STA thread and rethrows any failure.</summary>
internal static class StaThread
{
    public static void Run(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                // Takes down what windows are left, also those of popups, which go a little after they close. One that
                // outlives its thread ends the whole test host, and the tests after it are then missing without a word.
                System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }
}
