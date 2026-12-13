using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration;

/// <summary>The grid to use for a client size: the box the player drew, if there is one, else the computed one.</summary>
public static class QuickslotGrids
{
    public static QuickslotGrid? For(PixelSize client, string uiScale, QuickslotBarSetup? bar, CalibrationProfile? profile)
    {
        if (profile is not null && profile.TryGetRegion(KnownRegions.QuickslotGrid, out var drawn)
            && QuickslotGrid.FromBounds(drawn) is { } grid)
        {
            return grid;
        }
        return bar is null ? null : UiLayout.Quickslots(client, uiScale, bar);
    }
}
