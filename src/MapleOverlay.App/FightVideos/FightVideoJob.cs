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

    /// <summary>The quickslots as the video shows them; null if they aren't seen in any of the places looked at.</summary>
    /// <exception cref="VideoException">The file can't be read.</exception>
    public Task<VideoSlots?> SlotsAsync(CancellationToken cancel = default) => Task.Run(() =>
    {
        var video = open(path);
        using var closing = video as IDisposable;
        var size = new PixelSize(video.Width, video.Height);
        if (FightVideoReader.Detect(video, calibration.UiScaleFor(size, profiles), out var picture, cancel) is not { Bar: { } bar } layout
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

    /// <summary>Reads the whole video.</summary>
    /// <param name="layout">How the UI is drawn, if it is known already.</param>
    /// <param name="progress">Told how much of the video is done, from 0 to 1; null while that isn't known.</param>
    /// <exception cref="VideoException">The file can't be read, or the game's numbers in it can't.</exception>
    public Task<FightVideoResult> ReadAsync(FightVideoSetup setup, FightVideoLayout? layout, IProgress<double?> progress, CancellationToken cancel) => Task.Run(() =>
    {
        var video = open(path);
        using var closing = video as IDisposable;
        var size = new PixelSize(video.Width, video.Height);
        var reader = new FightVideoReader(profiles, endAfter, shortest);
        layout ??= FightVideoReader.Detect(video, calibration.UiScaleFor(size, profiles), out _, cancel)
            // The numbers are only read at whole scales, so where nothing tells the size it is one of those or none.
            ?? new FightVideoLayout(calibration.KnownUiScaleFor(size, profiles) is { } known && FightVideoReader.CanRead(size, known) ? known : UiLayout.IdealUi, null);
        layout = layout with { Bar = layout.Bar ?? savedBar };
        if (!FightVideoReader.CanRead(size, layout.UiScale))
        {
            throw new VideoException(
                $"The numbers in this video ({size}) can't be read. The game has to be drawn at a whole scale, which is 1280x720 or the Ideal UI size at higher "
                + "resolutions, and the video has to be recorded at the game's own size, with nothing around it.");
        }
        var info = new FileInfo(path);
        var began = RecordingStart.Began(path, info.CreationTime, info.LastWriteTime, video.Duration);
        var length = video.Duration;
        var result = reader.Read(video, setup, layout, new DateTimeOffset(began),
            new Relay(at => progress.Report(length is { } whole ? Math.Min(1, at / whole) : null)), cancel);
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
