using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>Where fights are kept. Replaced by a fake in tests.</summary>
public interface IFightStore
{
    string Folder { get; }

    /// <summary>Writes one fight. Called off the UI thread, one at a time; may throw.</summary>
    void Save(SavedFight fight);

    /// <summary>The newest saved fight that can be read, or null.</summary>
    SavedFight? LoadLast();
}

/// <summary>
/// One JSON file for each fight, named by the local date and time it started. A file is written under another name and
/// moved into place, so a half-written one is never taken for a fight. Nothing is ever deleted.
/// </summary>
public sealed class FightFileStore(string folder) : IFightStore
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary><c>%APPDATA%\MapleOverlay\fights</c>, beside the settings file.</summary>
    public static string DefaultFolder { get; } = Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "fights");

    public string Folder { get; } = folder ?? throw new ArgumentNullException(nameof(folder));

    public void Save(SavedFight fight)
    {
        ArgumentNullException.ThrowIfNull(fight);
        Directory.CreateDirectory(Folder);
        var name = fight.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        var path = Path.Combine(Folder, name + ".json");
        for (var i = 2; File.Exists(path); i++) // the clock was set back, or two in one second
        {
            path = Path.Combine(Folder, $"{name}-{i}.json");
        }
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(fight, Options));
            File.Move(temporary, path);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    public SavedFight? LoadLast()
    {
        if (!Directory.Exists(Folder))
        {
            return null;
        }
        var newestFirst = Directory.EnumerateFiles(Folder, "*.json")
            .OrderByDescending(Path.GetFileNameWithoutExtension, StringComparer.Ordinal);
        foreach (var path in newestFirst)
        {
            try
            {
                if (JsonSerializer.Deserialize<SavedFight>(File.ReadAllBytes(path), Options)
                    is { Version: <= SavedFight.CurrentVersion } fight)
                {
                    return fight;
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Couldn't read the saved fight {Path.GetFileName(path)}: {ex.Message}");
            }
        }
        return null;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The disk is failing: the error that led here is the one to report.
        }
    }
}
