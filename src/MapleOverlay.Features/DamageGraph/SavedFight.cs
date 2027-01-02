using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>What was recorded.</summary>
public enum FightKind
{
    /// <summary>A fight with a boss HP bar.</summary>
    Boss,

    /// <summary>A Battle Analysis run with no boss bar (the training dummy).</summary>
    Run,
}

/// <summary>One reading of the damage done, written as <c>[seconds, damage]</c>.</summary>
/// <param name="Seconds">Seconds since the fight started.</param>
/// <param name="Damage">Damage points done in this fight so far.</param>
[JsonConverter(typeof(DamageReadingConverter))]
public readonly record struct DamageReading(double Seconds, long Damage);

/// <summary>One reading of the boss's HP, written as <c>[seconds, percent]</c>.</summary>
[JsonConverter(typeof(HpReadingConverter))]
public readonly record struct HpReading(double Seconds, double Percent);

/// <summary>The seconds from one HP reading to another.</summary>
public readonly record struct HpStretch(double From, double To);

/// <summary>A name for the phase that was on at a second of the fight.</summary>
public readonly record struct PhaseName(double At, string Name);

/// <summary>Something that happened during the fight, written as <c>[seconds, type, id]</c>.</summary>
/// <param name="Type">One of <see cref="FightMarkTypes"/>.</param>
/// <param name="Id">The skill's or buff's icon id; null for the bind.</param>
[JsonConverter(typeof(FightMarkConverter))]
public readonly record struct FightMark(double Seconds, string Type, string? Id);

/// <summary>The <see cref="FightMark.Type"/> values. They are in saved files: never change one.</summary>
public static class FightMarkTypes
{
    /// <summary>
    /// A watched skill was used. Using the burst or the mini burst darkens both buttons: a mark of only one of them is that
    /// one's use, and marks of both within a moment are one use whose kind isn't known (as in files saved before the two
    /// were told apart).
    /// </summary>
    public const string SkillUsed = "skill-used";

    public const string BuffAppeared = "buff-appeared";
    public const string BuffDisappeared = "buff-disappeared";
    public const string BindAppeared = "bind-appeared";
    public const string BindEnded = "bind-ended";

    /// <summary>A watched skill came off cooldown. Fights saved before 2026-12-29 have none.</summary>
    public const string SkillReady = "skill-ready";

    /// <summary>
    /// The skill-ready mark right after this one, at the same moment, came of a cooldown that was skipped or reset. In
    /// fights saved before there was this mark, only a ready within a second of the use tells it.
    /// </summary>
    public const string CooldownSkipped = "cooldown-skipped";

    /// <summary>The quickslots couldn't be seen from here on for a moment (no id): what was known of ready skills no longer holds.</summary>
    public const string SkillsUnseen = "skills-unseen";

    /// <summary>Battle Analysis was started again, with damage done before (no id): where a boss's phases part.</summary>
    public const string AnalysisRestarted = "analysis-restarted";
}

/// <summary>
/// A recorded fight as it is saved. It holds readings only, nothing worked out from them: a silence of more than about a
/// second between two readings means the panel or the number couldn't be read then, and is a gap. Never add the
/// character's name.
/// </summary>
public sealed record SavedFight
{
    /// <summary>The format written by this version; a file with a higher one is not read.</summary>
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    [JsonConverter(typeof(FightKindConverter))]
    public required FightKind Kind { get; init; }

    public required DateTimeOffset StartedUtc { get; init; }

    /// <summary>When this was made, for a fight read from a video, which started then as far as the video tells; null for one recorded in play.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? MadeUtc { get; init; }

    /// <summary>What the fights are listed by.</summary>
    [JsonIgnore]
    internal DateTimeOffset Made => MadeUtc ?? StartedUtc;

    /// <summary>A boss fight recorded by itself: only the newest of these are kept, until the player keeps it or adds something to it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Temporary { get; init; }

    /// <summary>What the player named the fight; null for one without a name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }

    /// <summary>What the player wrote about the fight; null for nothing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Notes { get; init; }

    /// <summary>The group the player put the fight in; null for one in no group.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Group { get; init; }

    /// <summary>The boss as the player named it, so that its fights can be compared; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Boss { get; init; }

    /// <summary>The video file of the fight that the player linked; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Recording { get; init; }

    /// <summary>The second of the video at which the fight starts (below 0: it started before the video); null if it isn't known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? RecordingStart { get; init; }

    /// <summary>
    /// Phases the player merged: the second of the first HP reading of each phase that belongs to the one before after all;
    /// null for none. What was read stays as it was.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<double>? JoinedPhases { get; init; }

    /// <summary>Phases the player deleted: the HP readings in these stretches don't count; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HpStretch>? DeletedPhases { get; init; }

    /// <summary>
    /// Every restart of Battle Analysis is in <see cref="Marks"/>, so the phases part only there; false in fights saved before
    /// that was kept, whose phases are told by the boss's HP.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RestartsRecorded { get; init; }

    /// <summary>Stretches without damage that the player marked as transitions; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HpStretch>? MarkedTransitions { get; init; }

