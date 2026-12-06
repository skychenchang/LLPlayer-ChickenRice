using System.IO;
using System.Text;
using FlyleafLib.Online;

namespace LLPlayer.Services;

/// <summary>Adapter that keeps the existing OpenSubtitles behaviour behind the common provider shape.</summary>
public sealed class OpenSubtitlesSearchProvider : ISubtitleSearchProvider
{
    private readonly OpenSubtitlesProvider _provider;

    public OpenSubtitlesSearchProvider(OpenSubtitlesProvider provider) => _provider = provider;

    public string Name => "OpenSubtitles";

    public async Task<IReadOnlyList<SubtitleSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken)
    {
        IList<SearchResponse> results = await _provider.Search(query);

        return results.Select(r => new SubtitleSearchResult
        {
            LanguageName = r.LanguageName,
            SubFileName = r.SubFileName,
            SubFormat = r.SubFormat,
            SubLastTS = r.SubLastTS,
            MovieYear = r.MovieYear,
            SubDownloadsCnt = r.SubDownloadsCnt,
            SubRating = r.SubRating,
            SubLanguageID = r.SubLanguageID,
            ISO639 = r.ISO639,
            Source = Name,
            Payload = r
        }).ToList();
    }

    public async Task<(byte[] Data, string FileName, string Iso639)> DownloadAsync(
        SubtitleSearchResult result, CancellationToken cancellationToken)
    {
        if (result.Payload is not SearchResponse response)
            throw new InvalidOperationException("Invalid OpenSubtitles result payload");

        (byte[] data, _) = await _provider.Download(response);
        return (data, result.SubFileName, result.ISO639);
    }
}

/// <summary>SubtitleCat search/download adapter for the manual subtitle dialog.</summary>
public sealed class SubtitleCatSearchProvider : ISubtitleSearchProvider
{
    private const int MaxCandidates = 3;
    private const int MaxRows = 20;

    public string Name => "SubtitleCat";

    public Task<IReadOnlyList<SubtitleSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            IReadOnlyList<SubtitleCatCandidate> candidates = SubtitleCatClient.Shared.Search(
                query, TimeSpan.FromSeconds(15), cancellationToken, out bool timedOut);

            if (timedOut)
                throw new TimeoutException("SubtitleCat did not respond in time");

            List<SubtitleSearchResult> rows = [];

            foreach (SubtitleCatCandidate candidate in candidates.Take(MaxCandidates))
            {
                IReadOnlyList<SubtitleCatVariant> variants = SubtitleCatClient.Shared.GetVariants(
                    candidate, TimeSpan.FromSeconds(15), cancellationToken, out _);

                foreach (SubtitleCatVariant variant in variants.Where(v => SubtitleLanguage.IsChinese(v.LanguageTag)))
                {
                    rows.Add(new SubtitleSearchResult
                    {
                        LanguageName = LanguageLabel(variant.LanguageTag),
                        SubFileName = variant.FileName,
                        SubFormat = "SRT",
                        SubLastTS = "-",
                        MovieYear = "-",
                        SubDownloadsCnt = candidate.Downloads,
                        SubRating = 0,
                        SubLanguageID = SubtitleLanguage.Rank(variant.LanguageTag) == 1 ? "cht" : "chs",
                        ISO639 = variant.LanguageTag.ToLowerInvariant(),
                        Source = Name,
                        Payload = variant
                    });

                    if (rows.Count >= MaxRows)
                        return rows;
                }
            }

            return (IReadOnlyList<SubtitleSearchResult>)rows;
        }, cancellationToken);
    }

    public Task<(byte[] Data, string FileName, string Iso639)> DownloadAsync(
        SubtitleSearchResult result, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            if (result.Payload is not SubtitleCatVariant variant)
                throw new InvalidOperationException("Invalid SubtitleCat result payload");

            byte[] raw = SubtitleCatClient.Shared.Download(
                variant.FileUrl, SubtitleCatUrls.BaseUrl, TimeSpan.FromSeconds(20), cancellationToken);

            string text = SubtitleTextPipeline.Decode(raw);
            if (!SubtitleTextPipeline.LooksLikeSubtitle(text))
                throw new InvalidOperationException("Downloaded content is not a subtitle");

            text = SubtitleTextPipeline.NormalizeTimeline(text);
            text = SubtitleTextPipeline.Sanitize(text);

            string fileName = result.SubFileName;
            if (SubtitleLanguage.Rank(variant.LanguageTag) == 1)
            {
                text = SubtitleTextPipeline.ToSimplified(text);
                fileName = Path.ChangeExtension(fileName, ".srt");
            }

            if (SubtitleTextPipeline.LooksLikeAss(text))
                fileName = Path.ChangeExtension(fileName, ".ass");

            return (Encoding.UTF8.GetBytes(text), fileName, result.ISO639);
        }, cancellationToken);
    }

    private static string LanguageLabel(string tag) => tag switch
    {
        "zh-CN" => "Chinese (Simplified)",
        "zh-TW" => "Chinese (Traditional)",
        "zh" => "Chinese",
        "en" => "English",
        _ => tag
    };
}
