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
/// Loaded once in the constructor. A missing file starts empty. A file that isn't valid JSON, has the wrong shape
/// or a schema version this build doesn't know is moved aside to
/// <c>settings.json.&lt;reason&gt;-&lt;utc time&gt;.bak</c> and the store starts empty. Every
/// <see cref="ISettingsSection.Set{T}"/> saves the whole file atomically (write a temp file, then replace).
/// Sections nobody reads (e.g. a module that was removed) are kept as-is. Thread-safe.
/// <para>
/// A file that can't be read (another program holds it) is retried briefly. If that fails the store starts empty,
/// but the file is neither renamed nor overwritten: everything set during the run was worked out from empty settings
/// (the App saves a first character at once, and keeps its list in memory), so it must not replace what the player
/// has, not even section by section. See <see cref="SettingsLoadState.Unavailable"/>.
/// </para>
/// <para>
/// A refused save is retried in the background until it works, always with the latest values, and once more as the
/// process exits.
/// </para>
/// </summary>
public sealed partial class SettingsStore : ISettingsStore
{
    /// <summary>The schema version this build writes. Bump it (and add a migration in Load) on breaking changes.</summary>
    public const int CurrentSchemaVersion = 1;

    private const string SchemaVersionProperty = "schemaVersion";
    private const string GlobalProperty = "global";
    private const string ModulesProperty = "modules";

    // _io is held while the file is read or written, _gate only while the sections in memory are. Take _io first.
    private readonly object _io = new();
    private readonly object _gate = new();
    private readonly IClock _clock;
    private readonly Action<Exception> _onError;
    private readonly SettingsRetry _retry;
    private readonly Dictionary<string, JsonObject> _global = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JsonObject> _modules = new(StringComparer.Ordinal);

    // Guarded by _gate: the number of changes made, and how many of them are on disk.
    private long _version;
    private long _savedVersion;

    // Guarded by _io.
    private volatile SettingsLoadState _loadState;
    private bool _leaveFileAlone;
    private bool _saveRefused;
    private bool _retryScheduled;
    private int _retries;

    /// <param name="path">Full path of the settings file. Tests pass a temp path.</param>
    /// <param name="clock">Used to timestamp backups of a bad file.</param>
    /// <param name="onError">
    /// Receives load, save and read problems, on whichever thread met them; defaults to <see cref="Trace"/>.
    /// </param>
    /// <param name="retry">How to wait for a file another program holds; the defaults suit the app.</param>
    public SettingsStore(string path, IClock clock, Action<Exception>? onError = null, SettingsRetry? retry = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(clock);
        FilePath = Path.GetFullPath(path);
        _clock = clock;
        _onError = onError ?? (ex => Trace.TraceError("Settings: {0}", ex));
        _retry = retry ?? new SettingsRetry();
        Load();
    }

    /// <summary><c>%AppData%/MapleOverlay/settings.json</c>.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MapleOverlay", "settings.json");

    public string FilePath { get; }

    /// <summary>
    /// Whether the player's settings were loaded. <see cref="SettingsLoadState.Unavailable"/> can still change during
    /// the run, if the file turns out to be bad (it is then put aside) or is gone.
    /// </summary>
    public SettingsLoadState LoadState => _loadState;

    /// <summary>Where a bad file was put aside, or null if none was.</summary>
    public string? BackupPath { get; private set; }

    /// <summary>
    /// Where this run's changes are kept while <see cref="LoadState"/> is <see cref="SettingsLoadState.Unavailable"/>
    /// (a whole settings file, never read by the app), or null if there are none.
    /// </summary>
    public string? UnsavedPath { get; private set; }

    /// <summary>True while a value has not reached the disk, i.e. a save was refused and is being retried.</summary>
    public bool HasUnsavedChanges
    {
        get
        {
            lock (_gate)
            {
                return _version != _savedVersion;
            }
        }
    }

