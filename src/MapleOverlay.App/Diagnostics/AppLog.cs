using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace MapleOverlay.App.Diagnostics;

/// <summary>
/// Writes everything the app reports through <see cref="Trace"/> to <c>log.txt</c> in the settings folder, so a player
/// can send it with a bug report. It stays on their PC. Past <see cref="DefaultMaxBytes"/> the file becomes
/// <c>log.old.txt</c> and a new one is started. A log that can't be written is skipped, never an error.
/// </summary>
internal sealed class AppLog : TraceListener
{
    public const string FileName = "log.txt";
    public const string OldFileName = "log.old.txt";
    public const long DefaultMaxBytes = 1024 * 1024;

    private readonly string _path;
    private readonly string _oldPath;
    private readonly long _maxBytes;
    private readonly Func<DateTime> _now;
    private readonly object _gate = new();
    private readonly StringBuilder _partial = new();

    public AppLog(string directory, long maxBytes = DefaultMaxBytes, Func<DateTime>? now = null)
    {
        _path = Path.Combine(directory, FileName);
        _oldPath = Path.Combine(directory, OldFileName);
        _maxBytes = maxBytes;
        _now = now ?? (() => DateTime.Now);
    }

    public override bool IsThreadSafe => true;

    public override void Write(string? message)
    {
        lock (_gate)
        {
            _partial.Append(message);
        }
    }

    public override void WriteLine(string? message)
    {
        lock (_gate)
        {
            _partial.Append(message);
            var text = _partial.ToString();
            _partial.Clear();
            Append(text);
        }
    }

    // The base class writes "MapleOverlay Error: 0 : " first; the level alone reads better.
    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message) =>
        WriteLine($"{eventType}: {message}");

    public override void TraceEvent(
        TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args) =>
        TraceEvent(eventCache, source, eventType, id,
            args is null || format is null ? format : string.Format(CultureInfo.InvariantCulture, format, args));

    private void Append(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var file = new FileInfo(_path);
            if (file.Exists && file.Length >= _maxBytes)
            {
                File.Move(_path, _oldPath, overwrite: true);
            }
            var time = _now().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            File.AppendAllText(_path, $"{time} {text}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
