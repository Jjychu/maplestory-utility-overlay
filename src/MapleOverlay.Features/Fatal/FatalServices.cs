using System.Windows.Threading;

namespace MapleOverlay.Features.Fatal;

/// <summary>Calls back periodically on the UI thread so the countdown can redraw. Replaced by a manual ticker in tests.</summary>
public interface ICountdownTicker
{
    /// <summary>Starts calling <paramref name="onTick"/>; dispose the result to stop.</summary>
    IDisposable Start(Action onTick);
}

/// <summary>A <see cref="DispatcherTimer"/> on the current (UI) thread.</summary>
public sealed class DispatcherCountdownTicker(TimeSpan interval) : ICountdownTicker
{
    public IDisposable Start(Action onTick)
    {
        ArgumentNullException.ThrowIfNull(onTick);
        // Normal, not Background: Background ticks wait behind rendering, so while an alert animates the countdown
        // could stall and then jump, skipping numbers.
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
