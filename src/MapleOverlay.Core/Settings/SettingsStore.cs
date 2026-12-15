using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MapleOverlay.Core.Settings;

/// <summary>
/// JSON settings file, by default <c>%AppData%/MapleOverlay/settings.json</c>:
/// <code>
/// { "schemaVersion": 1, "global": { "&lt;key&gt;": { ... } }, "modules": { "&lt;module id&gt;": { ... } } }
/// </code>
/// Loaded once in the constructor. A missing file starts empty. A file that can't be read, isn't valid
/// JSON, has the wrong shape or a schema version this build doesn't know is moved aside to
/// <c>settings.json.&lt;reason&gt;-&lt;utc time&gt;.bak</c> and the store starts empty. Every
/// <see cref="ISettingsSection.Set{T}"/> saves the whole file atomically (write a temp file, then replace).
/// Sections nobody reads (e.g. a module that was removed) are kept as-is. Thread-safe.
/// </summary>
public sealed partial class SettingsStore : ISettingsStore
{
    /// <summary>The schema version this build writes. Bump it (and add a migration in Load) on breaking changes.</summary>
    public const int CurrentSchemaVersion = 1;

    private const string SchemaVersionProperty = "schemaVersion";
    private const string GlobalProperty = "global";
    private const string ModulesProperty = "modules";

    private readonly object _gate = new();
    private readonly IClock _clock;
    private readonly Action<Exception> _onError;
    private readonly Dictionary<string, JsonObject> _global = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JsonObject> _modules = new(StringComparer.Ordinal);

    /// <param name="path">Full path of the settings file. Tests pass a temp path.</param>
    /// <param name="clock">Used to timestamp backups of a bad file.</param>
    /// <param name="onError">Receives load, save and read problems; defaults to <see cref="Trace"/>.</param>
    public SettingsStore(string path, IClock clock, Action<Exception>? onError = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(clock);
        FilePath = Path.GetFullPath(path);
        _clock = clock;
        _onError = onError ?? (ex => Trace.TraceError("Settings: {0}", ex));
        Load();
    }

    /// <summary><c>%AppData%/MapleOverlay/settings.json</c>.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MapleOverlay", "settings.json");

    public string FilePath { get; }

    /// <summary>Where a bad file was moved to while loading, or null if none was.</summary>
    public string? BackupPath { get; private set; }

    public ISettingsSection Global(string key) => new Section(this, _global, ValidateKey(key));

    public ISettingsSection Module(string moduleId) => new Section(this, _modules, ValidateKey(moduleId));

    /// <summary>True for keys made of lowercase letters, digits and single hyphens (the module id rule).</summary>
    public static bool IsValidKey(string? key) => key is not null && ValidKey().IsMatch(key);

    private static string ValidateKey(string key)
    {
        if (!IsValidKey(key))
        {
            throw new ArgumentException(
                $"Settings key '{key}' is invalid: use lowercase letters, digits and single hyphens.", nameof(key));
        }
        return key;
    }

