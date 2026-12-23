using System.Diagnostics;
using System.IO;
using MapleOverlay.App.Characters;
using MapleOverlay.Calibration;
using MapleOverlay.Vision.CharacterName;
using Xunit.Abstractions;

namespace MapleOverlay.App.Tests;

/// <summary>
/// Opt-in: reads the name from real game frames kept outside the repo (names are personal). Set
/// <c>MAPLEOVERLAY_NAME_FRAMES</c> to a folder holding PNG frames and an <c>expected.txt</c> with one
/// <c>file.png=Name</c> line per frame, and run with the detailed logger to see the reliability and the time per read.
/// </summary>
public sealed class CharacterNameLiveFramesTests(ITestOutputHelper output)
{
    [Fact]
    public void Names_are_read_from_real_frames()
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_NAME_FRAMES") is not { Length: > 0 } folder)
        {
            return;
        }
        var expected = File.ReadAllLines(Path.Combine(folder, "expected.txt"))
            .Where(l => l.Contains('=')).Select(l => l.Split('=', 2)).ToList();
        var known = expected.Select(e => e[1].Trim()).Distinct().Select(n => (n, n)).ToList();
        var recognizer = new WindowsTextRecognizer();
        Assert.True(recognizer.Available, "Windows has no text recognition language installed.");
        var reader = new CharacterNameReader(recognizer);
        reader.Read(64, 64, new byte[64 * 64 * 4]); // warm up the OCR engine

        var right = 0;
        var wrong = 0;
        var exact = 0;
        var total = TimeSpan.Zero;
        foreach (var e in expected)
        {
            var frame = TemplateImage.LoadPng(Path.Combine(folder, e[0].Trim()));
            var watch = Stopwatch.StartNew();
            var reading = reader.Read(frame.Width, frame.Height, frame.Pixels);
            watch.Stop();
            total += watch.Elapsed;
            var name = e[1].Trim();
            var matched = CharacterNameMatcher.Match(reading, known);
            var ok = matched == name;
            right += ok ? 1 : 0;
            wrong += matched is not null && !ok ? 1 : 0;
            // What the chooser would show for a character the app doesn't know yet.
            exact += reading.Consensus() == name ? 1 : 0;
            var verdict = ok ? "OK" : matched is null ? "MISS" : "WRONG";
            output.WriteLine($"{e[0].Trim()} {frame.Width}x{frame.Height}: {verdict} {watch.ElapsedMilliseconds} ms guesses=[{string.Join(", ", reading.Guesses)}]");
        }
        output.WriteLine($"{right}/{expected.Count} matched, {wrong} wrong, {exact} read exactly, {total.TotalMilliseconds / expected.Count:F0} ms per read");
        Assert.Equal(expected.Count, right);
    }
}
