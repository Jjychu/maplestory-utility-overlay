using System.IO;
using System.Runtime.InteropServices;
using MapleOverlay.Calibration;
using MapleOverlay.Capture;
using PixelRect = MapleOverlay.Calibration.PixelRect;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.App.Calibration;

/// <summary>Could not get a screenshot; the message is meant for the player.</summary>
internal sealed class ScreenshotException(string message) : Exception(message);

/// <summary>Where the wizard gets the screenshot of the game's client area.</summary>
internal interface IScreenshotSource
{
    Task<TemplateImage> GrabGameAsync(CancellationToken cancellationToken);
}

/// <summary>A live stream of game frames, for recording short-lived icons. Frames arrive on a background thread.</summary>
internal interface IFrameStreamSource
{
    /// <summary>Starts capturing; every frame is passed to <paramref name="onFrame"/> (copy what you need, don't keep it). Dispose to stop.</summary>
    IDisposable Start(Action<CapturedFrame> onFrame);

    /// <summary>
    /// Puts the game window in front, restoring it if minimized, and returns it; null if it isn't running. Only
    /// changes which window is on top: nothing is sent to the game.
    /// </summary>
    GameWindowInfo? BringGameToFront() => null;
}

/// <summary>
/// Grabs one frame with the capture service (T2): finds the game window, waits for a frame, stops again.
/// The overlay is not in the frame (the game window alone is captured), and nothing is sent to the game.
/// </summary>
internal sealed class GameScreenshotSource(IClock clock, Func<GameArea?>? gameArea = null) : IScreenshotSource, IFrameStreamSource
{
    /// <summary>Recording takes every frame it can: the moment an icon has no number yet can be very short.</summary>
    internal const double RecordingFramesPerSecond = CaptureOptions.MaxFramesPerSecond;

    /// <summary>
    /// Records at <see cref="RecordingFramesPerSecond"/>. This starts its own capture next to the live pipeline's, only
    /// while recording, exactly like <see cref="GrabGameAsync"/>; the pipeline's capture belongs to App startup code.
    /// </summary>
    public IDisposable Start(Action<CapturedFrame> onFrame)
    {
        var capture = new GameCapture(new CaptureOptions { FramesPerSecond = RecordingFramesPerSecond }, clock, gameArea);
        capture.Service.FrameCaptured += (_, frame) => onFrame(frame);
        // Windows' default timer wakes about every 15.6 ms, which holds a 60 fps loop to roughly 35.
        var fineTimer = TimeBeginPeriod(TimerMilliseconds) == 0;
        capture.Start();
        return new StopCapture(capture, fineTimer);
    }

    private const uint TimerMilliseconds = 1;

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint milliseconds);

    public GameWindowInfo? BringGameToFront()
    {
        var finder = new GameWindowFinder(new Win32WindowSystem(), new CaptureOptions());
        if (finder.Find() is not { } game)
        {
            return null;
        }
        if (game.IsMinimized)
        {
            ShowWindow(game.Handle, Restore);
        }
        SetForegroundWindow(game.Handle);
        return finder.Find() ?? game; // the bounds after restoring
    }

    private const int Restore = 9; // SW_RESTORE

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    private sealed class StopCapture(GameCapture capture, bool fineTimer) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done)
            {
                return;
            }
            _done = true;
            capture.Stop();
            capture.Dispose();
            if (fineTimer)
            {
                TimeEndPeriod(TimerMilliseconds);
            }
        }
    }

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    /// <summary>The game: the scene alone when a game area is saved (expanded UI), else the whole client area.</summary>
    public Task<TemplateImage> GrabGameAsync(CancellationToken cancellationToken) => GrabAsync(gameArea, cancellationToken);

    /// <summary>The whole client area, extra space included: what the player draws the game area on.</summary>
    public Task<TemplateImage> GrabWholeWindowAsync(CancellationToken cancellationToken) => GrabAsync(null, cancellationToken);

    private async Task<TemplateImage> GrabAsync(Func<GameArea?>? area, CancellationToken cancellationToken)
    {
        using var capture = new GameCapture(new CaptureOptions { FramesPerSecond = 5 }, clock, area);
        var first = new TaskCompletionSource<TemplateImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        capture.Service.FrameCaptured += (_, frame) =>
            first.TrySetResult(TemplateImage.FromFrame(frame, new PixelRect(0, 0, frame.Width, frame.Height)));
        capture.Start();
        try
        {
            var finished = await Task.WhenAny(first.Task, Task.Delay(Timeout, cancellationToken)).ConfigureAwait(true);
            if (finished != first.Task)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new ScreenshotException(
                    "Couldn't capture the game. Make sure MapleStory is running in windowed or borderless mode "
                    + "(not exclusive fullscreen) and isn't minimized, then try again. You can also load a PNG screenshot instead.");
            }
            return await first.Task.ConfigureAwait(true);
        }
        finally
        {
            capture.Stop();
        }
    }
}

internal static class ScreenshotFiles
{
    /// <summary>Loads a PNG screenshot from disk (for testing without the game).</summary>
    public static TemplateImage LoadPng(string path)
    {
        try
        {
            return TemplateImage.LoadPng(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            throw new ScreenshotException($"Couldn't read '{Path.GetFileName(path)}' as a PNG image: {ex.Message}");
        }
    }
}
