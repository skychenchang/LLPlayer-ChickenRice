using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LLPlayer.Services;

/// <summary>
/// Canonical release URLs. Single source of truth for every update-related link.
/// </summary>
public static class UpdateUrls
{
    public const string ReleasesPage = "https://github.com/skychenchang/LLPlayer-ChickenRice/releases";

    /// <summary>Plain web redirect to the newest release tag; not subject to the API rate limit.</summary>
    public const string LatestReleasePage = ReleasesPage + "/latest";

    public const string LatestReleaseApi =
        "https://api.github.com/repos/skychenchang/LLPlayer-ChickenRice/releases/latest";
}

public enum UpdateCheckKind
{
    UpdateAvailable,
    UpToDate,
    NoPublishedRelease,
    RateLimited,
    NetworkError,
    Failed
}

/// <param name="LatestVersion">Normalized version, e.g. "0.3.10"; null when unavailable.</param>
/// <param name="RawTag">Original tag_name, e.g. "v0.3.10"; null when unavailable.</param>
/// <param name="ReleaseUrl">Always the releases page (a stable entry point).</param>
/// <param name="RetryAfterMinutes">Suggested wait when GitHub is rate limiting; 0 when unknown.</param>
public sealed record UpdateCheckResult(
    UpdateCheckKind Kind,
    string? LatestVersion,
    string? RawTag,
    string? ReleaseUrl,
    int RetryAfterMinutes = 0);

/// <summary>
/// Compares the running version with the latest published GitHub release.
/// Primary path is the web redirect (<c>/releases/latest</c>), which does not consume
/// the unauthenticated 60-requests-per-hour API quota; the API is only a fallback.
/// Does not touch any player state; safe to call from a background request.
/// </summary>
public static class UpdateChecker
{
    private static readonly Regex VersionInTag = new(@"\d+(?:\.\d+){1,3}", RegexOptions.Compiled);
    private static readonly Regex TagInLocation = new(@"/releases/tag/(?<tag>[^/?#]+)", RegexOptions.Compiled);

    /// <summary>
    /// <paramref name="handler"/> / <paramref name="currentVersion"/> exist for
    /// tests; production passes only the token and reads <see cref="App.Version"/>.
    /// </summary>
    public static async Task<UpdateCheckResult> CheckAsync(
        CancellationToken token,
        HttpMessageHandler? handler = null,
        string? currentVersion = null)
    {
        try
        {
            using HttpClient client = CreateClient(handler);

            UpdateCheckResult? fromRedirect = await TryRedirectAsync(client, currentVersion, token);
            if (fromRedirect is not null)
                return fromRedirect;

            return await QueryApiAsync(client, currentVersion, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A user/app-initiated cancellation is not a failed check.
            throw;
        }
        catch (TaskCanceledException)
        {
            // HttpClient timeout.
            return new(UpdateCheckKind.NetworkError, null, null, UpdateUrls.ReleasesPage);
        }
        catch (HttpRequestException)
        {
            return new(UpdateCheckKind.NetworkError, null, null, UpdateUrls.ReleasesPage);
        }
        catch (Exception)
        {
            // Malformed JSON / unexpected payload.
            return new(UpdateCheckKind.Failed, null, null, UpdateUrls.ReleasesPage);
        }
    }

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        HttpClient client = handler is null
            ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            : new HttpClient(handler, disposeHandler: false);

        client.Timeout = TimeSpan.FromSeconds(20);
        // GitHub rejects requests without a User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"LLPlayer/{App.Version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>
    /// Reads the tag from the <c>/releases/latest</c> redirect (no API quota).
    /// Returns null when the response is not a usable redirect, so the API fallback runs.
    /// </summary>
    private static async Task<UpdateCheckResult?> TryRedirectAsync(
        HttpClient client, string? currentVersion, CancellationToken token)
    {
        using HttpResponseMessage response = await client.GetAsync(
            UpdateUrls.LatestReleasePage,
            HttpCompletionOption.ResponseHeadersRead,
            token);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return new(UpdateCheckKind.NoPublishedRelease, null, null, UpdateUrls.ReleasesPage);

        if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found
            or HttpStatusCode.RedirectMethod or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect))
        {
            return null;
        }

