using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.DamageGraph;

/// <summary>The quick menu's line about recording.</summary>
public sealed class RecordingStatusTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly FightRecorder _recorder;
    private SavedFight? _last;

    public RecordingStatusTests() => _recorder = new FightRecorder(_clock, f => _last = f);

    private FeatureStatus Status(bool detectionOn = true, bool saveFailed = false) =>
        RecordingStatus.Describe(detectionOn, _recorder.Progress(_clock.Now), _last, saveFailed);

    private void Read(double? hp, long? damage = null)
    {
        if (hp is { } percent)
        {
            _recorder.On(new BossHpRead(percent, _clock.Now));
        }
        if (damage is { } total)
        {
            _recorder.On(new BattleAnalysisRead(total, _clock.Now, _clock.Now));
        }
    }

    [Fact]
    public void A_boss_fight_shows_its_time_and_the_boss_hp_while_it_is_read()
    {
        _recorder.On(new BossFightStarted(_clock.Now));
        _clock.AdvanceSeconds(62);
        Read(61.4, 1000);

        Assert.Equal(new FeatureStatus("Recording", "1:02  ·  boss at 61.4%", FeatureStatusKind.Active), Status());

        _clock.AdvanceSeconds(5); // a cutscene
        Assert.Equal(new FeatureStatus("Recording", "1:07", FeatureStatusKind.Active), Status());
    }

    [Fact]
    public void The_reminder_waits_ten_seconds_and_goes_once_the_panel_is_read()
    {
        _recorder.On(new BossFightStarted(_clock.Now));
        _clock.AdvanceSeconds(9);
        Read(90);
        Assert.Equal(FeatureStatusKind.Active, Status().Kind);

        _clock.AdvanceSeconds(1);
        Read(89);
        Assert.Equal(new FeatureStatus("Recording", "0:10  ·  open Battle Analysis for the damage", FeatureStatusKind.Active), Status());

        Read(null, 1000);
        Assert.Equal("0:10  ·  boss at 89.0%", Status().Detail);
    }

    [Fact]
    public void With_neither_number_read_it_does_not_ask_for_the_panel()
    {
        _recorder.On(new BossFightStarted(_clock.Now));
        _clock.AdvanceSeconds(20);

        Assert.Equal(new FeatureStatus("Recording", "0:20  ·  can't read the damage right now", FeatureStatusKind.Active), Status());
    }

    [Fact]
    public void Between_fights_it_shows_the_last_one()
    {
        Assert.Equal("No fight saved yet", Status().Text);

        _last = new SavedFight
        {
            Kind = FightKind.Boss, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = 492.4, Damage = [new(490, 2_765_000_000_000_000)],
        };
        Assert.Equal(new FeatureStatus("Last fight", "8:12  ·  2,765T"), Status());

        _last = _last with { Damage = [] };
        Assert.Equal("8:12  ·  no damage read", Status().Detail);
        Assert.Equal(FeatureStatusKind.Warning, Status(saveFailed: true).Kind);
    }

    [Fact]
    public void With_detection_off_nothing_is_recorded()
    {
        _recorder.On(new BossFightStarted(_clock.Now));

        Assert.Equal(new FeatureStatus("Not recording:", "detection is off"), Status(detectionOn: false));
    }
}
