using System.Text.Json.Serialization;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What counts as one kind of burst: what it starts with and how long it lasts.</summary>
public sealed record BurstRule
{
    public const double Shortest = 1, Longest = 60;

    private readonly string? _start, _endsWith;

    /// <summary>
    /// The graph key of the skill, or of the buff or bind, that a burst starts with; null for its own button. The bursts'
    /// own icons are kept without the character's id, here and in <see cref="EndsWith"/>.
    /// </summary>
    public string? Start { get => _start; init => _start = BurstRules.AnyCharacters(value); }

    /// <summary>How long it lasts; if an icon ends it, only where that wasn't seen to disappear. 0 for the usual length.</summary>
    public double Seconds { get; init; }

    /// <summary>The graph key of the buff or bind whose icon ends it by disappearing; null if it lasts <see cref="Seconds"/>.</summary>
    public string? EndsWith { get => _endsWith; init => _endsWith = BurstRules.AnyCharacters(value); }

    /// <summary>As saved until 2026-12-30: it ends with the buff it starts with. Read, no longer set.</summary>
    public bool WhileUp { get; init; }

    [JsonIgnore]
    internal string? End => EndsWith is not null ? GraphKeys.IsSkill(EndsWith) ? null : EndsWith : WhileUp && Start is not null && !GraphKeys.IsSkill(Start) ? Start : null;
}

/// <summary>What the player says a burst and a mini burst are, for one character. Never changed, only replaced: other threads read it.</summary>
public sealed record BurstRules
{
    internal static readonly string BurstIcon = GraphKeys.Buff(BurstCooldowns.BurstBuff), MiniBurstIcon = GraphKeys.Buff(BurstCooldowns.MiniBurstBuff);

    // Each with its own icon, from its coming to its going.
    private static readonly BurstRule UsualBurst = new() { Start = BurstIcon, EndsWith = BurstIcon }, UsualMini = new() { Start = MiniBurstIcon, EndsWith = MiniBurstIcon };

    internal static BurstRules Usual { get; } = new();

    /// <summary>The usual rules of a player who has or hasn't given the app the bursts' own icons. Without one: the button, for a set time.</summary>
    internal static BurstRules UsualWith(bool burstIcon, bool miniIcon) => new() { Burst = burstIcon ? UsualBurst : new(), MiniBurst = miniIcon ? UsualMini : new() };

    /// <summary>What the app's graphs start from: each burst from its button, for the player's set time.</summary>
    internal static BurstRules ByButton(double burstSeconds, double miniSeconds) => new()
    {
        // The built-in length is left as "the usual", so a rule changed from here doesn't carry it along.
        Burst = new() { Seconds = burstSeconds == BurstWindows.BurstSeconds ? 0 : burstSeconds },
        MiniBurst = new() { Seconds = miniSeconds == BurstWindows.MiniBurstSeconds ? 0 : miniSeconds },
    };

    /// <summary>Whether a burst is told by its button alone and lasts a set time: its buff icon then makes no window.</summary>
    internal bool IsByButton(BurstKind kind) => Of(kind) is { Start: null, End: null };

    private readonly BurstRule _burst = UsualBurst, _mini = UsualMini;

    public BurstRule Burst { get => _burst; init => _burst = value ?? UsualBurst; }

    public BurstRule MiniBurst { get => _mini; init => _mini = value ?? UsualMini; }

    /// <summary>The key of a burst's own icon without the character's id; any other key as it is.</summary>
    internal static string? AnyCharacters(string? key) =>
        key is null || !GraphKeys.IsBuff(key) ? key
        : BurstCooldowns.IsBuff(GraphKeys.IdOf(key), BurstCooldowns.BurstBuff) ? BurstIcon
        : BurstCooldowns.IsBuff(GraphKeys.IdOf(key), BurstCooldowns.MiniBurstBuff) ? MiniBurstIcon : key;

    /// <summary>When the icon with this key was up.</summary>
    internal static IEnumerable<Span> Up(IReadOnlyList<BarRow> buffs, string key) => GraphKeys.IdOf(key) is var id && AnyCharacters(key) is var any && (any == BurstIcon || any == MiniBurstIcon)
        ? buffs.Where(b => BurstCooldowns.IsBuff(b.Id, GraphKeys.IdOf(any)!)).SelectMany(b => b.Bars)
        : buffs.FirstOrDefault(b => b.Id == id)?.Bars ?? [];

    internal BurstRule Of(BurstKind kind) => kind == BurstKind.Burst ? Burst : MiniBurst;

    /// <summary>
    /// What it starts with, if that is something else than the burst itself: null for its button, and for its own buff
    /// icon, which is often read late.
    /// </summary>
    internal string? StartOf(BurstKind kind) => IsOwnIcon(kind, Of(kind).Start) ? null : Of(kind).Start;

    /// <summary>Whether a graph key is that of the burst's own buff icon.</summary>
    private static bool IsOwnIcon(BurstKind kind, string? key) => key == (kind == BurstKind.Burst ? BurstIcon : MiniBurstIcon);

    internal BurstRules With(BurstKind kind, BurstRule rule) => kind == BurstKind.Burst ? this with { Burst = rule } : this with { MiniBurst = rule };

    /// <summary>How long it lasts, or counts if the icon that ends it wasn't seen to disappear. One whose button wasn't read counts as the shorter mini burst.</summary>
    internal double Length(BurstKind kind) => Of(kind).Seconds is >= BurstRule.Shortest and var own ? Math.Min(own, BurstRule.Longest)
        : kind == BurstKind.Unknown || Of(kind).End is null ? kind == BurstKind.Burst ? BurstWindows.BurstSeconds : BurstWindows.MiniBurstSeconds
        : kind == BurstKind.Burst ? BurstWindows.BurstIconSeconds : BurstWindows.MiniBurstIconSeconds;
}
