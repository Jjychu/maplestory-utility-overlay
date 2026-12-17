using System.Globalization;
using MapleOverlay.Features.SkillNotifier;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>The labels beside the skill page's sliders are bound to the slider's own value, a double, so they must read doubles as well as ints.</summary>
public class SliderLabelConverterTests
{
    private static string Seconds(object? value) =>
        (string)new SecondsLabelConverter().Convert(value, typeof(string), null, CultureInfo.InvariantCulture);

    private static string Wait(object? value) =>
        (string)new WaitLabelConverter().Convert(value, typeof(string), null, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(1500, "1.5 s")]
    [InlineData(1500.0, "1.5 s")]
    [InlineData(100.0, "0.1 s")]
    [InlineData(30000.0, "30.0 s")]
    public void Seconds_label_shows_a_slider_value(object value, string expected) =>
        Assert.Equal(expected.Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator), Seconds(value));

    [Fact]
    public void Seconds_label_is_empty_for_no_value() => Assert.Equal("", Seconds(null));

    [Theory]
    [InlineData(5, "5 s")]
    [InlineData(5.0, "5 s")]
    [InlineData(0.0, "Off")]
    [InlineData(0, "Off")]
    public void Wait_label_shows_a_slider_value(object value, string expected) => Assert.Equal(expected, Wait(value));
}
