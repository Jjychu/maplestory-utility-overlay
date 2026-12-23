using MapleOverlay.Vision.CharacterName;

namespace MapleOverlay.Vision.Tests.CharacterName;

/// <summary>Reading and matching names. Names here are made up.</summary>
public sealed class CharacterNameReaderTests
{
    [Theory]
    [InlineData("Lv.294 Pebbleton", "Pebbleton")]
    [InlineData("LV. 294 Pebbleton", "Pebbleton")]
    [InlineData("LV.ZS4 Pebbleton", "Pebbleton")]
    [InlineData("LV. SunPetal", "SunPetal")]
    [InlineData("Lv.280 SunPetal;.", "SunPetal")]
    [InlineData("SunPetal", "SunPetal")]
    [InlineData("Lv.280", null)]
    [InlineData("Lv.Zl I CopperKettle", "CopperKettle")]
    [InlineData("Lv.280 Sunpetaly O 26", "Sunpetaly")]
    public void The_name_is_the_word_after_the_level(string line, string? expected) =>
        Assert.Equal(expected, CharacterNameReader.Guess(line));

    [Fact]
    public void Guesses_from_every_enlargement_are_pooled_and_the_commonest_wins()
    {
        var recognizer = new Sequence("Lv.5 Moonbeam", "Lv.5 Moonbearn", "Lv.5 Moonbeam");
        var reading = new CharacterNameReader(recognizer).Read(1280, 720, new byte[1280 * 720 * 4]);

        Assert.Equal("Moonbeam", reading.Consensus());
        Assert.Equal(3, reading.Guesses.Count);
    }

    [Fact]
    public void A_picture_of_the_wrong_size_reads_nothing() =>
        Assert.Empty(new CharacterNameReader(new Sequence("Lv.5 X")).Read(1280, 720, new byte[10]).Guesses);

    [Fact]
    public void Only_the_bottom_left_band_is_read_and_it_scales_with_the_height()
    {
        Assert.Equal((0, 1440 - 110, 600, 90), CharacterNameReader.Region(2560, 1440));
        var small = CharacterNameReader.Region(1280, 720);
        Assert.Equal((0, 720 - 55, 300, 45), small);
    }

    [Theory]
    [InlineData("Moonbeam", "moonbeam", true)]
    [InlineData("Moonbeam", "Moonbearn", true)]
    [InlineData("Moonbeam", "Sunbeam", false)]
    [InlineData("Ann", "Anne", false)]
    public void Matching_allows_a_slip_in_longer_names_only(string known, string read, bool matches)
    {
        var reading = new NameReading([], [read]);

        Assert.Equal(matches ? "k" : null, CharacterNameMatcher.Match(reading, [("k", known)]));
    }

    [Fact]
    public void Two_equally_close_characters_match_neither() =>
        Assert.Null(CharacterNameMatcher.Match(new NameReading([], ["Moonbeaz"]), [("a", "Moonbeam"), ("b", "Moonbeas")]));

    [Theory]
    [InlineData("Lumos", "Lurnos")]
    [InlineData("Pimlet", "Pirnlet")]
    [InlineData("Hornet", "Homet")]
    [InlineData("Barn", "Bam")]
    public void Rn_and_m_count_as_the_same(string known, string read) =>
        Assert.Equal("k", CharacterNameMatcher.Match(new NameReading([], [read]), [("k", known)]));

    [Theory]
    [InlineData("a", "Barn", "Barn", "Bam")]
    [InlineData("b", "Bam", "Bam", "Bam")]
    [InlineData(null, "Barn", "Bam")]
    public void Names_that_differ_only_by_rn_go_by_the_commoner_spelling(string? expected, params string[] guesses) =>
        Assert.Equal(expected, CharacterNameMatcher.Match(new NameReading([], guesses), [("a", "Barn"), ("b", "Bam")]));

    [Fact]
    public void A_name_inside_the_one_read_is_someone_else()
    {
        var reading = new NameReading(["Lv.200 SunPetal"], ["SunPetal"]);

        Assert.Null(CharacterNameMatcher.Match(reading, [("k", "Petal")]));
        Assert.Equal("full", CharacterNameMatcher.Match(reading, [("k", "Petal"), ("full", "SunPetal")]));
    }

    [Fact]
    public void A_name_stuck_to_the_level_is_found() =>
        Assert.Equal("k", CharacterNameMatcher.Match(new NameReading([], ["Lv294SunPetal"]), [("k", "SunPetal")]));

    private sealed class Sequence(params string[] lines) : ITextRecognizer
    {
        private int _next;

        public IReadOnlyList<string> Recognize(int width, int height, byte[] bgra) => [lines[_next++ % lines.Length]];
    }
}
