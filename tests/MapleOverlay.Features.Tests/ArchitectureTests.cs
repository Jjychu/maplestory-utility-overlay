using MapleOverlay.Features.Sample;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests;

public class ArchitectureTests
{
    private const string FeaturesRoot = "MapleOverlay.Features";
    private const string FixturesRoot = "MapleOverlay.Features.Tests.ArchFixtures";

    [Fact]
    public void Features_reference_only_Core()
    {
        var violations = ArchitectureRules.ForbiddenProjectDependencies(
            typeof(SampleModule).Assembly, FeaturesRoot, "MapleOverlay.Core");

        Assert.Empty(violations);
    }

    [Fact]
    public void Features_do_not_reference_each_other()
    {
        var violations = ArchitectureRules.CrossFeatureDependencies(typeof(SampleModule).Assembly, FeaturesRoot);

        Assert.Empty(violations);
    }

    [Fact]
    public void Every_feature_type_lives_in_a_feature_folder()
    {
        var stray = typeof(SampleModule).Assembly.GetTypes()
            .Where(t => t.Namespace == FeaturesRoot && !IsCompilerGenerated(t))
            .Select(t => t.FullName)
            .ToArray();

        Assert.Empty(stray);
    }

    // Self-tests: prove the cross-feature rule really catches a violation, using fixture "features" in this assembly.

    [Fact]
    public void Cross_feature_rule_catches_one_feature_using_another()
    {
        var violations = ArchitectureRules.CrossFeatureDependencies(typeof(ArchitectureTests).Assembly, FixturesRoot + ".Coupled");

        var violation = Assert.Single(violations);
        Assert.StartsWith("Alpha -> Beta:", violation);
    }

    [Fact]
    public void Cross_feature_rule_passes_independent_features()
    {
        var root = FixturesRoot + ".Independent";

        Assert.Equal(new[] { "Alpha", "Beta" }, ArchitectureRules.FeatureNames(typeof(ArchitectureTests).Assembly, root));
        Assert.Empty(ArchitectureRules.CrossFeatureDependencies(typeof(ArchitectureTests).Assembly, root));
    }

    private static bool IsCompilerGenerated(Type type) =>
        type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false)
        || type.Name.StartsWith('<');
}
