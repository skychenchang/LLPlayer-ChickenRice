using System.IO;
using System.Text.RegularExpressions;

namespace FlyleafLib.Online;

/// <summary>
/// Builds search queries from a media title. Keeps year / season-episode markers,
/// drops release-group, resolution, codec and audio tags (the common reasons a
/// literal filename search returns nothing useful on subtitle sites).
/// </summary>
public static class SubtitleQueryBuilder
{
    private static readonly Regex BracketContent = new(
        @"\[[^\]]*\]|【[^】]*】", RegexOptions.Compiled);

    private static readonly Regex TechnicalParens = new(
        @"\(\s*(?:\d{3,4}p|4k|8k|uhd|hdr10\+?|blu-?ray|web-?dl|webrip|hdtv|dvdrip|bdrip|x26[45]|h\.?26[45]|hevc|av1|aac|ac3|eac3|flac|dts(?:-hd)?|10bit|8bit|dual|multi|chs|cht|简|繁)[^)]*\)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex TechnicalTokens = new(
        @"(?<![A-Za-z0-9])(?:\d{3,4}p|4k|8k|uhd|hdr10\+?|blu-?ray|web-?dl|webrip|hdtv|dvdrip|bdrip|x26[45]|hevc|av1|aac|ac3|eac3|flac|dts(?:-hd)?|10bit|8bit|dual|multi)(?![A-Za-z0-9])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex GroupSuffix = new(
        @"\s*-\s*(?<group>[A-Za-z][A-Za-z0-9_.]{1,20})$", RegexOptions.Compiled);

    private static readonly Regex MultiSpace = new(@"\s{2,}", RegexOptions.Compiled);

    /// <summary>
    /// Returns up to two queries: the cleaned title first, then the raw file stem
    /// when cleaning changed it (a safety net for titles that cleaning damages).
    /// </summary>
    public static IReadOnlyList<string> Build(string rawTitle)
    {
        if (string.IsNullOrWhiteSpace(rawTitle))
            return [];

        string stem = Path.GetFileNameWithoutExtension(rawTitle.Trim());
        if (string.IsNullOrWhiteSpace(stem))
            return [];

        string cleaned = Clean(stem);

        List<string> queries = [];
        if (!string.IsNullOrWhiteSpace(cleaned))
            queries.Add(cleaned);
        if (!string.Equals(cleaned, stem, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(stem))
            queries.Add(stem);

        return queries;
    }

    /// <summary>Cleans a single title: no brackets, no tech tags, no trailing release group.</summary>
    public static string Clean(string title)
    {
        string value = BracketContent.Replace(title, " ");
        value = TechnicalParens.Replace(value, " ");
        value = TechnicalTokens.Replace(value, " ");

        // Only strip a trailing "-GROUP" when it is not part of an episode marker.
        Match group = GroupSuffix.Match(value);
        if (group.Success && !Regex.IsMatch(group.Groups["group"].Value, @"^(?i)s\d{1,2}e\d{1,3}$"))
            value = value[..group.Index];

        value = value.Replace('_', ' ').Replace('.', ' ');
        value = MultiSpace.Replace(value, " ").Trim(' ', '-', '–', '—');
        return value;
    }
}
