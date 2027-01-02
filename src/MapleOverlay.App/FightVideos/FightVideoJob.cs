using System.IO;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Video;

namespace MapleOverlay.App.FightVideos;

/// <summary>What the player has calibrated for the game that a video's setup can take over.</summary>
/// <param name="BuffArea">The buff bar, if that size is calibrated.</param>
/// <param name="Favorites">The panel of favorite buffs, if it is.</param>
internal sealed record CalibratedIcons(IReadOnlyList<VideoIcon> Icons, PixelRect? BuffArea, PixelRect? Favorites = null)
{
    public static CalibratedIcons None { get; } = new([], null);
}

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

    /// <summary>How the game's UI is drawn in a section of the video; without a bar if that isn't seen.</summary>
    /// <exception cref="VideoException">The file can't be read.</exception>
    public Task<FightVideoLayout> LayoutAsync(VideoSection section, CancellationToken cancel = default) => Task.Run(() =>
    {
        var video = open(path);
        using var closing = video as IDisposable;
        return LayoutOf(video, section, cancel);
    }, cancel);

    private FightVideoLayout LayoutOf(IVideoSource video, VideoSection section, CancellationToken cancel)
    {
        var size = new PixelSize(video.Width, video.Height);
        return FightVideoReader.Detect(video, section, calibration.UiScaleFor(size, profiles), out _, cancel)
            // Where nothing tells the UI size, it is the game's own default.
            ?? new FightVideoLayout(calibration.KnownUiScaleFor(size, profiles) ?? UiLayout.DefaultUi, null);
    }

    /// <summary>The game's pictures in the video, at the size the game was played at; to be disposed of.</summary>
    public VideoPictures Pictures(VideoSection section, string uiScale) => new(() => open(path), section, uiScale);

    /// <summary>The player's calibrated buff icons and bind, as they look at a size; copies, for <see cref="OwnVideoSetup"/>.</summary>
    public CalibratedIcons IconsFor(PixelSize size, string uiScale)
    {
        var key = new ProfileKey(size, uiScale);
        var saved = ProfileResolver.FindCompleted(profiles, key)?.Profile;
        var icons = saved?.Templates ?? [.. ProfileResolver.ScalableIcons(profiles, key).Select(i => ProfileResolver.ScaledIcon(profiles, key, i.IconId)).OfType<IconTemplate>()];
        return new CalibratedIcons(
            [.. icons.Where(t => t.Id == KnownIcons.BossBind || t.SearchRegionIds.Any(r => r is KnownRegions.BuffBar or KnownRegions.BuffFavorites))
                .Where(t => !DetectorFactory.IsBurstIcon(t.Id) && !DetectorFactory.IsLeftOver(t.Id))
                .Select(t => new VideoIcon(t.Id, t.Name, null, t.Image))],
            Region(KnownRegions.BuffBar), Region(KnownRegions.BuffFavorites));

        PixelRect? Region(string id) => saved is not null && saved.TryGetRegion(id, out var area) ? area : null;
    }

    /// <summary>Reads a section of the video.</summary>
    /// <param name="layout">How the UI is drawn, if it is known already.</param>
    /// <param name="progress">Told how much of the section is done, from 0 to 1; null while that isn't known.</param>
    /// <exception cref="VideoException">The file can't be read.</exception>
    public Task<FightVideoResult> ReadAsync(VideoSection section, FightVideoSetup setup, FightVideoLayout? layout, IProgress<double?> progress, CancellationToken cancel) => Task.Run(() =>
    {
        var video = open(path);
        using var closing = video as IDisposable;
        var reader = new FightVideoReader(profiles, endAfter, shortest);
        layout ??= LayoutOf(video, section, cancel);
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
