using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MapleOverlay.App.Updates;

/// <summary>What the update check needs to know about the newest published release.</summary>
internal sealed record ReleaseInfo(string TagName, string PageUrl, bool IsPrerelease, bool IsDraft);

/// <summary>Where the update check gets the latest release from. Faked in tests so they never hit the network.</summary>
internal interface IReleaseSource
{
    /// <summary>
    /// The latest release, or null if the repo has none; with <paramref name="includePrereleases"/>, the highest version
    /// among the newest releases, betas too. Throws on network or HTTP errors.
    /// </summary>
    Task<ReleaseInfo?> GetLatestAsync(bool includePrereleases, CancellationToken cancellationToken);
}

/// <summary>Reads the latest release from the GitHub REST API (unauthenticated; read-only).</summary>
internal sealed class GitHubReleaseSource(HttpClient http) : IReleaseSource
{
    /// <summary>The public repo releases are published to. The only place the owner/name is written in code.</summary>
    public const string Repository = "Jjychu/maplestory-utility-overlay";

    /// <summary>The releases page, used when a release's own page URL can't be trusted.</summary>
    public const string ReleasesPageUrl = "https://github.com/" + Repository + "/releases";

    // "latest" never returns drafts or prereleases, so betas are looked for in the list of releases.
    private static readonly Uri ListUri = new("https://api.github.com/repos/" + Repository + "/releases?per_page=30");

    private static readonly Uri LatestUri = new("https://api.github.com/repos/" + Repository + "/releases/latest");

    /// <summary>An <see cref="HttpClient"/> set up for the GitHub API (generic user agent, short timeout).</summary>
    public static HttpClient CreateHttpClient(TimeSpan timeout, HttpMessageHandler? handler = null)
    {
        var http = handler is null ? new HttpClient() : new HttpClient(handler);
        http.Timeout = timeout;
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MapleOverlay-update-check", "1"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return http;
    }

    public async Task<ReleaseInfo?> GetLatestAsync(bool includePrereleases, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(includePrereleases ? ListUri : LatestUri, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null; // no releases yet
        }
        response.EnsureSuccessStatusCode(); // e.g. 403 when rate-limited
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return includePrereleases ? Newest(json) : Parse(json);
    }

    /// <summary>The highest version in a list of releases; drafts and tags that aren't versions are passed over.</summary>
    public static ReleaseInfo? Newest(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The response isn't a list of GitHub releases.");
        }
        ReleaseInfo? newest = null;
        ReleaseVersion? highest = null;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var release = Parse(item.GetRawText());
            if (!release.IsDraft && ReleaseVersion.TryParse(release.TagName, out var version) && (highest is null || version > highest))
            {
                (newest, highest) = (release, version);
            }
        }
        return newest;
    }

    /// <summary>Parses one release object from the GitHub API. Throws <see cref="JsonException"/> if it isn't one.</summary>
    public static ReleaseInfo Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("The response isn't a GitHub release (no tag_name).");
        }

        var tagName = tag.GetString()!;
        var url = root.TryGetProperty("html_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
        return new ReleaseInfo(
            tagName,
            SafePageUrl(url, tagName),
            Flag(root, "prerelease"),
            Flag(root, "draft"));
    }

    /// <summary>
    /// Only ever open a page of this repo's releases in the browser; anything else in the response is
    /// replaced with the tag's page.
    /// </summary>
    internal static string SafePageUrl(string? url, string tagName)
    {
        if (url is not null
            && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.IsDefaultPort
            && string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.StartsWith("/" + Repository + "/releases/", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(uri.UserInfo))
        {
            return uri.AbsoluteUri;
        }
        return ReleasesPageUrl + "/tag/" + Uri.EscapeDataString(tagName);
    }

    private static bool Flag(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
