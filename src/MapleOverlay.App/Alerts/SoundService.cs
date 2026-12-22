using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>Plays sounds. Split from <see cref="SoundService"/> so the choice of sound can be tested.</summary>
internal interface ISoundBackend
{
    /// <summary>Plays the bundled default at <paramref name="volume"/>, an amplitude (0-1).</summary>
    void PlayDefault(double volume);

    /// <summary>Plays the bundled countdown tick at <paramref name="volume"/>, an amplitude (0-1).</summary>
    void PlayTick(double volume) => PlayDefault(volume);

    /// <summary>Plays the file at <paramref name="volume"/>, an amplitude (0-1). Throws if it can't be played.</summary>
    void PlayFile(string path, double volume);

    /// <summary><see cref="PlayFile"/> for a countdown tick: it doesn't stop an alert's file, and falls back to the tick.</summary>
    void PlayTickFile(string path, double volume) => PlayFile(path, volume);
}

/// <summary>
/// Alert sounds: the caller's file when one is set and exists, otherwise the bundled default, at the caller's volume
/// setting (turned into an amplitude by <see cref="SoundDefaults.AmplitudeOf"/>).
/// Never throws; a sound that can't play is logged and skipped.
/// </summary>
internal sealed class SoundService(ISoundBackend backend, Func<string, bool>? fileExists = null) : ISoundService
{
    private readonly Func<string, bool> _fileExists = fileExists ?? File.Exists;

    public void Play(string? file = null, double volume = SoundDefaults.Volume) => PlayCore(file, volume, tick: false);

    public void PlayTick(string? file = null, double volume = SoundDefaults.Volume) => PlayCore(file, volume, tick: true);

    private void PlayCore(string? file, double volume, bool tick)
    {
        volume = SoundDefaults.Clamp(volume);
        if (volume <= 0)
        {
            return;
        }
        var amplitude = SoundDefaults.AmplitudeOf(volume);
        try
        {
            if (!string.IsNullOrWhiteSpace(file) && _fileExists(file))
            {
                try
                {
                    if (tick)
                    {
                        backend.PlayTickFile(file, amplitude);
                    }
                    else
                    {
                        backend.PlayFile(file, amplitude);
                    }
                    return;
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning($"Custom alert sound failed, using the default: {ex.Message}");
                }
            }
            if (tick)
            {
                backend.PlayTick(amplitude);
            }
            else
            {
                backend.PlayDefault(amplitude);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Alert sound failed: {ex.Message}");
        }
    }
}

/// <summary>
/// Real playback. Alerts and countdown ticks have players of their own, so neither cuts the other off: a new sound
/// replaces only the one of its own kind. The built-in sounds are generated WAVs (<see cref="WaveSound"/>); custom
/// files (wav/mp3) use WPF's <see cref="MediaPlayer"/>, which has a volume. Every player is closed once its sound has
/// ended or been replaced. Call on the UI thread.
/// </summary>
internal sealed class SystemSoundBackend : ISoundBackend
{
    /// <summary>Starts a custom file, calling <c>failed</c> if it turns out not to play.</summary>
    internal delegate IDisposable FilePlayer(string path, double volume, Action<Exception?> failed);

    private readonly Func<byte[], IDisposable> _playWav;
    private readonly FilePlayer _playFile;
    private IDisposable? _chime;
    private IDisposable? _tick;
    private IDisposable? _alertFile;
    private IDisposable? _tickFile;

    public SystemSoundBackend()
        : this(WaveSound.Play, PlayMedia)
    {
    }

    internal SystemSoundBackend(Func<byte[], IDisposable> playWav, FilePlayer playFile)
    {
        _playWav = playWav;
        _playFile = playFile;
    }

    public void PlayDefault(double volume) => Replace(ref _chime, () => _playWav(DefaultSound.CreateWav(volume)));

    public void PlayTick(double volume) => Replace(ref _tick, () => _playWav(DefaultSound.CreateTickWav(volume)));

    public void PlayFile(string path, double volume) =>
        Replace(ref _alertFile, () => _playFile(path, volume, e => FallBack(e, () => PlayDefault(volume))));

    public void PlayTickFile(string path, double volume) =>
        Replace(ref _tickFile, () => _playFile(path, volume, e => FallBack(e, () => PlayTick(volume))));

    private static void Replace(ref IDisposable? playing, Func<IDisposable> start)
    {
        playing?.Dispose();
        playing = null;
        playing = start();
    }

    /// <summary>A custom file that opens but can't be decoded is only found out later, away from <see cref="SoundService"/>.</summary>
    private static void FallBack(Exception? failure, Action builtIn)
    {
        Trace.TraceWarning($"Custom alert sound failed, using the default: {failure?.Message}");
        try
        {
            builtIn();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Alert sound failed: {ex.Message}");
        }
    }

    private static IDisposable PlayMedia(string path, double volume, Action<Exception?> failed)
    {
        var player = new MediaPlayer();
        player.MediaEnded += (_, _) => player.Close();
        player.MediaFailed += (_, e) =>
        {
            player.Close();
            failed(e.ErrorException);
        };
        player.Open(new Uri(Path.GetFullPath(path)));
        player.Volume = Math.Clamp(volume, 0, 1);
        player.Play();
        return new ClosingPlayer(player);
    }

    private sealed class ClosingPlayer(MediaPlayer player) : IDisposable
    {
        public void Dispose() => player.Close();
    }
}
