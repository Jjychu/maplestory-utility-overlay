using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using MapleOverlay.Core.Settings;
using Microsoft.VisualBasic.FileIO;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>Where fights are kept. Replaced by a fake in tests.</summary>
public interface IFightStore
{
    string Folder { get; }

    /// <summary>Writes one fight. Called off the UI thread, one at a time; may throw.</summary>
    void Save(SavedFight fight);

    /// <summary>Writes one fight and the picture taken at its start (a JPEG). A picture that can't be written doesn't cost the fight.</summary>
    void Save(SavedFight fight, byte[]? picture) => Save(fight);

    /// <summary>The newest saved fight that can be read, or null.</summary>
    SavedFight? LoadLast();

    /// <summary>The names of the saved fights, newest first; empty if the folder can't be read.</summary>
    IReadOnlyList<string> List();

    /// <summary>One fight by its name in <see cref="List"/>, or null if it can't be read.</summary>
    SavedFight? Load(string name);

    /// <summary>The picture taken at the start of a fight, or null.</summary>
    byte[]? Picture(string name) => null;

    /// <summary>Names a fight; null or blank takes the name away. May throw.</summary>
    void Rename(string name, string? title)
    {
    }

    /// <summary>Keeps the player's notes with a fight; null or blank takes them away. May throw.</summary>
    void SetNotes(string name, string? notes)
    {
    }

    /// <summary>Puts a fight in a group; null or blank takes it out. A group is there as long as a fight is in it. May throw.</summary>
    void SetGroup(string name, string? group)
    {
    }

    /// <summary>Names the boss of a fight; null or blank takes it away. May throw.</summary>
    void SetBoss(string name, string? boss)
    {
    }

    /// <summary>Keeps which phases the player merged and deleted; nulls take that back. May throw.</summary>
    void SetPhases(string name, IReadOnlyList<double>? joined, IReadOnlyList<HpStretch>? deleted)
    {
    }

    /// <summary>Keeps the stretches the player marked as transitions; null takes them all back. May throw.</summary>
    void SetTransitions(string name, IReadOnlyList<HpStretch>? marked)
    {
    }

    /// <summary>Keeps when the bursts began that the stats leave out; null counts them all again. May throw.</summary>
    void SetIgnoredBursts(string name, IReadOnlyList<double>? starts)
    {
    }

    /// <summary>Keeps the names of a fight's phases; null takes them all away. May throw.</summary>
    void SetPhaseNames(string name, IReadOnlyList<PhaseName>? phases)
    {
    }

    /// <summary>Links a video file to a fight, with the second at which the fight starts in it; null takes the link away. May throw.</summary>
    void SetRecording(string name, string? path, double? start)
    {
    }

    /// <summary>Keeps a temporary fight for good, as any other change to it does. May throw.</summary>
    void Keep(string name)
    {
    }

    /// <summary>Deletes the oldest temporary fights but the newest <paramref name="most"/>.</summary>
    void TrimTemporary(int most)
    {
    }

    /// <summary>Deletes a fight and its picture. May throw.</summary>
    void Delete(string name)
    {
    }

    /// <summary>Deletes the picture and keeps the fight. May throw.</summary>
    void DeletePicture(string name)
    {
    }
}

