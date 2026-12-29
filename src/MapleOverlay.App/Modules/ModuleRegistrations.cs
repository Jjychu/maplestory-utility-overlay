
namespace MapleOverlay.App.Modules;

/// <summary>The list of compiled-in feature modules. Adding a feature = one line here.</summary>
internal static class ModuleRegistrations
{
    public static void RegisterAll(ModuleRegistry registry)
    {
        registry.Register(new MapleOverlay.Features.Fatal.FatalModule());
        registry.Register(new MapleOverlay.Features.SkillNotifier.SkillNotifierModule());
        registry.Register(new MapleOverlay.Features.Summons.SummonTimersModule());
        registry.Register(new MapleOverlay.Features.BossBind.BossBindModule());
        registry.Register(new MapleOverlay.Features.Charges.ChargeTrackerModule());
        registry.Register(new MapleOverlay.Features.DamageGraph.DamageGraphModule());
    }
}
