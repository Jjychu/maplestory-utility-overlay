using MapleOverlay.TestSupport;

namespace MapleOverlay.Vision.Tests;

public class DependencyTests
{
    [Fact]
    public void Vision_references_only_Core()
    {
        var violations = ArchitectureRules.ForbiddenProjectDependencies(
            typeof(AssemblyMarker).Assembly, "MapleOverlay.Vision", "MapleOverlay.Core");

        Assert.Empty(violations);
    }
}
