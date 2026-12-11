using System.Text.Json;
using System.Text.Json.Nodes;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.TestSupport;

/// <summary>
/// A settings section that lives in memory. Values round-trip through the real JSON options, so a
/// settings class that wouldn't survive the file fails here too.
/// </summary>
public sealed class InMemorySettingsSection(string key = "test") : ISettingsSection
{
    private JsonObject? _json;

    public string Key => key;

    /// <summary>How many times <see cref="Set{T}"/> was called.</summary>
    public int SaveCount { get; private set; }

    public T Get<T>() where T : class, new() =>
        _json is null ? new T() : _json.Deserialize<T>(SettingsJson.Options) ?? new T();

    public void Set<T>(T value) where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        _json = JsonSerializer.SerializeToNode(value, value.GetType(), SettingsJson.Options) as JsonObject
            ?? throw new ArgumentException($"{typeof(T).Name} must serialize to a JSON object.", nameof(value));
        SaveCount++;
    }
}
