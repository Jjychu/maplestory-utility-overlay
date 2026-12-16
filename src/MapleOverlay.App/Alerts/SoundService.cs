using System.Diagnostics;
using System.IO;
using System.Media;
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
                    backend.PlayFile(file, amplitude);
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
/// Real playback. The default is a generated WAV played with <see cref="SoundPlayer"/> (async, no window);
/// custom files (wav/mp3) use WPF's <see cref="MediaPlayer"/>, which has a volume. Call on the UI thread.
/// </summary>
internal sealed class SystemSoundBackend : ISoundBackend
{
    private MediaPlayer? _player;
    private SoundPlayer? _defaultPlayer;

    public void PlayDefault(double volume)
    {
        _defaultPlayer?.Dispose();
        _defaultPlayer = new SoundPlayer(new MemoryStream(DefaultSound.CreateWav(volume)));
        _defaultPlayer.Play();
    }

    public void PlayTick(double volume)
    {
        _defaultPlayer?.Dispose();
        _defaultPlayer = new SoundPlayer(new MemoryStream(DefaultSound.CreateTickWav(volume)));
        _defaultPlayer.Play();
    }

    public void PlayFile(string path, double volume)
    {
        _player?.Close();
        var player = new MediaPlayer();
        player.MediaFailed += (_, e) =>
        {
            Trace.TraceWarning($"Custom alert sound failed, using the default: {e.ErrorException?.Message}");
            PlayDefault(volume);
        };
        player.Open(new Uri(Path.GetFullPath(path)));
        player.Volume = Math.Clamp(volume, 0, 1);
        player.Play();
        _player = player;
    }
}