    /// <summary>When the bursts began that the player wants left out of the stats, in seconds; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<double>? IgnoredBursts { get; init; }

    /// <summary>What the player named phases; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<PhaseName>? PhaseNames { get; init; }

    /// <summary>How long the fight lasted.</summary>
    public required double Seconds { get; init; }

    /// <summary>
    /// Damage counted from the last total before the fight, so the first reading can be above 0. Readings that show no
    /// new damage are kept: they tell "no damage" from "not read".
    /// </summary>
    public IReadOnlyList<DamageReading> Damage { get; init; } = [];

    public IReadOnlyList<HpReading> BossHp { get; init; } = [];

    public IReadOnlyList<FightMark> Marks { get; init; } = [];

    /// <summary>
    /// What the player called the skills and buffs in <see cref="Marks"/> at the time, by id. An id without a name is
    /// left out; files from before names were saved have none.
    /// </summary>
    public IReadOnlyDictionary<string, string> Names { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// The fight's own pictures of skills, buffs and the bind (<see cref="KnownIcons.BossBind"/>), by id: those picked in the
    /// video it was read from. Null for a fight whose pictures are the ones set up now.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, RecordedPicture>? Pictures { get; init; }

    /// <summary>The app's own id of the character that was active when the fight ended, so its graph opens as arranged for that character.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Character { get; init; }

    /// <summary>The fight in a line, for the settings page (in the PC's own time).</summary>
    public string Describe()
    {
        var inv = CultureInfo.InvariantCulture;
        var length = TimeSpan.FromSeconds(Math.Round(Seconds));
        var parts = new List<string>
        {
            Title ?? (Kind == FightKind.Boss ? "Boss Fight" : "Run Without a Boss"),
            Made.ToLocalTime().ToString("yyyy-MM-dd HH:mm", inv),
            string.Create(inv, $"{(int)length.TotalMinutes}:{length.Seconds:00} long"),
            Damage.Count > 0 ? $"{Short(Damage[^1].Damage)} damage" : "no damage read",
        };
        if (BossHp.Count > 0)
        {
            parts.Add(string.Create(inv, $"boss HP {BossHp[0].Percent:0.0}% to {BossHp[^1].Percent:0.0}%"));
        }
        if (MadeUtc is not null)
        {
            parts.Add("from a video of " + StartedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", inv));
        }
        if (Temporary)
        {
            parts.Insert(1, "temporary");
        }
        return string.Join(", ", parts);
    }

    /// <summary>A damage number as players write it: 387.2T, 1,250.4T, 12.5B.</summary>
    internal static string Short(long damage)
    {
        var (divisor, unit) = damage switch
        {
            >= 1_000_000_000_000 => (1e12, "T"),
            >= 1_000_000_000 => (1e9, "B"),
            >= 1_000_000 => (1e6, "M"),
            _ => (1d, ""),
        };
        return (damage / divisor).ToString("#,0.#", CultureInfo.InvariantCulture) + unit;
    }
}

internal sealed class FightKindConverter() : JsonStringEnumConverter<FightKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Reads and writes one short array, so a long fight stays a small file.</summary>
internal abstract class ArrayConverter<T> : JsonConverter<T>
{
    public sealed override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected an array.");
        }
        reader.Read();
        var seconds = reader.GetDouble();
        reader.Read();
        var value = ReadRest(ref reader, seconds);
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
        {
            throw new JsonException("Expected the end of the array.");
        }
        return value;
    }

    public sealed override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        WriteItems(writer, value);
        writer.WriteEndArray();
    }

    /// <summary>The reader is on the item after the seconds; it is left on the last item.</summary>
    protected abstract T ReadRest(ref Utf8JsonReader reader, double seconds);

    protected abstract void WriteItems(Utf8JsonWriter writer, T value);
}

internal sealed class DamageReadingConverter : ArrayConverter<DamageReading>
{
    protected override DamageReading ReadRest(ref Utf8JsonReader reader, double seconds) => new(seconds, reader.GetInt64());

    protected override void WriteItems(Utf8JsonWriter writer, DamageReading value)
    {
        writer.WriteNumberValue(value.Seconds);
        writer.WriteNumberValue(value.Damage);
    }
}

internal sealed class HpReadingConverter : ArrayConverter<HpReading>
{
    protected override HpReading ReadRest(ref Utf8JsonReader reader, double seconds) => new(seconds, reader.GetDouble());

    protected override void WriteItems(Utf8JsonWriter writer, HpReading value)
    {
        writer.WriteNumberValue(value.Seconds);
        writer.WriteNumberValue(value.Percent);
    }
}

internal sealed class FightMarkConverter : ArrayConverter<FightMark>
{
    protected override FightMark ReadRest(ref Utf8JsonReader reader, double seconds)
    {
        var type = reader.GetString() ?? throw new JsonException("A mark needs a type.");
        reader.Read();
        return new FightMark(seconds, type, reader.GetString());
    }

    protected override void WriteItems(Utf8JsonWriter writer, FightMark value)
    {
        writer.WriteNumberValue(value.Seconds);
        writer.WriteStringValue(value.Type);
        writer.WriteStringValue(value.Id);
    }
}
