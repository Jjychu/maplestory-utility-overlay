using System.Windows.Input;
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
            RecordKey.VirtualKey == 0 ? "Still recording. Stop it in the quick menu"
            : $"Still recording. Press {HotkeyText.Describe(RecordKey.VirtualKey, RecordKey.Modifiers)} to stop",
            icon: null, ModuleId);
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
            Tell("Turn Damage Graph on to record");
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
                Tell(RecordKey.VirtualKey == 0 ? "Recording until you stop it" : $"Recording until you press {HotkeyText.Describe(RecordKey.VirtualKey, RecordKey.Modifiers)}");
            }
        }
        RefreshLabel();

        void Tell(string text) => context.Alerts?.FightBanner.Show(text, icon: null, ModuleId);
    }
}
