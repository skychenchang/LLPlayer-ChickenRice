namespace LLPlayer.Services;

/// <summary>Uniform row model for the subtitle downloader, independent of the source.</summary>
public sealed class SubtitleSearchResult
{
    public string LanguageName { get; init; } = "";
    public string SubFileName { get; init; } = "";
    public string SubFormat { get; init; } = "";
    public string SubLastTS { get; init; } = "";
    public string MovieYear { get; init; } = "";
    public int SubDownloadsCnt { get; init; }
    public double SubRating { get; init; }
    public string SubLanguageID { get; init; } = "";
    public string ISO639 { get; init; } = "";
    public string Source { get; init; } = "";

    /// <summary>Provider-specific record (OpenSubtitles response / SubtitleCat variant).</summary>
    public object? Payload { get; init; }
}

public interface ISubtitleSearchProvider
{
    string Name { get; }

    Task<IReadOnlyList<SubtitleSearchResult>> SearchAsync(string query, CancellationToken cancellationToken);

    Task<(byte[] Data, string FileName, string Iso639)> DownloadAsync(
        SubtitleSearchResult result, CancellationToken cancellationToken);
}
