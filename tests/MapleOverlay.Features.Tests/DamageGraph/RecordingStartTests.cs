using System.IO;
using MapleOverlay.Features.DamageGraph.Video;

namespace MapleOverlay.Features.Tests.DamageGraph;

public class RecordingStartTests
{
    private static readonly DateTime Video = new(2026, 3, 10, 14, 35, 10, DateTimeKind.Local);

    private static DateTimeOffset FightAt(double secondsIn) => new DateTimeOffset(Video.AddSeconds(secondsIn)).ToUniversalTime();

    [Theory]
    [InlineData("2026-03-10 14-35-10.mkv")]
    [InlineData("2026-03-10_14-35-10.mp4")]
    [InlineData("20260310_143510.mp4")]
    [InlineData("2026-03-10 14_35_10.mov")]
    [InlineData("2026.03.10 - 14.35.10.03.mp4")]
    [InlineData("Replay 2026-03-10 14-35-10 boss.mp4")]
    [InlineData("MapleStory 2026.03.10 - 14.35.10.03.DVR.mp4")]
    [InlineData("take_7_2026-03-10T14-35-10.webm")]
    [InlineData("2026-99-10 14-35-10 then 2026-03-10 14-35-10.mp4")]
    public void The_videos_start_is_read_from_its_name(string name) =>
        Assert.Equal(75, RecordingStart.Guess(Path.Combine("videos", name), FightAt(75), Video.AddDays(-1), 600));

    [Theory]
    [InlineData("boss.mp4")]
    [InlineData("2026-03-10.mp4")]
    [InlineData("14-35-10.mp4")]
    [InlineData("2026-13-10 14-35-10.mp4")]
    [InlineData("2026-03-10 25-35-10.mp4")]
    [InlineData("12026-03-10 14-35-10.mp4")]
    [InlineData("2026-03-10 14-35-100.mp4")]
    [InlineData("2026-0310 14-35-10.mp4")]
    public void Without_a_date_and_time_in_the_name_the_files_creation_counts(string name) =>
        Assert.Equal(20, RecordingStart.Guess(name, FightAt(75), Video.AddSeconds(55), 600));

    [Fact]
    public void Only_the_files_name_is_read_not_its_folders() =>
        Assert.Null(RecordingStart.Guess(Path.Combine("2026-03-10 14-35-10", "boss.mp4"), FightAt(75), Video.AddDays(-1), 600));

    [Theory]
    [InlineData(-30, 600.0, -30.0)]
    [InlineData(-31, 600.0, null)]
    [InlineData(600, 600.0, 600.0)]
    [InlineData(601, 600.0, null)]
    [InlineData(43200, null, 43200.0)]
    [InlineData(43201, null, null)]
    public void The_fight_must_start_within_the_video(double secondsIn, double? length, double? expected) =>
        Assert.Equal(expected, RecordingStart.Guess("2026-03-10 14-35-10.mp4", FightAt(secondsIn), Video.AddDays(-1), length));

    [Fact]
    public void A_name_that_does_not_fit_gives_way_to_the_creation_time()
    {
        Assert.Equal(40, RecordingStart.Guess("2026-03-09 14-35-10.mp4", FightAt(75), Video.AddSeconds(35), 600));
        Assert.Null(RecordingStart.Guess("2026-03-09 14-35-10.mp4", FightAt(75), Video.AddSeconds(200), 600));
    }

    [Theory]
    [InlineData("2026-03-10 14-35-10.mp4", 900, 5000, 0)] // its name
    [InlineData("boss.mp4", 0, 600, 0)] // created as it began
    [InlineData("boss.mp4", 90000, 600, 0)] // a copy: written last at its end, 600 s after it began
    public void A_videos_beginning_is_its_names_or_else_the_earlier_of_its_files(string name, double created, double written, double expected) =>
        Assert.Equal(Video.AddSeconds(expected), RecordingStart.Began(name, Video.AddSeconds(created), Video.AddSeconds(written), TimeSpan.FromSeconds(600)));
}
