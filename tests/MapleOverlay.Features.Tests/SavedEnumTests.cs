using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.BossBind;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;

namespace MapleOverlay.Features.Tests;

/// <summary>
/// One unknown enum value in the settings file (a choice since removed or renamed, or a hand edit) must cost only that
/// one choice: it loads as the property's default, never failing the whole section.
/// </summary>
public class SavedEnumTests
{
    /// <summary>Everything a feature or the alerts save as a settings section.</summary>
    private static readonly Type[] Sections =
    [
        typeof(SkillNotifierSettings), typeof(SkillNotifierSharedSettings), typeof(SkillNotifierCharacterSettings),
        typeof(SummonSharedSettings), typeof(SummonCharacterSettings), typeof(BossBindSettings), typeof(FatalSettings),
        typeof(AlertSettings),
    ];

    public static TheoryData<Type, string> SavedEnums()
    {
        var found = new TheoryData<Type, string>();
        var seen = new HashSet<Type>();
        var left = new Queue<Type>(Sections);
        while (left.TryDequeue(out var type))
        {
            if (!seen.Add(type))
            {
                continue;
            }
            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(IsSaved))
            {
                var held = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (held.IsEnum)
                {
                    found.Add(type, property.Name);
                    continue;
                }
                if (held.IsGenericType && typeof(IEnumerable).IsAssignableFrom(held))
                {
                    foreach (var item in held.GetGenericArguments())
                    {
                        Assert.False(item.IsEnum, $"{type.Name}.{property.Name} saves a list of enums: cover it here.");
                        held = item;
                    }
                }
                if (held.IsClass && held.Assembly.GetName().Name!.StartsWith("MapleOverlay", StringComparison.Ordinal))
                {
                    left.Enqueue(held);
                }
            }
        }
        return found;
    }

    private static bool IsSaved(PropertyInfo property) =>
        property.GetIndexParameters().Length == 0
        && property.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always }
        && (property.SetMethod is { IsPublic: true } || property.IsDefined(typeof(JsonIncludeAttribute)));

    [Theory]
    [MemberData(nameof(SavedEnums))]
    public void An_unknown_value_loads_as_the_default(Type type, string name)
    {
        var property = type.GetProperty(name)!;
        // BannerRepeat was lenient already, and documented to load an unknown value as SidewaysOverlap rather than its default.
        var expected = property.PropertyType == typeof(BannerRepeat)
            ? BannerRepeat.SidewaysOverlap
            : property.GetValue(Activator.CreateInstance(type));
        var json = JsonNamingPolicy.CamelCase.ConvertName(name);
        foreach (var unknown in new[] { "\"notAChoice\"", "999", "\"999\"", "{}", "[]" })
        {
            var loaded = JsonSerializer.Deserialize($"{{\"{json}\":{unknown}}}", type, SettingsJson.Options);

            Assert.True(Equals(expected, property.GetValue(loaded)), $"{unknown}: expected {expected}, got {property.GetValue(loaded)}");
        }
    }

    [Fact]
    public void The_check_sees_the_enums_that_are_saved()
    {
        var found = SavedEnums().Select(row => $"{((Type)row[0]).Name}.{row[1]}").ToList();

        Assert.Contains("WatchedSkill.GlowWithEarly", found);
        Assert.Contains("Summon.BorderPattern", found);
        Assert.Contains("BossBindSettings.Motion", found);
        Assert.Contains("FatalSettings.DisplayMode", found);
        Assert.Contains("AlertSettings.BannerPlacement", found);
    }

    [Fact]
    public void A_skill_with_an_unknown_choice_keeps_the_characters_skills()
    {
        const string json = """{"skills":[{"id":"a","name":"Kept","glowWithEarly":"notAChoice","borderWithEarly":"notAChoice"}]}""";

        var skill = Assert.Single(JsonSerializer.Deserialize<SkillNotifierCharacterSettings>(json, SettingsJson.Options)!.Skills);

        Assert.Equal("Kept", skill.Name);
        Assert.Equal(ReadyWithEarly.Replace, skill.GlowWithEarly);
        Assert.Equal(ReadyWithEarly.Replace, skill.BorderWithEarly);
    }
}
