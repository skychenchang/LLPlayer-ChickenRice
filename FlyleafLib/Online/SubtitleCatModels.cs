namespace FlyleafLib.Online;

/// <summary>One row of the SubtitleCat search result table (links to a detail page).</summary>
public sealed record SubtitleCatCandidate(
    string Title,
    string DetailUrl,
    string SizeText,
    long SizeBytes,
    int Downloads,
    int LanguageCount);

/// <summary>One downloadable subtitle file listed on a detail page, tagged with its language.</summary>
public sealed record SubtitleCatVariant(
    string FileUrl,
    string FileName,
    string LanguageTag);

/// <summary>Canonical SubtitleCat URLs. Single source for every entry point.</summary>
public static class SubtitleCatUrls
{
    public const string BaseUrl = "https://www.subtitlecat.com";

    /// <summary>Site home page, used as the fixed manual entry.</summary>
    public const string HomePage = "https://www.subtitlecat.com/";

    /// <summary>Search entry for a media title; falls back to the home page when no title is available.</summary>
    public static string Search(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return HomePage;

        return $"{BaseUrl}/index.php?search={System.Uri.EscapeDataString(title.Trim())}";
    }
}
