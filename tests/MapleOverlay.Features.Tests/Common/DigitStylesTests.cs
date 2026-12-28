using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Tests.Common;

public class DigitStylesTests
{
    public static TheoryData<string> Styles => [.. DigitStyle.All.Select(s => s.Id)];

    [Fact]
    public void Classic_gold_is_the_default_and_draws_exactly_what_PixelDigits_draws()
    {
        Assert.Same(DigitStyle.Classic, DigitStyle.All[0]);
        Assert.Same(DigitStyle.Classic, DigitStyle.Find(null));
        Assert.Same(DigitStyle.Classic, DigitStyle.Find("no-such-style"));
        Assert.Same(DigitColor.Gold, DigitColor.Presets[0]);
        Assert.Same(DigitColor.Gold, DigitColor.Find(null));
        Assert.Same(DigitColor.Gold, DigitColor.Find("no-such-colour"));
        var expected = PixelDigits.Render("17");
        var actual = DigitStyle.Classic.Render("17", DigitColor.Gold);
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        Assert.Equal(expected.ToBgra(PixelDigits.FillColor, PixelDigits.OutlineColor), actual.Bgra);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Every_style_draws_ten_different_digits_cut_to_their_ink(string id)
    {
        var style = DigitStyle.Find(id);
        var images = Enumerable.Range(0, 10).Select(d => style.Render(d.ToString(), DigitColor.Gold)).ToList();
        Assert.Equal(10, images.Select(i => Convert.ToBase64String(i.Bgra)).Distinct().Count());
        foreach (var image in images)
        {
            Assert.Equal(image.Width * image.Height * 4, image.Bgra.Length);
            bool Ink(int x, int y) => image.Bgra[(y * image.Width + x) * 4 + 3] != 0;
            Assert.Contains(Enumerable.Range(0, image.Height), y => Ink(0, y));
            Assert.Contains(Enumerable.Range(0, image.Height), y => Ink(image.Width - 1, y));
            Assert.Contains(Enumerable.Range(0, image.Width), x => Ink(x, 0));
            Assert.Contains(Enumerable.Range(0, image.Width), x => Ink(x, image.Height - 1));
        }
        Assert.True(style.Render("11", DigitColor.Gold).Width > style.Render("1", DigitColor.Gold).Width);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Colour_changes_the_pixels_but_not_the_shape(string id)
    {
        var style = DigitStyle.Find(id);
        var images = DigitColor.Presets.Select(c => style.Render("24", c)).ToList();
        Assert.Equal(DigitColor.Presets.Count, images.Select(i => Convert.ToBase64String(i.Bgra)).Distinct().Count());
        static bool[] Alpha(DigitImage image) => [.. image.Bgra.Where((_, i) => i % 4 == 3).Select(a => a != 0)];
        Assert.All(images, image => Assert.Equal(Alpha(images[0]), Alpha(image)));
    }

    [Fact]
    public void A_picked_colour_is_flat_with_an_outline_that_stands_out()
    {
        Assert.Same(DigitColor.Flame, DigitColor.Find("#ff7a1f"));
        Assert.Equal(new DigitColor("#C864FA", 0xFFC864FA, 0xFFC864FA, 0xFF140A19), DigitColor.Find("#c864fa"));
        Assert.Equal(0xFFFFFFFF, DigitColor.Find("#101040").Outline);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Text_without_digits_draws_nothing(string id)
    {
        var style = DigitStyle.Find(id);
        Assert.Equal(0, style.Render(null, DigitColor.Gold).Width);
        Assert.Equal(0, style.Render("x", DigitColor.Gold).Width);
    }
}