/// <summary>
/// One JSON file for each fight, named by the local date and time it started, or was made from a video. A file is written under another name and
/// moved into place, so a half-written one is never taken for a fight. The picture is beside it under the same name.
/// Only what the player deletes and temporary fights are deleted, and they go to the Recycle Bin.
/// </summary>
/// <param name="recycle">Moves a file to the Recycle Bin.</param>
public sealed class FightFileStore(string folder, Action<string>? recycle = null) : IFightStore
{
    private readonly Action<string> _recycle = recycle ?? (path => FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin));

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary><c>%APPDATA%\MapleOverlay\fights</c>, beside the settings file.</summary>
    public static string DefaultFolder { get; } = Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "fights");

    public string Folder { get; } = folder ?? throw new ArgumentNullException(nameof(folder));

    public void Save(SavedFight fight) => Save(fight, null);

    public void Save(SavedFight fight, byte[]? picture)
    {
        ArgumentNullException.ThrowIfNull(fight);
        Directory.CreateDirectory(Folder);
        var name = fight.Made.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        var path = Path.Combine(Folder, name + ".json");
        for (var i = 2; File.Exists(path); i++) // the clock was set back, or two in one second
        {
            path = Path.Combine(Folder, $"{name}-{i}.json");
        }
        Write(path, JsonSerializer.SerializeToUtf8Bytes(fight, Options), replace: false);
        if (picture is null)
        {
            return;
        }
        try
        {
            Write(Path.ChangeExtension(path, PictureType), picture, replace: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Couldn't save the picture of the fight: {ex.Message}");
        }
    }

    private const string PictureType = ".jpg";

    public byte[]? Picture(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        try
        {
            var path = PathOf(name, PictureType);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Couldn't read the picture of the fight {name}: {ex.Message}");
            return null;
        }
    }

    public void Rename(string name, string? title) => Set(name, ("title", Word(title)));

    public void SetNotes(string name, string? notes) => Set(name, ("notes", Word(notes)));

    public void SetGroup(string name, string? group) => Set(name, ("group", Word(group)));

    public void SetBoss(string name, string? boss) => Set(name, ("boss", Word(boss)));

    public void SetPhases(string name, IReadOnlyList<double>? joined, IReadOnlyList<HpStretch>? deleted) => Set(name,
        ("joinedPhases", joined is { Count: > 0 } ? JsonSerializer.SerializeToNode(joined, Options) : null),
        ("deletedPhases", deleted is { Count: > 0 } ? JsonSerializer.SerializeToNode(deleted, Options) : null));

    public void SetTransitions(string name, IReadOnlyList<HpStretch>? marked) =>
        Set(name, ("markedTransitions", marked is { Count: > 0 } ? JsonSerializer.SerializeToNode(marked, Options) : null));

    public void SetIgnoredBursts(string name, IReadOnlyList<double>? starts) =>
        Set(name, ("ignoredBursts", starts is { Count: > 0 } ? JsonSerializer.SerializeToNode(starts, Options) : null));

    public void SetPhaseNames(string name, IReadOnlyList<PhaseName>? phases) =>
        Set(name, ("phaseNames", phases is { Count: > 0 } ? JsonSerializer.SerializeToNode(phases, Options) : null));

    public void SetRecording(string name, string? path, double? start)
    {
        var video = Word(path);
        Set(name, ("recording", video), ("recordingStart", video is not null && start is { } at ? JsonValue.Create(at) : null));
    }

    public void Keep(string name) => Set(name);

    public void TrimTemporary(int most)
    {
        foreach (var name in List().Where(n => Load(n) is { Temporary: true }).Skip(Math.Max(most, 1)).ToList())
        {
            try
            {
                if (Load(name) is { Temporary: true }) // not kept meanwhile
                {
                    Delete(name);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                Trace.TraceWarning($"Couldn't delete the temporary fight {name}: {ex.Message}");
            }
        }
    }

    private static JsonNode? Word(string? text) => string.IsNullOrWhiteSpace(text) ? null : JsonValue.Create(text.Trim());

    // Only these fields are touched, a null one taken out: whatever else the file holds stays as it was written. A fight the
    // player has done something with is no longer temporary.
    private void Set(string name, params (string Field, JsonNode? Value)[] fields)
    {
        ArgumentNullException.ThrowIfNull(name);
        var path = PathOf(name, ".json");
        var file = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        file.Remove("temporary");
        foreach (var (field, value) in fields)
        {
            file.Remove(field);
            if (value is not null)
            {
                file[field] = value;
            }
        }
        Write(path, JsonSerializer.SerializeToUtf8Bytes(file, Options), replace: true);
    }

    public void Delete(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        DeletePicture(name); // first: if it fails, the fight is still there to try again
        _recycle(PathOf(name, ".json"));
    }

    public void DeletePicture(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var path = PathOf(name, PictureType);
        if (File.Exists(path))
        {
            _recycle(path);
        }
    }

    private string PathOf(string name, string type) => Path.Combine(Folder, name + type);

    private static void Write(string path, byte[] bytes, bool replace)
    {
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, replace);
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
        return Names().Select(Load).FirstOrDefault(f => f is not null);
    }

    public IReadOnlyList<string> List()
    {
        try
        {
            return Directory.Exists(Folder) ? Names() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Couldn't list the saved fights: {ex.Message}");
            return [];
        }
    }

    public SavedFight? Load(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        try
        {
            return JsonSerializer.Deserialize<SavedFight>(File.ReadAllBytes(Path.Combine(Folder, name + ".json")), Options)
                is { Version: <= SavedFight.CurrentVersion } fight ? fight : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Couldn't read the saved fight {name}: {ex.Message}");
            return null;
        }
    }

    private List<string> Names() =>
        [.. Directory.EnumerateFiles(Folder, "*.json").Select(p => Path.GetFileNameWithoutExtension(p)).OrderByDescending(n => n, StringComparer.Ordinal)];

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
