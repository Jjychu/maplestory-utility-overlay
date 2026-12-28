using MapleOverlay.Features.Charges;

namespace MapleOverlay.Features.Tests.Charges;

public class ChargeAlertTests
{
    [Theory]
    [InlineData(4, false, 0)]
    [InlineData(5, true, 1)]
    [InlineData(9, true, 1)]
    public void Without_a_build_up_it_is_off_until_the_number_is_reached(int count, bool reached, double level)
    {
        var alert = new ChargeAlert { At = 5 };

        Assert.Equal(reached, alert.Reached(count));
        Assert.Equal(level, alert.Level(count));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0.25)]
    [InlineData(4, 0.75)]
    [InlineData(5, 1)]
    public void A_build_up_grows_from_its_start_to_full_strength(int count, double level)
    {
        var alert = new ChargeAlert { At = 5, BuildUp = true, From = 2 };

        Assert.Equal(level, alert.Level(count));
    }

    [Fact]
    public void A_count_going_down_builds_up_the_other_way()
    {
        var alert = new ChargeAlert { At = 1, BuildUp = true, From = 4 };

        Assert.Equal(0, alert.Level(5));
        Assert.Equal(0.25, alert.Level(4));
        Assert.Equal(1, alert.Level(0));
        Assert.True(alert.Reached(1));
        Assert.False(alert.Reached(2));
    }

    [Fact]
    public void Zero_means_the_number_is_gone()
    {
        var alert = new ChargeAlert { At = 0 };

        Assert.True(alert.Reached(0));
        Assert.False(alert.Reached(1));
    }

    [Theory]
    [InlineData(1, 0.3)]
    [InlineData(3, 0.45)]
    [InlineData(5, 0.6)]
    [InlineData(8, 0.6)]
    public void Opacity_goes_from_the_first_percentage_to_the_second(int count, double opacity)
    {
        var alert = new ChargeAlert { At = 5, BuildUp = true, From = 1, FromPercent = 30, ToPercent = 60 };

        Assert.Equal(opacity, alert.Opacity(count));
    }
}
