// Fixture "features" for ArchitectureTests: Alpha and Beta share only Core.

using MapleOverlay.Core;

namespace MapleOverlay.Features.Tests.ArchFixtures.Independent.Alpha
{
    public sealed class AlphaThing
    {
        public IClock? Clock { get; set; }
    }
}

namespace MapleOverlay.Features.Tests.ArchFixtures.Independent.Beta
{
    public sealed class BetaThing
    {
        public IClock? Clock { get; set; }
    }
}
