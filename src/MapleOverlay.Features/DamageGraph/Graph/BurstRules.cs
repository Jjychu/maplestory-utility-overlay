using System.Text.Json.Serialization;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What counts as one kind of burst: what it starts with and how long it lasts.</summary>
public sealed record BurstRule
{
    public const double Shortest = 1, Longest = 180;

    /// <summary>The graph key of the skill, or of the buff or bind, that a burst starts with; null for its own button.</summary>
    public string? Start { get; init; }

    /// <summary>How long it lasts; 0 for the usual length.</summary>
    public double Seconds { get; init; }

    /// <summary>The graph key of the buff or bind whose icon ends it by disappearing; null if it lasts <see cref="Seconds"/>.</summary>
    public string? EndsWith { get; init; }

    /// <summary>As saved until 2026-12-30: it ends with the buff it starts with. Read, no longer set.</summary>
    public bool WhileUp { get; init; }

    [JsonIgnore]
    internal string? End => EndsWith is not null ? GraphKeys.IsSkill(EndsWith) ? null : EndsWith : WhileUp && Start is not null && !GraphKeys.IsSkill(Start) ? Start : null;
}

/// <summary>What the player says a burst and a mini burst are, for one character. Never changed, only replaced: other threads read it.</summary>
public sealed record BurstRules
{
    internal static BurstRules Usual { get; } = new();

    private readonly BurstRule _burst = new(), _mini = new();

    public BurstRule Burst { get => _burst; init => _burst = value ?? new(); }

    public BurstRule MiniBurst { get => _mini; init => _mini = value ?? new(); }

    internal BurstRule Of(BurstKind kind) => kind == BurstKind.Burst ? Burst : MiniBurst;

    internal BurstRules With(BurstKind kind, BurstRule rule) => kind == BurstKind.Burst ? this with { Burst = rule } : this with { MiniBurst = rule };

    /// <summary>One whose button wasn't read counts as the shorter mini burst.</summary>
    internal double Length(BurstKind kind) => Of(kind).Seconds is >= BurstRule.Shortest and <= BurstRule.Longest and var own ? own
        : kind == BurstKind.Burst ? BurstWindows.BurstSeconds : BurstWindows.MiniBurstSeconds;
}