    /// <summary>
    /// Writes changes that haven't reached the disk, retrying for up to about half a second. Call it before quitting;
    /// it does nothing when everything is saved. Returns false if the file still can't be written.
    /// </summary>
    public bool Flush()
    {
        foreach (var delay in _retry.FlushDelays)
        {
            if (TrySave())
            {
                return true;
            }
            _retry.Wait(delay);
        }
        return TrySave();
    }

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
        lock (_io)
        {
            var file = ReadFile();
            foreach (var delay in _retry.LoadDelays)
            {
                if (file.Unreadable is null)
                {
                    break;
                }
                _retry.Wait(delay);
                file = ReadFile();
            }

            if (file.Unreadable is not null)
            {
                _loadState = SettingsLoadState.Unavailable;
                _onError(new SettingsException(
                    $"Couldn't read '{FilePath}'. Starting with empty settings; the file is left as it is.", file.Unreadable));
            }
            else if (file.Problem is not null)
            {
                _loadState = PutAside(file) ? SettingsLoadState.BadFileReplaced : SettingsLoadState.Unavailable;
            }
            else
            {
                lock (_gate)
                {
                    CopyInto(file.Global, _global);
                    CopyInto(file.Modules, _modules);
                }
            }
        }
    }

    private static void CopyInto(Dictionary<string, JsonObject> from, Dictionary<string, JsonObject> into)
    {
        foreach (var (key, section) in from)
        {
            into[key] = section;
        }
    }

    /// <summary>What one look at the file gave. Nothing set but the sections: it is fine, or missing.</summary>
    private sealed class FileContents
    {
        public Dictionary<string, JsonObject> Global { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, JsonObject> Modules { get; } = new(StringComparer.Ordinal);

        public bool Missing { get; init; }

        /// <summary>Why the file couldn't be read. Says nothing about its contents, which may be fine.</summary>
        public Exception? Unreadable { get; init; }

        /// <summary>The backup reason, if the file was read but can't be used.</summary>
        public string? Problem { get; set; }

        public SettingsException? ProblemDetails { get; set; }
    }

    private FileContents ReadFile()
    {
        string text;
        try
        {
            // Not File.Exists first: it also says no when access is refused. This shares the file for reading only, so
            // one that is being written counts as unreadable instead of as corrupt.
            text = File.ReadAllText(FilePath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new FileContents { Missing = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileContents { Unreadable = ex };
        }

        var file = new FileContents();
        try
        {
            Parse(text, file);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) // the latter: a key given twice
        {
            file.Problem = "corrupt";
            file.ProblemDetails = new SettingsException($"'{FilePath}' is not valid JSON.", ex);
        }
        return file;
    }

    /// <summary>Fills the file's sections, or its problem if it can't be used.</summary>
    private void Parse(string text, FileContents file)
    {
        var root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        if (root is not JsonObject rootObject)
        {
            Reject(file, "corrupt", "the top level is not a JSON object");
            return;
        }

        if (rootObject[SchemaVersionProperty] is not JsonValue versionNode
            || !versionNode.TryGetValue<int>(out var version)
            || version < 1)
        {
            Reject(file, "corrupt", $"'{SchemaVersionProperty}' is missing or invalid");
            return;
        }
        if (version > CurrentSchemaVersion)
        {
            Reject(
                file,
                $"v{version}",
                $"schema version {version} is newer than this build understands ({CurrentSchemaVersion})");
            return;
        }
        // Migrations from older schema versions go here once there is more than one version.

        if (!ReadSections(rootObject, GlobalProperty, file.Global) || !ReadSections(rootObject, ModulesProperty, file.Modules))
        {
            Reject(file, "corrupt", $"'{GlobalProperty}' and '{ModulesProperty}' must be objects of objects");
        }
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

    private void Reject(FileContents file, string reason, string message)
    {
        file.Problem = reason;
        file.ProblemDetails = new SettingsException($"'{FilePath}' can't be used: {message}.");
    }

    /// <summary>Moves a bad file to a backup, or copies it if it can't be moved. False if neither worked.</summary>
    private bool PutAside(FileContents bad)
    {
        _onError(bad.ProblemDetails!);
        var backup = FreePath(bad.Problem!);
        try
        {
            try
            {
                File.Move(FilePath, backup);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                File.Copy(FilePath, backup); // enough: a program reading the file refuses a move but not this
            }
            BackupPath = backup;
            _onError(new SettingsException($"Kept the unusable settings file as '{backup}' and started fresh."));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _onError(new SettingsException(
                $"Couldn't back up '{FilePath}'. Starting with empty settings; the file is left as it is.", ex));
            return false;
        }
    }

    /// <summary>An unused <c>settings.json.&lt;reason&gt;-&lt;utc time&gt;.bak</c>.</summary>
    private string FreePath(string reason)
    {
        var stamp = _clock.UtcNow.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var path = $"{FilePath}.{reason}-{stamp}.bak";
        for (var i = 2; File.Exists(path); i++)
        {
            path = $"{FilePath}.{reason}-{stamp}-{i}.bak";
        }
        return path;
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

    /// <summary>
    /// Writes the latest values unless they are on disk already. If the write is refused, reports it (once until a
    /// save works again) and leaves it to a background retry. Returns whether everything is saved.
    /// </summary>
    private bool TrySave()
    {
        lock (_io)
        {
            JsonObject root;
            long version;
            lock (_gate)
            {
                if (_version == _savedVersion)
                {
                    return true;
                }
                version = _version;
                root = new JsonObject
                {
                    [SchemaVersionProperty] = CurrentSchemaVersion,
                    [GlobalProperty] = ToJson(_global),
                    [ModulesProperty] = ToJson(_modules),
                };
            }

            var target = SaveTarget();
            try
            {
                Write(root, target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!_saveRefused)
                {
                    _saveRefused = true;
                    AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
                    _onError(new SettingsException($"Couldn't save '{target}'; trying again until it works.", ex));
                }
                ScheduleRetry();
                return false;
            }

            lock (_gate)
            {
                _savedVersion = version;
            }
            _retries = 0;
            if (_saveRefused)
            {
                _saveRefused = false;
                AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
                Trace.TraceInformation("Settings: the refused save has worked now.");
            }
            if (target == FilePath && UnsavedPath is { } unsaved)
            {
                UnsavedPath = null; // all of it is in the settings file now
                DeleteQuietly(unsaved);
            }
            return true;
        }
    }

    /// <summary>
    /// The settings file, or this run's own file while the settings file holds something that wasn't loaded. Looks
    /// again first: a file that is bad after all can be put aside, and one that is gone has nothing to lose.
    /// Callers hold _io.
    /// </summary>
    private string SaveTarget()
    {
        if (_loadState == SettingsLoadState.Unavailable && !_leaveFileAlone)
        {
            var file = ReadFile();
            if (file.Missing)
            {
                _loadState = SettingsLoadState.Loaded;
            }
            else if (file.Problem is not null)
            {
                if (PutAside(file))
                {
                    _loadState = SettingsLoadState.BadFileReplaced;
                }
            }
            else if (file.Unreadable is null)
            {
                _leaveFileAlone = true; // the player's settings are fine: nothing from this run may replace them
            }
        }
        return _loadState == SettingsLoadState.Unavailable ? UnsavedPath ??= FreePath("unsaved") : FilePath;
    }

    private static void Write(JsonObject root, string path)
    {
        var tempPath = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
                {
                    root.WriteTo(writer);
                }
                stream.Flush(flushToDisk: true);
            }
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DeleteQuietly(tempPath);
            throw;
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a temp file is overwritten by the next save, an old copy does no harm.
        }
    }

    // Callers hold _io.
    private void ScheduleRetry()
    {
        if (_retryScheduled)
        {
            return;
        }
        _retryScheduled = true;
        var delay = _retry.SaveDelays[Math.Min(_retries++, _retry.SaveDelays.Count - 1)];
        _retry.Schedule(delay, () =>
        {
            lock (_io)
            {
                _retryScheduled = false;
                TrySave();
            }
        });
    }

    // Only listened to while a save is refused, so a store with nothing to write isn't kept alive.
    private void OnProcessExit(object? sender, EventArgs e)
    {
        if (!Flush())
        {
            _onError(new SettingsException($"The last changes to '{FilePath}' could not be saved before quitting."));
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
                store._version++;
            }
            store.TrySave();
        }
    }
}

/// <summary>A problem loading or saving settings, reported to the store's error callback.</summary>
public sealed class SettingsException(string message, Exception? inner = null) : Exception(message, inner);
