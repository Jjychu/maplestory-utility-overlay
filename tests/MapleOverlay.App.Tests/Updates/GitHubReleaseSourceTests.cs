using System.Net;
using System.Net.Http;
using System.Text.Json;
using MapleOverlay.App.Updates;

namespace MapleOverlay.App.Tests.Updates;

public class GitHubReleaseSourceTests
{
    private const string ReleaseJson = """
        {
          "url": "https://api.github.com/repos/Jjychu/maplestory-utility-overlay/releases/1",
          "html_url": "https://github.com/Jjychu/maplestory-utility-overlay/releases/tag/v1.2.0",
          "tag_name": "v1.2.0",
          "name": "MapleOverlay 1.2.0",
          "draft": false,
          "prerelease": false,
          "assets": [ { "name": "MapleOverlay-1.2.0-win-x64.zip" } ]
        }
        """;

    [Fact]
    public void Parses_a_release()
    {
        var release = GitHubReleaseSource.Parse(ReleaseJson);

        Assert.Equal("v1.2.0", release.TagName);
        Assert.Equal("https://github.com/Jjychu/maplestory-utility-overlay/releases/tag/v1.2.0", release.PageUrl);
        Assert.False(release.IsPrerelease);
        Assert.False(release.IsDraft);
    }

    [Fact]
    public void Reads_prerelease_and_draft_flags()
    {
        var release = GitHubReleaseSource.Parse("""{ "tag_name": "v2.0.0-beta.1", "prerelease": true, "draft": true }""");

        Assert.True(release.IsPrerelease);
        Assert.True(release.IsDraft);
    }

    [Theory]
    [InlineData("""{ "message": "Not Found" }""")]
    [InlineData("""{ "tag_name": 5 }""")]
    [InlineData("[]")]
    [InlineData("not json")]
    public void Rejects_responses_that_arent_a_release(string json)
    {
        Assert.ThrowsAny<JsonException>(() => GitHubReleaseSource.Parse(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.example/Jjychu/maplestory-utility-overlay/releases/tag/v1.2.0")]
    [InlineData("http://github.com/Jjychu/maplestory-utility-overlay/releases/tag/v1.2.0")]
    [InlineData("https://github.com/someone-else/repo/releases/tag/v1.2.0")]
    [InlineData("https://github.com:8443/Jjychu/maplestory-utility-overlay/releases/tag/v1.2.0")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("not a url")]
    public void Only_this_repos_release_pages_are_opened(string? url)
    {
        Assert.Equal(
            "https://github.com/Jjychu/maplestory-utility-overlay/releases/tag/v1.2.0",
            GitHubReleaseSource.SafePageUrl(url, "v1.2.0"));
    }

    [Fact]
    public async Task Asks_the_latest_release_endpoint_with_api_headers()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, ReleaseJson));
        using var http = GitHubReleaseSource.CreateHttpClient(TimeSpan.FromSeconds(5), handler);

        var release = await new GitHubReleaseSource(http).GetLatestAsync(false, CancellationToken.None);

        Assert.Equal("v1.2.0", release!.TagName);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.github.com/repos/Jjychu/maplestory-utility-overlay/releases/latest", request.RequestUri!.AbsoluteUri);
        Assert.Contains("MapleOverlay-update-check", request.Headers.UserAgent.ToString());
        Assert.Contains("application/vnd.github+json", request.Headers.Accept.ToString());
    }

    [Fact]
    public async Task With_betas_the_highest_version_in_the_list_is_taken()
    {
        const string list = """[{"tag_name":"v1.0.0-beta.9","prerelease":true},{"tag_name":"v1.0.0-beta.10","prerelease":true},{"tag_name":"v2.0.0","draft":true},{"tag_name":"nightly"}]""";
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, list));
        using var http = GitHubReleaseSource.CreateHttpClient(TimeSpan.FromSeconds(5), handler);

        var release = await new GitHubReleaseSource(http).GetLatestAsync(true, CancellationToken.None);

        Assert.Equal("v1.0.0-beta.10", release!.TagName);
        Assert.EndsWith("/releases?per_page=30", Assert.Single(handler.Requests).RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task No_releases_yet_is_not_an_error()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.NotFound, """{ "message": "Not Found" }"""));
        using var http = GitHubReleaseSource.CreateHttpClient(TimeSpan.FromSeconds(5), handler);

        Assert.Null(await new GitHubReleaseSource(http).GetLatestAsync(false, CancellationToken.None));
    }

    [Fact]
    public async Task Rate_limit_is_reported_as_an_http_error()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.Forbidden, """{ "message": "API rate limit exceeded" }"""));
        using var http = GitHubReleaseSource.CreateHttpClient(TimeSpan.FromSeconds(5), handler);

        await Assert.ThrowsAsync<HttpRequestException>(() => new GitHubReleaseSource(http).GetLatestAsync(false, CancellationToken.None));
    }

    internal static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }
}
