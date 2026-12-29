using System.Windows.Threading;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>Calls back periodically on the UI thread, so a fight ends when nothing is read any more. Replaced by a manual ticker in tests.</summary>
public interface IFightTicker
{
    /// <summary>Starts calling <paramref name="onTick"/>; dispose the result to stop.</summary>
    IDisposable Start(Action onTick);
}

/// <summary>A <see cref="DispatcherTimer"/> on the current (UI) thread.</summary>
public sealed class DispatcherFightTicker(TimeSpan interval) : IFightTicker
{
    public IDisposable Start(Action onTick)
    {
        ArgumentNullException.ThrowIfNull(onTick);
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = interval };
        timer.Tick += (_, _) => onTick();
        timer.Start();
        return new Stopper(timer);
    }

    private sealed class Stopper(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }
}
