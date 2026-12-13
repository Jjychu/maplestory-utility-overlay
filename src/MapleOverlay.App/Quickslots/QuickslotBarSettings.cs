using MapleOverlay.Calibration;

namespace MapleOverlay.App.Quickslots;

/// <summary>The global <c>quickslot-bar</c> settings section: the player's bar as they confirmed it.</summary>
public sealed class QuickslotBarSettings
{
    public const string SectionKey = "quickslot-bar";

    public bool Confirmed { get; set; }

    /// <summary>"left" or "right"; anything else reads as right.</summary>
    public string Alignment { get; set; } = "right";

    public int Columns { get; set; } = UiLayout.MaxQuickslotColumns;

    /// <summary>The confirmed bar, or null while there is none.</summary>
    public QuickslotBarSetup? Setup() => Confirmed && Columns is >= 1 and <= UiLayout.MaxQuickslotColumns
        ? new QuickslotBarSetup(
            string.Equals(Alignment, "left", StringComparison.OrdinalIgnoreCase) ? QuickslotAlignment.Left : QuickslotAlignment.Right,
            Columns)
        : null;

    public static QuickslotBarSettings From(QuickslotBarSetup bar) => new()
    {
        Confirmed = true,
        Alignment = bar.Alignment == QuickslotAlignment.Left ? "left" : "right",
        Columns = bar.Columns,
    };
}
