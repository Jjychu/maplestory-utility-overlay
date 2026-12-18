using System.Windows.Threading;

namespace MapleOverlay.Features.BossBind;

/// <summary>Calls back periodically on the UI thread to check the bind's end time. Replaced by a manual ticker in tests.</summary>
public interface IBindTicker
{
    /// <summary>Starts calling <paramref name="onTick"/>; dispose the result to stop.</summary>
    IDisposable Start(Action onTick);
}

/// <summary>A <see cref="DispatcherTimer"/> on the current (UI) thread.</summary>
public sealed class DispatcherBindTicker(TimeSpan interval) : IBindTicker
{
    public IDisposable Start(Action onTick)
    {
        ArgumentNullException.ThrowIfNull(onTick);
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = interval };
        timer.Tick += (_, _) => onTick();
        timer.Start();
        return new Stopper(timer);
    }

    private sealed class Stopper(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }
}
