using System.Runtime.InteropServices;
using MapleOverlay.App.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>Opens the real sound device with silent sounds; does nothing on a machine that has none.</summary>
public class WaveSoundTests
{
    [DllImport("winmm.dll")]
    private static extern uint waveOutGetNumDevs();

    [Fact]
    public async Task Two_sounds_are_open_at_once_and_each_closes_when_disposed()
    {
        if (waveOutGetNumDevs() == 0)
        {
            return;
        }
        var chime = WaveSound.Play(DefaultSound.CreateWav(0));
        var tick = WaveSound.Play(DefaultSound.CreateTickWav(0));

        await Task.WhenAll(chime.Started, tick.Started);

        Assert.False(chime.IsClosed);
        Assert.False(tick.IsClosed);

        tick.Dispose();
        Assert.False(chime.IsClosed);
        chime.Dispose();
        chime.Dispose();
        Assert.True(chime.IsClosed);
    }

    [Fact]
    public async Task A_sound_stopped_before_it_began_stays_closed()
    {
        var tick = WaveSound.Play(DefaultSound.CreateTickWav(0));
        tick.Dispose();

        await tick.Started;

        Assert.True(tick.IsClosed);
    }

    [Fact]
    public async Task A_sound_closes_itself_after_it_has_played()
    {
        if (waveOutGetNumDevs() == 0)
        {
            return;
        }
        var tick = WaveSound.Play(DefaultSound.CreateTickWav(0));

        await tick.Started;

        Assert.True(SpinWait.SpinUntil(() => tick.IsClosed, TimeSpan.FromSeconds(10)));
    }
}
