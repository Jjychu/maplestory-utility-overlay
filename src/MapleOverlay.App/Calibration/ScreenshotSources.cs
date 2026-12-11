using System.IO;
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

/// <summary>
/// Grabs one frame with the capture service (T2): finds the game window, waits for a frame, stops again.
/// The overlay is not in the frame (the game window alone is captured), and nothing is sent to the game.
/// </summary>
internal sealed class GameScreenshotSource(IClock clock) : IScreenshotSource
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    public async Task<TemplateImage> GrabGameAsync(CancellationToken cancellationToken)
    {
        using var capture = new GameCapture(new CaptureOptions { FramesPerSecond = 5 }, clock);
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
