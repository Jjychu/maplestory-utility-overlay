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
    /// <summary>Plays the bundled default at <paramref name="volume"/> (0-1).</summary>
    void PlayDefault(double volume);

    /// <summary>Plays the file at <paramref name="volume"/> (0-1). Throws if it can't be played.</summary>
    void PlayFile(string path, double volume);
}

/// <summary>
/// The alert sound: the user's custom file when one is set and exists, otherwise the bundled default, at the
/// volume from the alert settings. Never throws; a sound that can't play is logged and skipped.
/// </summary>
internal sealed class SoundService(ISettingsSection settings, ISoundBackend backend, Func<string, bool>? fileExists = null) : ISoundService
{
    private readonly Func<string, bool> _fileExists = fileExists ?? File.Exists;

    public void Play()
    {
        var current = settings.Get<AlertSettings>();
        if (current.Volume <= 0)
        {
            return;
        }
        try
        {
            if (!string.IsNullOrWhiteSpace(current.CustomSoundPath) && _fileExists(current.CustomSoundPath))
            {
                try
                {
                    backend.PlayFile(current.CustomSoundPath, current.Volume);
                    return;
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning($"Custom alert sound failed, using the default: {ex.Message}");
                }
            }
            backend.PlayDefault(current.Volume);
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

    public void PlayFile(string path, double volume)
    {
        _player?.Close();
        var player = new MediaPlayer();
        player.MediaFailed += (_, e) => Trace.TraceWarning($"Alert sound failed: {e.ErrorException?.Message}");
        player.Open(new Uri(Path.GetFullPath(path)));
        player.Volume = Math.Clamp(volume, 0, 1);
        player.Play();
        _player = player;
    }
}
