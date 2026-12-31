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

    /// <summary>How long after the boss's HP shows again Battle Analysis is given to be seen moving.</summary>
    internal static readonly TimeSpan AnalysisSeenWithin = TimeSpan.FromSeconds(4);

    // After a transition: when the boss's HP was read again, and Battle Analysis's duration as first read since then.
    private TimeSpan? _barGoneAt, _bossBackAt, _analysisBack;
    private bool _awaitsRestart;

    private void ForgetTransition()
    {
        (_barGoneAt, _bossBackAt, _analysisBack) = (null, null, null);
        _awaitsRestart = false;
    }

    // The quickslot bar was gone a while and is back: a phase changed, which often stops Battle Analysis.
    private void RemindLaterOfAnalysis(QuickslotBarShown shown)
    {
        var gone = _barGoneAt is { } at ? shown.Timestamp - at : TimeSpan.Zero;
        ForgetTransition();
        _awaitsRestart = RemindAfterTransition && gone >= TimeSpan.FromSeconds(TransitionSeconds);
    }

    private void SawBossAgain(BossHpRead read)
    {
        if (_awaitsRestart)
        {
            _bossBackAt ??= read.Timestamp;
        }
    }

    // A duration that changes after the boss is back: it runs, and there is nothing to remind of.
    private void SawAnalysis(BattleAnalysisRead read)
    {
        if (!_awaitsRestart || _bossBackAt is null)
        {
            return;
        }
        if (_analysisBack is { } before && before != read.Duration)
        {
            _awaitsRestart = false;
        }
        _analysisBack ??= read.Duration;
    }

    private void RemindOfAnalysis(FightRecording recording, TimeSpan now)
    {
        if (!_awaitsRestart || _bossBackAt is not { } back || now - back < AnalysisSeenWithin)
        {
            return;
        }
        _awaitsRestart = false;
        if (recording.IsInBossFight || recording.IsBossOn || IsRecording)
        {
            _context?.Alerts?.FightBanner.Show("Start Battle Analysis again", icon: null, ModuleId);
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
