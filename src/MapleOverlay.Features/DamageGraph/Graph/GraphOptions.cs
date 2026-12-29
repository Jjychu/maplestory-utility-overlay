namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>How the graph window shows a fight; remembered from one fight to the next.</summary>
public sealed class GraphOptions
{
    /// <summary>The total so far instead of damage per second.</summary>
    public bool TotalDamage { get; set; }

    /// <summary>The boss's HP in a graph of its own under the damage instead of over it.</summary>
    public bool SeparateBossHp { get; set; }

    /// <summary>The damage scale upside down.</summary>
    public bool FlipDamage { get; set; }

    /// <summary>The HP scale upside down.</summary>
    public bool FlipBossHp { get; set; }

    /// <summary>The HP counts down over all phases instead of starting again at 100% in each.</summary>
    public bool JoinPhases { get; set; } = true;

    /// <summary>The ids of the skills whose uses are not drawn.</summary>
    public List<string> HiddenSkills { get; set; } = [];
}
