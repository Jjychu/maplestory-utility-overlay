using MapleOverlay.App.Updates;

namespace MapleOverlay.App.Tests.Updates;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("V1.2.3", "1.2.3")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData(" v0.1.0 ", "0.1.0")]
    [InlineData("1.2", "1.2")]
    [InlineData("v1.2.3-beta.1", "1.2.3-beta.1")]
    [InlineData("0.1.0+abc123def", "0.1.0")]
    [InlineData("1.0.0-rc.1+build.5", "1.0.0-rc.1")]
    public void Parses_tags_and_assembly_versions(string text, string expected)
    {
        Assert.True(ReleaseVersion.TryParse(text, out var version));
        Assert.Equal(expected, version.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v")]
    [InlineData("latest")]
    [InlineData("1..2")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-beta..1")]
    [InlineData("-1.2.3")]
    [InlineData("99999999999.0.0")]
    public void Rejects_things_that_arent_versions(string? text)
    {
        Assert.False(ReleaseVersion.TryParse(text, out _));
    }

    [Theory]
    [InlineData("1.0.1", "1.0.0")]
    [InlineData("1.1.0", "1.0.9")]
    [InlineData("2.0.0", "1.99.99")]
    [InlineData("1.10.0", "1.9.0")]
    [InlineData("v1.0.0", "1.0.0-rc.1")]
    [InlineData("1.0.0-rc.1", "1.0.0-beta.2")]
    [InlineData("1.0.0-beta.11", "1.0.0-beta.2")]
    [InlineData("1.0.0-beta.1", "1.0.0-beta")]
    [InlineData("1.0.0-alpha.beta", "1.0.0-alpha.1")]
    [InlineData("1.0.1-beta.1", "1.0.0")]
    public void Newer_compares_greater(string newer, string older)
    {
        var a = ReleaseVersion.Parse(newer);
        var b = ReleaseVersion.Parse(older);

        Assert.True(a > b);
        Assert.True(b < a);
        Assert.False(a.Equals(b));
    }

    [Theory]
    [InlineData("v1.2.0", "1.2.0")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("1.2.0+one", "1.2.0+two")]
    public void Equivalent_versions_are_equal(string left, string right)
    {
        var a = ReleaseVersion.Parse(left);
        var b = ReleaseVersion.Parse(right);

        Assert.Equal(0, a.CompareTo(b));
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Knows_prereleases()
    {
        Assert.True(ReleaseVersion.Parse("v1.0.0-beta.1").IsPrerelease);
        Assert.False(ReleaseVersion.Parse("v1.0.0").IsPrerelease);
    }

    [Fact]
    public void The_app_reports_the_version_from_its_project()
    {
        // Local builds use <Version> from the App project; releases override it from the tag.
        Assert.True(UpdateCheck.CurrentVersion > ReleaseVersion.Parse("0.0.0"));
    }
}