    private void Load()
    {
        if (!File.Exists(FilePath))
        {
            return;
        }

        string? problem;
        try
        {
            problem = Parse(File.ReadAllText(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _onError(new SettingsException($"Couldn't read '{FilePath}'.", ex));
            problem = "unreadable";
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) // the latter: a key given twice
        {
            _onError(new SettingsException($"'{FilePath}' is not valid JSON.", ex));
            problem = "corrupt";
        }

        if (problem is not null)
        {
            _global.Clear();
            _modules.Clear();
            BackUpBadFile(problem);
        }
    }

    /// <summary>Fills the section maps; returns a backup reason if the file can't be used.</summary>
    private string? Parse(string text)
    {
        var root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        if (root is not JsonObject rootObject)
        {
            return Reject("corrupt", "the top level is not a JSON object");
        }

        if (rootObject[SchemaVersionProperty] is not JsonValue versionNode
            || !versionNode.TryGetValue<int>(out var version)
            || version < 1)
        {
            return Reject("corrupt", $"'{SchemaVersionProperty}' is missing or invalid");
        }
        if (version > CurrentSchemaVersion)
        {
            return Reject(
                $"v{version}",
                $"schema version {version} is newer than this build understands ({CurrentSchemaVersion})");
        }
        // Migrations from older schema versions go here once there is more than one version.

        if (!ReadSections(rootObject, GlobalProperty, _global) || !ReadSections(rootObject, ModulesProperty, _modules))
        {
            return Reject("corrupt", $"'{GlobalProperty}' and '{ModulesProperty}' must be objects of objects");
        }
        return null;
    }

    private static bool ReadSections(JsonObject root, string property, Dictionary<string, JsonObject> into)
    {
        var node = root[property];
        if (node is null)
        {
            return true;
        }
        if (node is not JsonObject sections)
        {
            return false;
        }
        foreach (var (key, value) in sections)
        {
            if (value is not JsonObject section)
            {
                return false;
            }
            var copy = (JsonObject)section.DeepClone();
            _ = copy.ContainsKey(key); // reads the keys now, so a doubled one is found while loading
            into[key] = copy;
        }
        return true;
    }

    private string Reject(string reason, string message)
    {
        _onError(new SettingsException($"'{FilePath}' can't be used: {message}."));
        return reason;
    }

    private void BackUpBadFile(string reason)
    {
        var stamp = _clock.UtcNow.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var backup = $"{FilePath}.{reason}-{stamp}.bak";
        for (var i = 2; File.Exists(backup); i++)
        {
            backup = $"{FilePath}.{reason}-{stamp}-{i}.bak";
        }
        try
        {
            File.Move(FilePath, backup);
            BackupPath = backup;
            _onError(new SettingsException($"Moved the unusable settings file to '{backup}' and started fresh."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _onError(new SettingsException($"Couldn't back up '{FilePath}'; starting fresh anyway.", ex));
        }
    }

    private readonly HashSet<string> _kept = new(StringComparer.Ordinal);

    /// <summary>
    /// A section that can't be read is replaced by defaults on the next save, which would lose it: write it to
    /// <c>settings.json.&lt;key&gt;.unreadable-&lt;utc time&gt;.bak</c> first (once per section per run).
    /// </summary>
    private void KeepUnreadable(string key, JsonObject json)
    {
        lock (_gate)
        {
            if (!_kept.Add(key))
            {
                return;
            }
        }
        var stamp = _clock.UtcNow.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var copy = $"{FilePath}.{key}.unreadable-{stamp}.bak";
        try
        {
            File.WriteAllText(copy, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Trace.TraceWarning("Settings: kept a copy of the unreadable section '{0}' in '{1}'.", key, copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _onError(new SettingsException($"Couldn't keep a copy of the unreadable section '{key}'.", ex));
        }
    }

    // Callers hold _gate.
    private void Save()
    {
        var root = new JsonObject
        {
            [SchemaVersionProperty] = CurrentSchemaVersion,
            [GlobalProperty] = ToJson(_global),
            [ModulesProperty] = ToJson(_modules),
        };
        var tempPath = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
                {
                    root.WriteTo(writer);
                }
                stream.Flush(flushToDisk: true);
            }
            File.Move(tempPath, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _onError(new SettingsException($"Couldn't save '{FilePath}'.", ex));
            try
            {
                File.Delete(tempPath);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Best effort; the next save overwrites it.
            }
        }
    }

    private static JsonObject ToJson(Dictionary<string, JsonObject> sections)
    {
        var json = new JsonObject();
        foreach (var key in sections.Keys.Order(StringComparer.Ordinal))
        {
            json[key] = sections[key].DeepClone();
        }
        return json;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ValidKey();

    private sealed class Section(SettingsStore store, Dictionary<string, JsonObject> sections, string key) : ISettingsSection
    {
        public string Key => key;

        public T Get<T>() where T : class, new()
        {
            JsonObject? json;
            lock (store._gate)
            {
                json = sections.TryGetValue(key, out var stored) ? (JsonObject)stored.DeepClone() : null;
            }
            if (json is null)
            {
                return new T();
            }
            try
            {
                return json.Deserialize<T>(SettingsJson.Options) ?? new T();
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
            {
                // Leave the stored value alone; it is replaced on the next Set, so keep a copy of it first.
                store.KeepUnreadable(key, json);
                store._onError(new SettingsException($"Settings section '{key}' can't be read as {typeof(T).Name}; using defaults.", ex));
                return new T();
            }
        }

        public void Set<T>(T value) where T : class
        {
            ArgumentNullException.ThrowIfNull(value);
            if (JsonSerializer.SerializeToNode(value, value.GetType(), SettingsJson.Options) is not JsonObject json)
            {
                throw new ArgumentException($"{typeof(T).Name} must serialize to a JSON object.", nameof(value));
            }
            lock (store._gate)
            {
                sections[key] = json;
                store.Save();
            }
        }
    }
}

/// <summary>A problem loading or saving settings, reported to the store's error callback.</summary>
public sealed class SettingsException(string message, Exception? inner = null) : Exception(message, inner);
