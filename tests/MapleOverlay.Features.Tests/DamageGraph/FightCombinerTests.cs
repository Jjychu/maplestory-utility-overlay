using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.Features.Tests.DamageGraph;

public class FightCombinerTests
{
    [Fact]
    public void Parts_stand_at_their_own_times_and_the_damage_goes_on()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        SavedFight Part(int at, long done, double hp) => new()
        {
            Kind = FightKind.Boss, StartedUtc = start.AddSeconds(at), Seconds = 60, RestartsRecorded = true,
            Damage = [new(1, done)], BossHp = [new(2, hp)], IgnoredBursts = at > 0 ? [30] : null,
        };

        var fight = FightCombiner.Combine([Part(0, 200, 90) with { Title = "First" }, Part(100, 50, 40)]);

        Assert.Equal((start, 160d, "First"), (fight.StartedUtc, fight.Seconds, fight.Title));
        Assert.Equal([new DamageReading(1, 200), new DamageReading(101, 250)], fight.Damage);
        Assert.Equal([new HpReading(2, 90), new HpReading(102, 40)], fight.BossHp);
        Assert.Equal(new HpStretch(60, 100), Assert.Single(fight.MarkedTransitions!));
        Assert.Equal([130], fight.IgnoredBursts!);
        Assert.Contains(fight.Marks, m => m is { Seconds: 100, Type: FightMarkTypes.AnalysisRestarted });

        var turned = FightCombiner.Combine([Part(100, 50, 40), Part(0, 200, 90)]); // the later one first: straight on
        Assert.Equal((120d, null), (turned.Seconds, turned.MarkedTransitions));
        Assert.Equal([new DamageReading(1, 50), new DamageReading(61, 250)], turned.Damage);
    }
}
