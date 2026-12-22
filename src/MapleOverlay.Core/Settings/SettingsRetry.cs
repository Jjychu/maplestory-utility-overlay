namespace MapleOverlay.Core.Settings;

/// <summary>
/// How <see cref="SettingsStore"/> waits when another program (a virus scanner, a sync client, an editor) holds the
/// settings file. Tests replace <see cref="Wait"/> and <see cref="Schedule"/> so nothing really waits.
/// </summary>
public sealed class SettingsRetry
{
    /// <summary>Waits between tries to read the file at start, about 1.5 s in total. Blocks the caller.</summary>
    public IReadOnlyList<TimeSpan> LoadDelays { get; init; } = Milliseconds(50, 100, 200, 400, 750);

    /// <summary>Waits before each background retry of a refused save; the last one repeats until a save works.</summary>
    public IReadOnlyList<TimeSpan> SaveDelays { get; init; } = Milliseconds(100, 300, 1000, 3000, 10_000, 30_000);

    /// <summary>Waits between tries in <see cref="SettingsStore.Flush"/>, half a second in total. Blocks the caller.</summary>
    public IReadOnlyList<TimeSpan> FlushDelays { get; init; } = Milliseconds(50, 150, 300);

    /// <summary>Blocks the calling thread.</summary>
    public Action<TimeSpan> Wait { get; init; } = Thread.Sleep;

    /// <summary>Runs the action once after the delay, on another thread.</summary>
    public Action<TimeSpan, Action> Schedule { get; init; } = (delay, action) =>
        _ = Task.Delay(delay).ContinueWith(_ => action(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

    private static TimeSpan[] Milliseconds(params int[] values) => values.Select(v => TimeSpan.FromMilliseconds(v)).ToArray();
}
