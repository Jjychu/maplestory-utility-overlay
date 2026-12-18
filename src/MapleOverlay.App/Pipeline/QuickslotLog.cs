using System.Diagnostics;
using System.Globalization;
using System.IO;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// An opt-in record of what the ready-flash detector saw in every watched cell, frame by frame, for finding out why a
/// flash was missed (<c>covered</c>: the bar was taken as covered, so the frame was ignored). Turned on by setting the <see cref="Variable"/> environment variable to 1; the file is started
/// over at each launch and holds only skill ids, brightness numbers and cell positions. Capture thread only.
/// </summary>
internal sealed class QuickslotLog(TextWriter writer) : IDisposable
{
    public const string Variable = "MAPLEOVERLAY_DETECTION_LOG";

    /// <summary>About two hours of four watched skills; logging stops there.</summary>
    internal const int MaxRows = 500_000;

    private const int FlushEveryFrames = 15;

    public const string Header = "seconds,gap_ms,skill,x,y,grey,threshold,level,ready_level,armed,ready,fired,covered,cooldown,read,look";

    private TimeSpan? _last;
    private int _rows;
    private int _frames;
    private bool _started;
    private bool _closed;

    /// <summary>The log in the app's data folder, or null when it isn't asked for or can't be opened.</summary>
    public static QuickslotLog? FromEnvironment(string directory)
    {
        if (Environment.GetEnvironmentVariable(Variable) != "1")
        {
            return null;
        }
        try
        {
            Directory.CreateDirectory(directory);
            var file = new FileStream(Path.Combine(directory, "detection-log.csv"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            return new QuickslotLog(new StreamWriter(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"The detection log can't be written: {ex.Message}");
            return null;
        }
    }

    public void Record(TimeSpan timestamp, IReadOnlyList<QuickslotCellReading> cells, bool covered)
    {
        if (_closed || _rows >= MaxRows)
        {
            return;
        }
        if (!_started)
        {
            writer.WriteLine(Header);
            _started = true;
        }
        var gap = _last is { } last ? (timestamp - last).TotalMilliseconds : 0;
        _last = timestamp;
        foreach (var c in cells)
        {
            writer.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{timestamp.TotalSeconds:0.000},{gap:0},{c.SkillId},{c.Box.X},{c.Box.Y},{c.Brightness:0.0},{c.Threshold:0},{c.Level:0.0},{c.ReadyLevel:0.0},{(c.Armed ? 1 : 0)},{(c.Ready ? 1 : 0)},{(c.Fired ? 1 : 0)},{(covered ? 1 : 0)},{c.Cooldown},{c.CooldownRead},{c.Look}"));
            _rows++;
        }
        if (++_frames % FlushEveryFrames == 0)
        {
            writer.Flush();
        }
    }

    public void Dispose()
    {
        if (!_closed)
        {
            _closed = true;
            writer.Dispose();
        }
    }
}
