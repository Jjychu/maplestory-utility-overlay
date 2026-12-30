using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// Real 1440p pictures (cropped to the icons) of the game's options for the number on skills and buffs: "Side, Normal",
/// "Middle, Normal" and "Middle, Large", as Default, Sec. and Min. + Sec. Read off the pictures by eye.
/// </summary>
public class CooldownOptionPicturesTests
{
    // Burst, mini burst and one more skill. "1m" is a white 1: whole minutes.
    [Theory]
    [InlineData("default-ratio_side-default", "1m 45 45")]
    [InlineData("default-ratio_side-sec", "95 39 39")]
    [InlineData("default-ratio_side-minsec", "83 27 27")]
    [InlineData("default-ratio_mid-default", "1m 13 13")]
    [InlineData("default-ratio_mid-sec", "93 37 37")]
    [InlineData("default-ratio_mid-minsec", "75 19 19")]
    [InlineData("filter_side-sec", "92 36 36")]
    [InlineData("filter_side-minsec", "86 30 30")]
    [InlineData("filter_mid-default", "1m 23 23")]
    [InlineData("filter_mid-sec", "71 15 15")]
    [InlineData("filter_mid-minsec", "108 52 52")]
    [InlineData("filter_large-default", "1m 41 41")]
    [InlineData("ideal_side-default", "1m 49 49")]
    [InlineData("ideal_side-sec", "100 44 44")]
    [InlineData("ideal_side-minsec", "94 38 38")]
    [InlineData("ideal_mid-default", "1m 31 31")]
    [InlineData("ideal_mid-sec", "80 24 24")]
    [InlineData("ideal_mid-minsec", "108 51 51")]
    [InlineData("ideal_large-default", "1m 46 46")]
    public void Skills(string picture, string expected)
    {
        var frame = Load("skills_" + picture);
        var size = frame.Height - 16;
        Assert.Equal(expected, string.Join(' ', Enumerable.Range(0, 3).Select(i => Read(frame, onSkill: true, 8 + i * (size + 16), 8, size))));
    }

    // The top row's ten buffs, then the bottom row's seven, of which one is timed (its number goes in its last seconds).
    // "-" in the top row: a corner 47 on yellow art and a white 1 on a white icon aren't read.
    [Theory]
    [InlineData("large-default", "46 46 35 55 - 54 2m 2m 2m 1m", "25")]
    [InlineData("side-default", "- 47 36 56 - 55 3m 3m 3m 2m", "26")]
    [InlineData("side-sec", "42 42 31 50 99 50 188 188 188 137", "21")]
    [InlineData("side-minsec", "38 38 26 46 95 46 184 184 184 133", "17")]
    [InlineData("mid-default", "29 29 17 37 1m 37 2m 2m 2m 2m", "8")]
    [InlineData("mid-sec", "22 22 11 30 79 30 168 168 168 117", "-")]
    [InlineData("mid-minsec", "49 49 38 58 106 57 161 161 161 110", "28")]
    public void Buffs(string picture, string top, string timedBelow)
    {
        var frame = Load("buffs_ideal_" + picture);
        string Row(int y, int from, int count) =>
            string.Join(' ', Enumerable.Range(from, count).Select(i => Read(frame, onSkill: false, 12 + 64 * i, y, 64)));
        Assert.Equal(top, Row(6, 0, 10));
        Assert.Equal($"- - - - {timedBelow} - -", Row(80, 3, 7));
    }

    // The third, orange one shows 4:17 too: its art hides the colon, and it was once read as 4.
    [Fact]
    public void Buffs_at_the_default_ratio()
    {
        var frame = Load("buffs_default-ratio_side-minsec");
        Assert.Equal(
            "257 257 - 31 31 20 40 88 39 206",
            string.Join(' ', Enumerable.Range(0, 10).Select(i => Read(frame, onSkill: false, 12 + 60 * i, 6, 60))));
    }

    private static string Read(CapturedFrame frame, bool onSkill, int x, int y, int size)
    {
        var read = new IconNumberReader(onSkill).Read(frame, x, y, size);
        return read.Time is { } time ? $"{time.TotalSeconds}" : read.Minutes is { } minutes ? $"{minutes}m" : "-";
    }

    private static CapturedFrame Load(string name)
    {
        var (width, height, bgra) = GoldenFrames.DecodePng(File.ReadAllBytes(RepoFiles.Fixture("cooldown-options", name + ".png")));
        return new CapturedFrame(width, height, width * CapturedFrame.BytesPerPixel, bgra, default);
    }
}
