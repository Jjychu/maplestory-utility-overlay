using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Ready-flash thresholds for the quickslot detector, kept in <c>quickslot-thresholds.json</c> in the calibration
/// folder (next to the profile folders, which the profile store ignores because it is a file). Example:
/// <code>
/// {
///   "thresholdOverride": null,
///   "profiles": { "1280x720_default": { "skill-notifier-1": 172.5 } }
/// }
/// </code>
/// <c>thresholdOverride</c> (a mean grey level, 0-255 exclusive of 0) replaces every cell's threshold when set, so a
/// player can fix a bad calibration by hand. <c>profiles</c> holds per-cell thresholds from
/// <c>ReadyFlashCalibrator</c>, keyed by profile folder name and skill (template) id; nothing writes them yet, so
/// cells use the detector's default until a calibration step for the flash exists. Invalid numbers are ignored.
/// </summary>
internal sealed class QuickslotThresholds
{
    public const string FileName = "quickslot-thresholds.json";

    /// <summary>Applies to every cell when set.</summary>
    public double? ThresholdOverride { get; set; }

    /// <summary>Calibrated thresholds: profile folder name (e.g. <c>1280x720_default</c>) to skill id to threshold.</summary>
    public Dictionary<string, Dictionary<string, double>> Profiles { get; set; } = [];

    /// <summary>No override, no calibrated thresholds.</summary>
    public static QuickslotThresholds Default => new();

    /// <summary>The override if it is a usable grey level, else null.</summary>
    public double? ValidOverride => IsLevel(ThresholdOverride) ? ThresholdOverride : null;

    /// <summary>The calibrated threshold for <paramref name="skillId"/> in profile <paramref name="profile"/>, if any and usable.</summary>
    public double? For(string profile, string skillId) =>
        Profiles.TryGetValue(profile, out var cells) && cells is not null && cells.TryGetValue(skillId, out var t) && IsLevel(t)
            ? t
            : null;

    /// <summary>Reads the file in <paramref name="calibrationRoot"/>. A missing or unreadable file gives <see cref="Default"/> (logged).</summary>
    public static QuickslotThresholds Load(string calibrationRoot)
    {
        var path = Path.Combine(calibrationRoot, FileName);
        try
        {
            if (!File.Exists(path))
            {
                return Default;
            }
            var loaded = JsonSerializer.Deserialize<QuickslotThresholds>(File.ReadAllText(path), SettingsJson.Options);
            if (loaded is null)
            {
                return Default;
            }
            loaded.Profiles ??= [];
            return loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Trace.TraceWarning($"Couldn't read {path}; using the default quickslot thresholds: {ex.Message}");
            return Default;
        }
    }

    private static bool IsLevel(double? value) => value is { } v && double.IsFinite(v) && v > 0 && v <= 255;
}
