using MapleOverlay.TestSupport;

namespace MapleOverlay.Capture.Tests;

public class DependencyTests
{
    [Fact]
    public void Capture_references_only_Core()
    {
        var violations = ArchitectureRules.ForbiddenProjectDependencies(
            typeof(AssemblyMarker).Assembly, "MapleOverlay.Capture", "MapleOverlay.Core");

        Assert.Empty(violations);
    }
}