        Uri? location = response.Headers.Location;
        if (location is null)
            return null;

        Match match = TagInLocation.Match(location.OriginalString);
        if (!match.Success)
            return null;

        string tag = Uri.UnescapeDataString(match.Groups["tag"].Value);
        return CompareVersion(tag, currentVersion);
    }

    private static async Task<UpdateCheckResult> QueryApiAsync(
        HttpClient client, string? currentVersion, CancellationToken token)
    {
        using HttpResponseMessage response = await client.GetAsync(
            UpdateUrls.LatestReleaseApi,
            HttpCompletionOption.ResponseHeadersRead,
            token);

        // A repository with no published release answers 404: this is a
        // distinct state, not a network/permission failure.
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new(UpdateCheckKind.NoPublishedRelease, null, null, UpdateUrls.ReleasesPage);

        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            return new(UpdateCheckKind.RateLimited, null, null, UpdateUrls.ReleasesPage,
                RetryAfterMinutes(response));

        // 5xx is a server-side failure; keep it distinct from the user's network.
        if ((int)response.StatusCode >= 500)
            return new(UpdateCheckKind.Failed, null, null, UpdateUrls.ReleasesPage);

        // Other non-success statuses -> generic failure.
        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content.ReadAsStreamAsync(token);
        using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: token);
        JsonElement root = doc.RootElement;

        bool draft = root.TryGetProperty("draft", out JsonElement draftElement) &&
                     draftElement.ValueKind == JsonValueKind.True;
        bool prerelease = root.TryGetProperty("prerelease", out JsonElement preElement) &&
                          preElement.ValueKind == JsonValueKind.True;
        string tag = root.TryGetProperty("tag_name", out JsonElement tagElement)
            ? tagElement.GetString() ?? string.Empty
            : string.Empty;

        // The endpoint already excludes drafts/pre-releases; keep the guard
        // so a malformed or unexpected payload cannot advertise one.
        if (draft || prerelease || string.IsNullOrWhiteSpace(tag))
            return new(UpdateCheckKind.NoPublishedRelease, null, null, UpdateUrls.ReleasesPage);

        return CompareVersion(tag, currentVersion);
    }

    private static UpdateCheckResult CompareVersion(string tag, string? currentVersion)
    {
        Match match = VersionInTag.Match(tag);
        Version? latest = match.Success && Version.TryParse(match.Value, out Version? parsedLatest)
            ? parsedLatest
            : null;
        Version? current = Version.TryParse(currentVersion ?? App.Version, out Version? parsedCurrent)
            ? parsedCurrent
            : null;

        if (latest is null || current is null)
            return new(UpdateCheckKind.Failed, null, tag, UpdateUrls.ReleasesPage);

        return latest > current
            ? new(UpdateCheckKind.UpdateAvailable, latest.ToString(), tag, UpdateUrls.ReleasesPage)
            : new(UpdateCheckKind.UpToDate, latest.ToString(), tag, UpdateUrls.ReleasesPage);
    }

    private static int RetryAfterMinutes(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Delta is TimeSpan delta)
            return (int)Math.Max(1, Math.Ceiling(delta.TotalMinutes));

        if (response.Headers.RetryAfter?.Date is DateTimeOffset date)
            return (int)Math.Max(1, Math.Ceiling((date - DateTimeOffset.UtcNow).TotalMinutes));

        if (response.Headers.TryGetValues("X-RateLimit-Reset", out IEnumerable<string>? values) &&
            long.TryParse(values.FirstOrDefault(), out long resetUnix))
        {
            TimeSpan wait = DateTimeOffset.FromUnixTimeSeconds(resetUnix) - DateTimeOffset.UtcNow;
            return (int)Math.Max(1, Math.Ceiling(wait.TotalMinutes));
        }

        return 0;
    }
}
