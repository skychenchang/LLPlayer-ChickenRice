using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace FlyleafLib.Online;

/// <summary>
/// HTML parsing for SubtitleCat. Kept dependency-free (regex based) because the
/// site provides no API; every failure path returns an empty list instead of
/// throwing so a markup change degrades to "no result" rather than an error.
/// </summary>
public static class SubtitleCatParser
{
    private static readonly Regex RowRegex = new(
        @"<tr[^>]*>(?<row>.*?)</tr>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex LinkRegex = new(
        @"<a[^>]*href=[""'](?<href>[^""']*subs/[^""']+?\.html)[""'][^>]*>(?<title>.*?)</a>",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex MetricRegex = new(
        @"sub-table__metric-value[""']?\s*>\s*(?<value>[^<]+?)\s*<",
        RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

    private static readonly Regex SrtLinkRegex = new(
        @"href=[""'](?<href>[^""']+?\.srt)[""']",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex HtmlTagRegex = new(
        @"<[^>]+>", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>Parses the search result table into candidate rows (deduplicated by detail URL).</summary>
    public static IReadOnlyList<SubtitleCatCandidate> ParseSearch(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return [];

        List<SubtitleCatCandidate> results = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        foreach (Match rowMatch in RowRegex.Matches(html))
        {
            string row = rowMatch.Groups["row"].Value;
            Match link = LinkRegex.Match(row);
            if (!link.Success)
                continue;

            string detailUrl = NormalizeUrl(link.Groups["href"].Value);
            if (detailUrl.Length == 0 || !seen.Add(detailUrl))
                continue;

            string title = WebUtility.HtmlDecode(HtmlTagRegex.Replace(link.Groups["title"].Value, " ")).Trim();
            if (title.Length == 0)
                continue;

            MatchCollection metrics = MetricRegex.Matches(row);
            string sizeText = metrics.Count > 0 ? metrics[0].Groups["value"].Value.Trim() : "";
            int downloads = metrics.Count > 1 ? ParseInt(metrics[1].Groups["value"].Value) : 0;
            int languageCount = metrics.Count > 2 ? ParseInt(metrics[2].Groups["value"].Value) : 0;

            results.Add(new SubtitleCatCandidate(
                title, detailUrl, sizeText, ParseSize(sizeText), downloads, languageCount));
        }

        return results;
    }

    /// <summary>Parses a detail page into downloadable .srt variants (deduplicated by URL).</summary>
    public static IReadOnlyList<SubtitleCatVariant> ParseVariants(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return [];

        List<SubtitleCatVariant> variants = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in SrtLinkRegex.Matches(html))
        {
            string url = NormalizeUrl(match.Groups["href"].Value);
            if (url.Length == 0 || !seen.Add(url))
                continue;

            string fileName = Uri.UnescapeDataString(url[(url.LastIndexOf('/') + 1)..]);
            variants.Add(new SubtitleCatVariant(url, fileName, SubtitleLanguage.DetectTag(fileName)));
        }

        return variants;
    }

    /// <summary>Converts "1 KB" / "1.2 MB" / "500B" into bytes; 0 when unknown.</summary>
    public static long ParseSize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        string value = text.Trim().ToUpperInvariant().Replace(" ", "");
        long multiplier = 1;

        if (value.EndsWith("KB"))
        {
            multiplier = 1024;
            value = value[..^2];
        }
        else if (value.EndsWith("MB"))
        {
            multiplier = 1024 * 1024;
            value = value[..^2];
        }
        else if (value.EndsWith("GB"))
        {
            multiplier = 1024L * 1024 * 1024;
            value = value[..^2];
        }
        else if (value.EndsWith("B"))
        {
            value = value[..^1];
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? (long)(number * multiplier)
            : 0;
    }

    private static int ParseInt(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        string digits = text.Replace(",", "").Trim();
        return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
    }

    private static string NormalizeUrl(string href)
    {
        string value = WebUtility.HtmlDecode(href).Trim();
        if (value.Length == 0)
            return "";

        if (value.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return value;

        return value.StartsWith('/')
            ? SubtitleCatUrls.BaseUrl + value
            : $"{SubtitleCatUrls.BaseUrl}/{value}";
    }
}
