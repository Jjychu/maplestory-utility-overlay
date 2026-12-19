using System.Reflection;
using NetArchTest.Rules;

namespace MapleOverlay.TestSupport;

/// <summary>Dependency rules from docs/briefs/solution-structure.md, as reusable checks.</summary>
public static class ArchitectureRules
{
    /// <summary>Root namespaces of the src projects.</summary>
    public static readonly IReadOnlyList<string> ProjectNamespaces =
    [
        "MapleOverlay.App",
        "MapleOverlay.Core",
        "MapleOverlay.Capture",
        "MapleOverlay.Vision",
        "MapleOverlay.Calibration",
        "MapleOverlay.Features",
    ];

    /// <summary>
    /// Types in <paramref name="assembly"/> that depend on a project namespace other than its own and
    /// <paramref name="allowed"/>. Empty means the rule holds.
    /// </summary>
    public static IReadOnlyList<string> ForbiddenProjectDependencies(Assembly assembly, string ownNamespace, params string[] allowed)
    {
        var forbidden = ProjectNamespaces
            .Where(ns => ns != ownNamespace && !allowed.Contains(ns))
            .ToArray();

        var result = Types.InAssembly(assembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        return result.IsSuccessful ? [] : [.. result.FailingTypeNames ?? []];
    }

    /// <summary>
    /// The one folder under the features root that is not a feature: UI helpers every feature may use (such as the two
    /// column page arrangement). It is still checked as a feature, so it may not depend on any real feature.
    /// </summary>
    public const string SharedFolder = "Common";

    /// <summary>
    /// Each direct child namespace of <paramref name="featuresRoot"/> is one feature, except <see cref="SharedFolder"/>
    /// (which features may use). Returns
    /// "Feature -> OtherFeature: TypeName" for every type that depends on another feature. Empty means the rule holds.
    /// </summary>
    public static IReadOnlyList<string> CrossFeatureDependencies(Assembly assembly, string featuresRoot)
    {
        var features = FeatureNames(assembly, featuresRoot);
        var violations = new List<string>();

        foreach (var feature in features)
        {
            var others = features.Where(f => f != feature && f != SharedFolder).Select(f => $"{featuresRoot}.{f}").ToArray();
            if (others.Length == 0)
            {
                continue;
            }

            foreach (var other in others)
            {
                var result = Types.InAssembly(assembly)
                    .That()
                    .ResideInNamespace($"{featuresRoot}.{feature}")
                    .ShouldNot()
                    .HaveDependencyOn(other)
                    .GetResult();

                if (!result.IsSuccessful)
                {
                    var otherName = other[(featuresRoot.Length + 1)..];
                    violations.AddRange((result.FailingTypeNames ?? []).Select(t => $"{feature} -> {otherName}: {t}"));
                }
            }
        }

        return violations;
    }

    /// <summary>The feature folders (direct child namespaces of <paramref name="featuresRoot"/>).</summary>
    public static IReadOnlyList<string> FeatureNames(Assembly assembly, string featuresRoot)
    {
        var prefix = featuresRoot + ".";
        return assembly.GetTypes()
            .Select(t => t.Namespace)
            .OfType<string>()
            .Where(ns => ns.StartsWith(prefix, StringComparison.Ordinal))
            .Select(ns => ns[prefix.Length..].Split('.')[0])
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}
