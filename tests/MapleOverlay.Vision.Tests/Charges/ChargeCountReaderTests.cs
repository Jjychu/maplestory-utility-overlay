using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.Charges;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.Charges;

/// <summary>
/// Reads the counts of icons cut from 720p captures (<c>tests/fixtures/charges</c>, named
/// <c>source-count-time.png</c>).
/// </summary>
public class ChargeCountReaderTests
{
    public static TheoryData<string> Files()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.GetFiles(Folder(), "*.png").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(path));
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Reads_the_count_on_a_captured_icon(string file) =>
        Assert.Equal(Expected(file), Read(file, scale: 1));

    [Theory]
    [MemberData(nameof(Files))]
    public void Reads_the_count_at_twice_the_size(string file) =>
        Assert.Equal(Expected(file), Read(file, scale: 2));

    [Theory]
    [InlineData(2253, 1352, 3)] // A quickslot count in a box, whose border must not read as a tens digit.
    [InlineData(1619, 1124, 6)] // A buff favorites count.
    public void Reads_a_count_on_a_1440p_screenshot(int x, int y, int expected) =>
        Assert.Equal(expected, ChargeCountReader.Read(
            GoldenFrames.Load("08_1440p_no-boss-bar_cooldowns_buff-timers.png"), x, y, 64));

    [Fact]
    public void A_box_outside_the_frame_reads_nothing() =>
        Assert.Null(ChargeCountReader.Read(Frame("quickslot-5-140927.png", 1), 1, 0, 32));

    private static int? Expected(string file) =>
        file.Split('-') is ["none", ..] ? null : int.Parse(file.Split('-')[1], System.Globalization.CultureInfo.InvariantCulture);

    private static int? Read(string file, int scale) =>
        ChargeCountReader.Read(Frame(file, scale), 0, 0, 32 * scale);

    private static CapturedFrame Frame(string file, int scale)
    {
        var (width, height, bgra) = GoldenFrames.DecodePng(File.ReadAllBytes(Path.Combine(Folder(), file)));
        var scaled = new byte[width * scale * height * scale * 4];
        for (var y = 0; y < height * scale; y++)
        {
            for (var x = 0; x < width * scale; x++)
            {
                bgra.AsSpan((y / scale * width + x / scale) * 4, 4).CopyTo(scaled.AsSpan((y * width * scale + x) * 4));
            }
        }
        return new CapturedFrame(width * scale, height * scale, width * scale * 4, scaled, default);
    }

    private static string Folder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return Path.Combine(dir.FullName, "tests", "fixtures", "charges");
            }
        }
        throw new InvalidOperationException("Can't find the repo root.");
    }
}
