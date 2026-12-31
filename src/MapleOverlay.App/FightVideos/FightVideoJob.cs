using System.IO;
using MapleOverlay.App.Calibration;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Video;

namespace MapleOverlay.App.FightVideos;

/// <summary>Pictures of the quickslots in a video.</summary>
internal sealed record VideoSlots(FightVideoLayout Layout, int Columns, IReadOnlyDictionary<QuickslotSlot, TemplateImageData> Pictures);

/// <summary>
/// One video file to be read: opens it, works out how the game's UI is drawn in it and reads its fights, each linked to
/// its place in the video. The work is done off the calling thread.
/// </summary>
/// <param name="open">Opens a file.</param>
/// <param name="calibration">The player's UI sizes.</param>
/// <param name="savedBar">The quickslot bar as set up in the app, for a video it can't be made out in.</param>
internal sealed class FightVideoJob(
    string path, Func<string, IVideoSource> open, CalibrationProfileStore profiles, CalibrationSettings calibration, QuickslotBarSetup? savedBar,
    TimeSpan endAfter, TimeSpan shortest)
{
    public string Path => path;

    /// <summary>How long the video is; null if the file doesn't say.</summary>
    /// <exception cref="VideoException">The file can't be read.</exception>
    public Task<TimeSpan?> LengthAsync(CancellationToken cancel = default) => Task.Run(() =>
    {
        var video = open(path);
        using var closing = video as IDisposable;
        return video.Duration;
    }, cancel);

    /// <summary>The quickslots as a section of the video shows them; null if they aren't seen in any of the places looked at.</summary>
    /// <exception cref="VideoException">The file can't be read.</exception>
    public Task<VideoSlots?> SlotsAsync(VideoSection section, CancellationToken cancel = default) => Task.Run(() =>
    {
        var video = open(path);
        using var closing = video as IDisposable;
        var size = new PixelSize(video.Width, video.Height);
        if (FightVideoReader.Detect(video, section, calibration.UiScaleFor(size, profiles), out var picture, cancel) is not { Bar: { } bar } layout
            || QuickslotGrids.For(size, layout.UiScale, bar, null) is not { } grid)
        {
            return null;
        }
        var pictures = new Dictionary<QuickslotSlot, TemplateImageData>();
        for (var row = 0; row < UiLayout.QuickslotRows; row++)
        {
            for (var column = 0; column < grid.Columns; column++)
            {
                if (grid.Cell(row, column) is var cell && cell.FitsInside(size))
                {
                    pictures[new QuickslotSlot(row, column)] = new TemplateImageData(cell.Width, cell.Height, picture!.Crop(cell).Pixels);
                }
            }
        }
        return new VideoSlots(layout, grid.Columns, pictures);
    }, cancel);

    /// <summary>Reads a section of the video.</summary>
    /// <param name="layout">How the UI is drawn, if it is known already.</param>
    /// <param name="progress">Told how much of the section is done, from 0 to 1; null while that isn't known.</param>
    /// <exception cref="VideoException">The file can't be read.</exception>
    public Task<FightVideoResult> ReadAsync(VideoSection section, FightVideoSetup setup, FightVideoLayout? layout, IProgress<double?> progress, CancellationToken cancel) => Task.Run(() =>
    {
        var video = open(path);
        using var closing = video as IDisposable;
        var size = new PixelSize(video.Width, video.Height);
        var reader = new FightVideoReader(profiles, endAfter, shortest);
        layout ??= FightVideoReader.Detect(video, section, calibration.UiScaleFor(size, profiles), out _, cancel)
            // Where nothing tells the UI size, it is the game's own default.
            ?? new FightVideoLayout(calibration.KnownUiScaleFor(size, profiles) ?? UiLayout.DefaultUi, null);
        layout = layout with { Bar = layout.Bar ?? setup.Bar ?? savedBar };
        var info = new FileInfo(path);
        var began = RecordingStart.Began(path, info.CreationTime, info.LastWriteTime, video.Duration);
        var length = (section.To ?? video.Duration) - section.From;
        var result = reader.Read(video, section, setup, layout, new DateTimeOffset(began),
            new Relay(at => progress.Report(length is { } whole && whole > TimeSpan.Zero ? Math.Min(1, (at - section.From) / whole) : null)), cancel);
        return result with
        {
            Fights = [.. result.Fights.Select(f => f with { Recording = path, RecordingStart = Math.Round((f.StartedUtc - new DateTimeOffset(began)).TotalSeconds, 2) })],
        };
    }, cancel);

    private sealed class Relay(Action<TimeSpan> report) : IProgress<TimeSpan>
    {
        public void Report(TimeSpan value) => report(value);
    }
}
