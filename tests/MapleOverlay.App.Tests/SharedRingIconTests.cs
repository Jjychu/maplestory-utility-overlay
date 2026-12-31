using System.IO;
using MapleOverlay.App.Modules;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>Ring of Restraint is boxed once: the Summon Notifier's row takes the icon the Damage Graph records.</summary>
public sealed class SharedRingIconTests
{
    private const string Ring = SummonSettings.RestraintRingId;
    private const string Shared = "summon-6"; // a class summon added for the ring before it had a row, as players have

    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly FakeTemplateImages _images = new();
    private readonly InMemorySettingsSection _graphSettings = new(DamageGraphModule.ModuleId);
    private readonly SummonTimersModule _summons = new((_, _) => new Nothing());
    private readonly DamageGraphModule _graph = new(
        new FightFileStore(Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"))),
        () => throw new InvalidOperationException("nothing is recorded here"));

    public SharedRingIconTests() => _bus = new EventBus(_dispatcher);

    private Summon Row => _summons.Settings.Find(Ring)!;

    [Fact]
    public void The_summon_row_shows_the_ring_icon_that_is_already_boxed()
    {
        KnowSharedRing();
        _images.Set(Shared, FakeTemplateImages.Solid(32, 32, 1, 2, 3));

        Start();

        Assert.NotNull(Row.Icon);
        Assert.False(Row.IsMissing);
        Assert.Empty(_summons.CountdownIconIds); // the row is still off

        Row.Enabled = true;

        Assert.False(Row.IsMissing);
        Assert.Equal([Shared], _summons.CountdownIconIds);
        Assert.Equal([Shared], _summons.CalibrationRequirements.Icons.Select(i => i.IconId));
        Assert.True(Assert.Single(_summons.ActiveAlerts).Ready); // as the Home page lists it
    }

    [Fact]
    public void The_summon_row_warns_from_the_shared_icons_number()
    {
        KnowSharedRing();
        _images.Set(Shared, FakeTemplateImages.Solid(32, 32, 1, 2, 3));
        Start();
        Row.Enabled = true;
        _summons.Start();

        _bus.Publish(new BuffTimerRead(Shared, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(100)));
        _dispatcher.RunPending();

        Assert.Equal(["Ring of Restraint ending in 10s"], _alerts.Banners);
        Assert.Equal([Ring], _alerts.BannerKeys);
    }

    [Fact]
    public void Its_own_box_is_used_while_the_shared_icon_has_none_at_this_size()
    {
        KnowSharedRing();
        _images.Set(Ring, FakeTemplateImages.Solid(32, 32, 4, 5, 6));
        Start();
        Row.Enabled = true;

        Assert.False(Row.IsMissing);
        Assert.Equal([Ring], _summons.CountdownIconIds);

        _images.Set(Shared, FakeTemplateImages.Solid(32, 32, 1, 2, 3));

        Assert.Equal([Shared], _summons.CountdownIconIds);
    }

    [Fact]
    public void Without_any_box_the_row_asks_for_the_shared_icon_so_one_box_does_for_both()
    {
        KnowSharedRing();
        Start();

        Row.Enabled = true;

        Assert.True(Row.IsMissing);
        Assert.Equal([Shared], _summons.CalibrationRequirements.Icons.Select(i => i.IconId));
    }

    [Fact]
    public void A_class_summon_with_the_same_icon_is_asked_for_once_and_both_warn()
    {
        KnowSharedRing();
        _images.Set(Shared, FakeTemplateImages.Solid(32, 32, 1, 2, 3));
        Start();
        _summons.Settings.NextSummonNumber = 6;
        _summons.Settings.AddClassSummon("RoR6");
        Row.Enabled = true;
        _summons.Start();

        Assert.Equal([Shared], _summons.CountdownIconIds);
        Assert.Equal([Shared], _summons.CalibrationRequirements.Icons.Select(i => i.IconId));

        _bus.Publish(new BuffTimerRead(Shared, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(100)));
        _dispatcher.RunPending();

        Assert.Equal(["Ring of Restraint ending in 10s", "RoR6 ending in 10s"], _alerts.Banners);
    }

    // What the Damage Graph remembers once a ring's icon is known.
    private void KnowSharedRing() =>
        _graphSettings.Set(new RecordedSkillsShared { Rings = new() { [SharedIcons.RingOfRestraint] = Shared } });

    private void Start()
    {
        var watches = new ModuleWatches([_summons, _graph], _ => true);
        var clock = new FakeClock(TimeSpan.FromSeconds(100));
        _summons.Initialize(new ModuleContext(_bus, clock, new InMemorySettingsSection(SummonTimersModule.ModuleId), _alerts, _images));
        _graph.Initialize(new ModuleContext(_bus, clock, _graphSettings, _alerts, _images));
        watches.ShareIcons();
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
