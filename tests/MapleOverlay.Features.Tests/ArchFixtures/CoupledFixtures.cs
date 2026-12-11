// Fixture "features" for ArchitectureTests: Alpha wrongly uses Beta.

namespace MapleOverlay.Features.Tests.ArchFixtures.Coupled.Alpha
{
    public sealed class AlphaThing
    {
        public Beta.BetaThing Partner { get; } = new();
    }
}

namespace MapleOverlay.Features.Tests.ArchFixtures.Coupled.Beta
{
    public sealed class BetaThing
    {
    }
}
