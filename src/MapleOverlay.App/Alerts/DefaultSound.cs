using System.IO;
using System.Text;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The bundled default alert sound: a short two-note chime generated in code as a 16-bit mono PCM WAV, so
/// there is no audio file to ship. The volume is baked into the samples.
/// </summary>
internal static class DefaultSound
{
    public const int SampleRate = 22050;

    private static readonly (double Frequency, double Seconds)[] Notes = [(880.0, 0.14), (1318.5, 0.26)];

    /// <summary>One short, dry click for a countdown: a single high note that dies away fast, unlike the chime.</summary>
    public static byte[] CreateTickWav(double volume) => Render(volume, [(1760.0, 0.05)], decay: 3.0);

    public static byte[] CreateWav(double volume) => Render(volume, Notes, decay: 1.5);

    private static byte[] Render(double volume, (double Frequency, double Seconds)[] notes, double decay)
    {
        var gain = double.IsFinite(volume) ? Math.Clamp(volume, 0, 1) * 0.6 : 0;
        var samples = new List<short>();
        foreach (var (frequency, seconds) in notes)
        {
            var count = (int)(SampleRate * seconds);
            for (var i = 0; i < count; i++)
            {
                var t = (double)i / SampleRate;
                var envelope = Math.Min(1.0, i / 200.0) * Math.Pow(1.0 - (double)i / count, decay); // click-free, decaying
                samples.Add((short)Math.Round(Math.Sin(2 * Math.PI * frequency * t) * envelope * gain * short.MaxValue));
            }
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        var dataLength = samples.Count * 2;
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataLength);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataLength);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }
        writer.Flush();
        return stream.ToArray();
    }
}
