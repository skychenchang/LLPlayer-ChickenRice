using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;

namespace FlyleafLib.Online;

/// <summary>
/// HTTP access to SubtitleCat. Synchronous by design: it is called from the
/// player's background open thread, never from the UI thread.
/// No API exists, so all parsing lives in <see cref="SubtitleCatParser"/>.
/// </summary>
public sealed class SubtitleCatClient
{
    public static SubtitleCatClient Shared { get; } = new();

    // The site sits behind Cloudflare and starts timing out after a few rapid
    // requests. Keep one request in flight, space them out, and back off globally
    // after repeated failures so playback is never delayed by a blocked source.
    private const int MinIntervalMs = 2000;
    private const int FailureThreshold = 2;
    private static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);

    private static readonly object Gate = new();
    private static DateTimeOffset _lastRequestAt = DateTimeOffset.MinValue;
    private static DateTimeOffset _cooldownUntil = DateTimeOffset.MinValue;
    private static int _consecutiveFailures;

    public static bool IsCoolingDown
    {
        get { lock (Gate) return DateTimeOffset.UtcNow < _cooldownUntil; }
    }

    /// <summary>Clears the failure cooldown (used by the manual "retry" command).</summary>
    public static void ResetCooldown()
    {
        lock (Gate)
        {
            _cooldownUntil = DateTimeOffset.MinValue;
            _consecutiveFailures = 0;
        }
    }

    private readonly HttpClient _http;

    private SubtitleCatClient()
    {
        HttpClientHandler handler = new()
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseCookies = true,
            CookieContainer = new CookieContainer()
        };

        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36");
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8");
    }

    /// <summary>Search results; empty on timeout / HTTP error / markup change.</summary>
    public IReadOnlyList<SubtitleCatCandidate> Search(
        string query, TimeSpan timeout, CancellationToken outer, out bool timedOut)
    {
        timedOut = false;
        string html = Get(SubtitleCatUrls.Search(query), SubtitleCatUrls.BaseUrl, timeout, outer, out timedOut);
        return SubtitleCatParser.ParseSearch(html);
    }

    /// <summary>All downloadable variants of one candidate; empty on failure.</summary>
    public IReadOnlyList<SubtitleCatVariant> GetVariants(
        SubtitleCatCandidate candidate, TimeSpan timeout, CancellationToken outer, out bool timedOut)
    {
        timedOut = false;
        if (candidate is null || string.IsNullOrWhiteSpace(candidate.DetailUrl))
            return [];

        string html = Get(candidate.DetailUrl, SubtitleCatUrls.BaseUrl, timeout, outer, out timedOut);
        return SubtitleCatParser.ParseVariants(html);
    }

    /// <summary>Raw subtitle bytes. Throws on network / non-success status.</summary>
    public byte[] Download(string url, string referer, TimeSpan timeout, CancellationToken outer)
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        cts.CancelAfter(timeout);

        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Referrer = new Uri(referer);
        request.Headers.Accept.ParseAdd("*/*");

        using HttpResponseMessage response = _http.Send(request, cts.Token);
        response.EnsureSuccessStatusCode();

        return response.Content.ReadAsByteArrayAsync(cts.Token).GetAwaiter().GetResult();
    }

    private string Get(string url, string referer, TimeSpan timeout, CancellationToken outer, out bool timedOut)
    {
        timedOut = false;

        if (outer.IsCancellationRequested || IsCoolingDown)
            return null;

        WaitForTurn();

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        cts.CancelAfter(timeout);

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            request.Headers.Referrer = new Uri(referer);

            using HttpResponseMessage response = _http.Send(request, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                NoteFailure();
                return null;
            }

            string body = response.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
            NoteSuccess();
            return body;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested && !outer.IsCancellationRequested)
        {
            timedOut = true;
            NoteFailure();
            return null;
        }
        catch (Exception)
        {
            NoteFailure();
            return null;
        }
    }

    private static void WaitForTurn()
    {
        int waitMs;
        lock (Gate)
        {
            TimeSpan since = DateTimeOffset.UtcNow - _lastRequestAt;
            waitMs = since.TotalMilliseconds < MinIntervalMs
                ? MinIntervalMs - (int)since.TotalMilliseconds
                : 0;
            _lastRequestAt = DateTimeOffset.UtcNow.AddMilliseconds(waitMs);
        }

        if (waitMs > 0)
            Thread.Sleep(waitMs);
    }

    private static void NoteSuccess()
    {
        lock (Gate)
            _consecutiveFailures = 0;
    }

    private static void NoteFailure()
    {
        lock (Gate)
        {
            _consecutiveFailures++;
            if (_consecutiveFailures >= FailureThreshold)
            {
                _cooldownUntil = DateTimeOffset.UtcNow.Add(Cooldown);
                _consecutiveFailures = 0;
            }
        }
    }
}
