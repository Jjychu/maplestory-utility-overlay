using System.Windows.Input;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph;

// Recording that the player starts or stops.
public sealed partial class DamageGraphModule
{
    /// <summary>True while the player records by hand.</summary>
    public bool IsRecordingByHand => _recording?.IsByHand == true;

    /// <summary>The key that starts and stops it while the game is in front; key 0 for none.</summary>
    public (int VirtualKey, ModifierKeys Modifiers) RecordKey
    {
        get => Choices is var c ? (c.RecordKey, c.RecordModifiers) : default;
        set => Choose(s => (s.RecordKey, s.RecordModifiers) = value);
    }

    /// <summary>How often the reminder comes again while nothing goes on.</summary>
    internal static readonly TimeSpan RemindAgainAfter = TimeSpan.FromMinutes(1);

    private TimeSpan? _remindedAt;

    // A recording forgotten: Battle Analysis stands still and no boss is there.
    private void Remind(FightRecording recording, TimeSpan now)
    {
        if (RemindAfterSeconds is not (> 0 and var after) || recording.QuietFor(now) is not { } quiet || quiet.TotalSeconds < after)
        {
            _remindedAt = null;
            return;
        }
        if (_remindedAt is { } last && now - last < RemindAgainAfter)
        {
            return;
        }
        _remindedAt = now;
        _context?.Alerts?.FightBanner.Show(
            RecordKey.VirtualKey == 0 ? "Still logging. Stop it in the quick menu"
            : $"Still logging. Press {HotkeyText.Describe(RecordKey.VirtualKey, RecordKey.Modifiers)} to stop",
            icon: null, ModuleId);
    }

    /// <summary>How long Battle Analysis may stand still, or go unread, before it counts as not running.</summary>
    internal static readonly TimeSpan AnalysisSeenWithin = TimeSpan.FromSeconds(4);

    // The boss's HP is read again within a second while its bar is up.
    private static readonly TimeSpan BossSeenWithin = TimeSpan.FromSeconds(2);

    // Since when and when last the boss's HP was read, and Battle Analysis's duration with when it last changed.
    private TimeSpan? _bossSince, _bossSeenAt, _analysisDuration, _analysisMovedAt;
    private bool _isAsking;

    /// <summary>How long the boss's HP % must stay unreadable before a banner says so: it can take a moment to appear.</summary>
    internal static readonly TimeSpan HpCoveredFor = TimeSpan.FromSeconds(3);

    // Since when and when last the HP % couldn't be read though the bar is up, and whether this log's start is dealt with:
    // the HP was read, or the player was told.
    private TimeSpan? _coveredSince, _coveredAt;
    private bool _hpSettled;

    private const string RestartBanner = ModuleId + ".restart-analysis";

    private void StopAsking()
    {
        if (_isAsking)
        {
            _isAsking = false;
            _context?.Alerts?.FightBanner.Dismiss(RestartBanner);
        }
    }

    private void ForgetReads()
    {
        StopAsking();
        (_bossSince, _bossSeenAt, _analysisDuration, _analysisMovedAt) = (null, null, null, null);
        (_coveredSince, _coveredAt) = (null, null);
    }

    private void SawBoss(BossHpRead read)
    {
        if (_bossSeenAt is not { } seen || read.Timestamp - seen > BossSeenWithin)
        {
            _bossSince = read.Timestamp;
        }
        _bossSeenAt = read.Timestamp;
        _coveredSince = null;
        _hpSettled |= IsRecording;
    }

    // Told once for each log, at its start only: covered later, the graph has a gap and nothing interrupts the fight.
    private void SawHpCovered(BossHpUnreadable evt)
    {
        if (_coveredSince is null || evt.Timestamp - _coveredAt > BossSeenWithin)
        {
            _coveredSince = evt.Timestamp;
        }
        _coveredAt = evt.Timestamp;
        if (_hpSettled || !IsRecording || evt.Timestamp - _coveredSince < HpCoveredFor)
        {
            return;
        }
        _hpSettled = true;
        if (BannerWhenHpCovered)
        {
            _context?.Alerts?.FightBanner.Show("Boss HP % is covered", icon: null, ModuleId);
        }
    }

    // A duration that changes: Battle Analysis runs, and there is nothing to remind of.
    private void SawAnalysis(BattleAnalysisRead read)
    {
        if (_analysisDuration is { } before && before != read.Duration)
        {
            _analysisMovedAt = read.Timestamp;
            StopAsking();
        }
        _analysisDuration = read.Duration;
    }

    // While a log is running, the boss's HP shows and Battle Analysis isn't seen running.
    private void RemindOfAnalysis(TimeSpan now)
    {
        var bossUp = _bossSeenAt is { } seen && now - seen <= BossSeenWithin && now - _bossSince >= AnalysisSeenWithin;
        var stopped = _analysisMovedAt is not { } moved || now - moved >= AnalysisSeenWithin;
        if (RemindAfterTransition && IsRecording && bossUp && stopped)
        {
            _isAsking = true;
            _context?.Alerts?.FightBanner.Hold("Start Battle Analysis again", RestartBanner);
        }
        else
        {
            StopAsking();
        }
    }

    /// <summary>Stops and saves what is being recorded, however it began, or else starts recording. A banner says which, or why it can't.</summary>
    public void ToggleRecording()
    {
        if (_context is not { } context)
        {
            return;
        }
        _recording?.Advance(context.Clock.Now); // one that was over anyway isn't stopped, but a new one begun
        if (_recording is not { } recording)
        {
            Tell("Turn Damage Graph on to log");
        }
        else if (IsRecording)
        {
            var result = recording.StopByHand(context.Clock.Now); // the banner of a saved one comes once it is written
            _picture = null;
            if (result == StopResult.NothingRead)
            {
                Tell("Nothing to save: Battle Analysis wasn't read");
            }
            else if (result == StopResult.TooShort && !BannerWhenSaved) // told already with it on
            {
                TellTooShort();
            }
        }
        else if (recording.StartByHand(context.Clock.Now))
        {
            _picture = null;
            if (recording.IsBossOn)
            {
                OnFightStarted(already: false);
            }
            if (BannerAtStart)
            {
                Tell(RecordKey.VirtualKey == 0 ? "Logging until you stop it" : $"Logging until you press {HotkeyText.Describe(RecordKey.VirtualKey, RecordKey.Modifiers)}");
            }
        }
        RefreshLabel();

        void Tell(string text) => context.Alerts?.FightBanner.Show(text, icon: null, ModuleId);
    }
}
