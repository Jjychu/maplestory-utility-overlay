using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests;

public class DependencyTests
{
    [Fact]
    public void Core_references_no_other_project()
    {
        var violations = ArchitectureRules.ForbiddenProjectDependencies(typeof(IFeatureModule).Assembly, "MapleOverlay.Core");

        Assert.Empty(violations);
    }
}
