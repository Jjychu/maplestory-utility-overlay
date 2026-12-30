using System.Windows.Input;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph;

// Recording when the player says so, for what isn't a boss fight.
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

    /// <summary>Starts recording, or stops and saves it. A banner says which, or why it can't.</summary>
    public void ToggleRecording()
    {
        if (_context is not { } context)
        {
            return;
        }
        if (_recording is not { } recording)
        {
            Tell("Turn Damage Graph on to record");
        }
        else if (recording.IsByHand)
        {
            if (!recording.StopByHand(context.Clock.Now)) // the banner of a saved one comes once it is written
            {
                Tell("Nothing to save: Battle Analysis wasn't read");
            }
        }
        else if (!recording.StartByHand(context.Clock.Now))
        {
            Tell("This boss fight is already being recorded");
        }
        else if (BannerAtStart)
        {
            Tell(RecordKey.VirtualKey == 0 ? "Recording until you stop it" : $"Recording until you press {HotkeyText.Describe(RecordKey.VirtualKey, RecordKey.Modifiers)}");
        }

        void Tell(string text) => context.Alerts?.FightBanner.Show(text, icon: null, ModuleId);
    }
}
