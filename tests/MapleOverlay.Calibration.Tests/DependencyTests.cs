using MapleOverlay.TestSupport;

namespace MapleOverlay.Calibration.Tests;

public class DependencyTests
{
    [Fact]
    public void Calibration_references_only_Core()
    {
        var violations = ArchitectureRules.ForbiddenProjectDependencies(
            typeof(AssemblyMarker).Assembly, "MapleOverlay.Calibration", "MapleOverlay.Core");

        Assert.Empty(violations);
    }
}
