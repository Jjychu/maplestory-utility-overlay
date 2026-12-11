namespace MapleOverlay.Calibration.Tests;

public class GeometryTests
{
    private static readonly PixelSize Client = new(1280, 720);

    [Theory]
    [InlineData(0, 0, 1280, 720, true)]
    [InlineData(10, 10, 32, 32, true)]
    [InlineData(1248, 688, 32, 32, true)]
    [InlineData(1249, 0, 32, 32, false)]
    [InlineData(0, 689, 32, 32, false)]
    [InlineData(-1, 0, 32, 32, false)]
    [InlineData(0, 0, 0, 32, false)]
    [InlineData(0, 0, 32, -5, false)]
    public void FitsInside_checks_bounds_and_size(int x, int y, int w, int h, bool expected)
    {
        Assert.Equal(expected, new PixelRect(x, y, w, h).FitsInside(Client));
    }

    [Fact]
    public void FitsInside_does_not_overflow()
    {
        Assert.False(new PixelRect(int.MaxValue - 1, 0, 10, 10).FitsInside(Client));
    }

    [Fact]
    public void Contains_and_Offset()
    {
        var outer = new PixelRect(100, 100, 50, 50);
        Assert.True(outer.Contains(new PixelRect(100, 100, 50, 50)));
        Assert.True(outer.Contains(new PixelRect(110, 120, 10, 10)));
        Assert.False(outer.Contains(new PixelRect(140, 140, 11, 5)));
        Assert.Equal(new PixelRect(105, 95, 50, 50), outer.Offset(5, -5));
    }

    [Fact]
    public void ProfileKey_file_name_round_trips()
    {
        var key = new ProfileKey(new PixelSize(2560, 1440), "large");

        Assert.Equal("2560x1440_large", key.FileName);
        Assert.True(ProfileKey.TryParse(key.FileName, out var parsed));
        Assert.Equal(key, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Default")]
    [InlineData("100%")]
    [InlineData("a--b")]
    [InlineData("../x")]
    public void ProfileKey_rejects_unsafe_ui_scale(string uiScale)
    {
        Assert.Throws<ArgumentException>(() => new ProfileKey(Client, uiScale));
    }

    [Fact]
    public void ProfileKey_rejects_empty_client_size()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProfileKey(new PixelSize(0, 720), "default"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1280x720")]
    [InlineData("1280x720_")]
    [InlineData("0x720_default")]
    [InlineData(".tmp-1280x720_default-abc")]
    [InlineData("1280x720_Default")]
    public void ProfileKey_TryParse_rejects_other_names(string? name)
    {
        Assert.False(ProfileKey.TryParse(name, out var key));
        Assert.Null(key);
    }
}
