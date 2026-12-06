using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using FlyleafLib.MediaFramework.MediaPlaylist;
using FlyleafLib.MediaFramework.MediaStream;
using FlyleafLib.Online;

namespace FlyleafLib.Plugins;

/// <summary>
/// SubtitleCat (subtitlecat.com) online subtitle source.
/// Step 4 of the suggested-subtitles pipeline: search the media title, resolve a
/// Chinese variant, and hand a lightweight external stream to the player. The
/// actual download happens on demand in <see cref="DownloadSubtitles"/>.
/// Every failure is silent for playback and is surfaced only as a status line.
/// </summary>
public class SubtitleCat : PluginBase, ISearchOnlineSubtitles, IDownloadSubtitles
{
    public new int Priority { get; set; } = 1000;

    private const int NegativeCacheMinutes = 10;
    private const int MaxQueryAlternates = 2;

    private static readonly string[] SubtitleExtensions = [".srt", ".ass", ".ssa", ".vtt", ".sub", ".sup"];

    /// <summary>Variants that must be converted from Traditional to Simplified on download.</summary>
    private readonly ConcurrentDictionary<string, bool> _convertToSimplified = new(StringComparer.OrdinalIgnoreCase);

    public void SearchOnlineSubtitles()
    {
        try
        {
            SubtitleCatConfig config = Config.Subtitles.SubtitleCatConfig;
            if (config is null || !config.Enabled)
            {
                SubtitleCatEvents.Report(SubtitleCatState.Idle);
                return;
            }

            PlaylistItem item = Selected;
            if (item is null)
                return;

            string path = !string.IsNullOrWhiteSpace(item.DirectUrl) ? item.DirectUrl : Playlist.Url;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            if (!PrefersChinese())
                return;

            if (config.SkipWhenExternalSubtitleExists && HasExternalSubtitle(path))
            {
                SubtitleCatEvents.Report(SubtitleCatState.NotFound, "external subtitle exists");
                return;
            }

            if (SubtitleCatClient.IsCoolingDown)
            {
                SubtitleCatEvents.Report(SubtitleCatState.CoolingDown);
                return;
            }

            string title = string.IsNullOrWhiteSpace(item.Title)
                ? Path.GetFileNameWithoutExtension(path)
                : item.Title;

            IReadOnlyList<string> queries = SubtitleQueryBuilder.Build(title);
            if (queries.Count == 0)
                return;

            TimeSpan requestTimeout = TimeSpan.FromSeconds(Math.Clamp(config.SearchTimeoutSeconds, 3, 30));
            TimeSpan budget = TimeSpan.FromSeconds(Math.Clamp(config.OverallBudgetSeconds, 3, 60));
            int maxCandidates = Math.Clamp(config.MaxCandidates, 1, 6);
            int maxAlternatives = Math.Clamp(config.MaxAlternatives, 1, 8);

            SubtitleCatEvents.Report(SubtitleCatState.Searching);

            using CancellationTokenSource budgetCts = new(budget);

            int added = 0;
            bool sawTimeout = false;
            string firstTitle = "";
            HashSet<string> queued = new(StringComparer.OrdinalIgnoreCase);

            foreach (string query in queries.Take(MaxQueryAlternates))
            {
                if (budgetCts.IsCancellationRequested)
                    break;

                string effectiveQuery = config.AppendLanguageKeyword ? $"{query} 简体中文" : query;
                IReadOnlyList<SubtitleCatCandidate> candidates =
                    GetCandidates(effectiveQuery, config, requestTimeout, budgetCts.Token, out bool searchTimedOut);

                if (searchTimedOut)
                    sawTimeout = true;

                if (candidates.Count == 0)
                    continue;

                foreach (SubtitleCatCandidate candidate in RankCandidates(candidates, query).Take(maxCandidates))
                {
                    if (added >= maxAlternatives || budgetCts.IsCancellationRequested)
                        break;

                    IReadOnlyList<SubtitleCatVariant> variants =
                        SubtitleCatClient.Shared.GetVariants(candidate, requestTimeout, budgetCts.Token, out bool variantsTimedOut);

                    if (variantsTimedOut)
                        sawTimeout = true;

                    List<SubtitleCatVariant> chinese = variants
                        .Where(v => SubtitleLanguage.IsChinese(v.LanguageTag))
                        .OrderByDescending(v => SubtitleLanguage.Rank(v.LanguageTag))
                        .ThenByDescending(v => v.FileName.Length)
                        .ToList();

                    if (chinese.Count == 0)
                        continue;

                    // When a Simplified variant exists for this release, keep the
                    // Traditional one as a real alternative instead of converting it.
                    bool hasSimplified = chinese.Any(v => SubtitleLanguage.Rank(v.LanguageTag) == 3);

                    foreach (SubtitleCatVariant variant in chinese)
                    {
                        if (added >= maxAlternatives)
                            break;

                        if (!queued.Add(variant.FileUrl) || HasQueuedStream(variant.FileUrl))
                            continue;

                        bool convert = config.PreferSimplified
                                       && !hasSimplified
                                       && SubtitleLanguage.Rank(variant.LanguageTag) == 1;

                        if (convert)
                            _convertToSimplified[variant.FileUrl] = true;

                        AddExternalStream(new ExternalSubtitlesStream
                        {
                            Url = variant.FileUrl,
                            Title = string.IsNullOrWhiteSpace(candidate.SizeText)
                                ? candidate.Title
                                : $"{candidate.Title} · {candidate.SizeText}",
                            Downloaded = false,
                            ManualDownloaded = false,
                            Automatic = false,
                            IsBitmap = false,
                            Language = convert ? Language.Get("zh-CN") : SubtitleLanguage.ToLanguage(variant.LanguageTag),
                            LanguageDetected = true
                        });

                        added++;
                        if (firstTitle.Length == 0)
                            firstTitle = candidate.Title;
                    }
                }
            }

            if (added > 0)
            {
                string detail = $"{firstTitle} (+{added - 1})";
                Log?.Info($"[SubtitleCat] queued {added} alternative(s), best '{firstTitle}'");
                SubtitleCatEvents.Report(SubtitleCatState.Loaded, detail);
            }
            else if (sawTimeout || budgetCts.IsCancellationRequested)
                SubtitleCatEvents.Report(SubtitleCatState.Timeout);
            else
                SubtitleCatEvents.Report(SubtitleCatState.NotFound);
        }
        catch (Exception e)
        {
            Log?.Warn($"[SubtitleCat] search failed ({e.Message})");
            SubtitleCatEvents.Report(SubtitleCatState.NotFound, e.Message);
        }
    }

    public bool DownloadSubtitles(ExternalSubtitlesStream extStream)
    {
        if (extStream is null || string.IsNullOrWhiteSpace(extStream.Url))
            return false;

        if (!extStream.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return false;

        // Consume the flag only after a successful download: a failed attempt must
        // leave it in place so the retry still converts Traditional to Simplified.
        bool convert = _convertToSimplified.ContainsKey(extStream.Url);

        try
        {
            SubtitleCatConfig config = Config.Subtitles.SubtitleCatConfig;
            TimeSpan timeout = TimeSpan.FromSeconds(Math.Clamp(config?.DownloadTimeoutSeconds ?? 20, 5, 120));

            byte[] data = SubtitleCatClient.Shared.Download(
                extStream.Url, SubtitleCatUrls.BaseUrl, timeout, CancellationToken.None);

            string raw = SubtitleTextPipeline.Decode(data);
            if (!SubtitleTextPipeline.LooksLikeSubtitle(raw))
            {
                Log?.Warn("[SubtitleCat] downloaded content is not a subtitle");
                return false;
            }

            string text = raw;
            if (config is null || config.NormalizeTimeline)
                text = SubtitleTextPipeline.NormalizeTimeline(text);
            if (config is null || config.SanitizeWatermarks)
                text = SubtitleTextPipeline.Sanitize(text);
            if (convert)
                text = SubtitleTextPipeline.ToSimplified(text);

            string extension = SubtitleTextPipeline.LooksLikeAss(text) ? ".ass" : ".srt";
            string directory = Path.Combine(Path.GetTempPath(), "LLPlayer", "Subs", "SubtitleCat");
            Directory.CreateDirectory(directory);

            string target = Path.Combine(directory, Hash(extStream.Url) + extension);
            File.WriteAllText(target, text, new UTF8Encoding(false));

            _convertToSimplified.TryRemove(extStream.Url, out _);
            extStream.Url = target;
            extStream.Downloaded = true;
            extStream.IsBitmap = false;
            return true;
        }
        catch (Exception e)
        {
            Log?.Warn($"[SubtitleCat] download failed ({e.Message})");
            return false;
        }
    }

    private IReadOnlyList<SubtitleCatCandidate> GetCandidates(
        string query, SubtitleCatConfig config, TimeSpan timeout, CancellationToken token, out bool timedOut)
    {
        timedOut = false;

        if (SubtitleCatCache.Shared.TryGet(query, out IReadOnlyList<SubtitleCatCandidate> cached, out bool negative))
            return negative ? [] : cached;

        IReadOnlyList<SubtitleCatCandidate> found = SubtitleCatClient.Shared.Search(query, timeout, token, out timedOut);
        if (timedOut)
            return [];

        if (found.Count == 0)
        {
            SubtitleCatCache.Shared.PutNegative(query, TimeSpan.FromMinutes(NegativeCacheMinutes));
            return [];
        }

        SubtitleCatCache.Shared.Put(
            query, found, TimeSpan.FromMinutes(Math.Clamp(config.CacheMinutes, 1, 24 * 60)));
        return found;
    }

    /// <summary>Downloads first (a popular result is usually better synced), then size.</summary>
    private static IEnumerable<SubtitleCatCandidate> RankCandidates(
        IEnumerable<SubtitleCatCandidate> candidates, string query)
    {
        string wanted = Normalize(query);
        if (wanted.Length < 2)
            return [];

        return candidates
            .Where(c => IsRelevant(c.Title, wanted))
            .OrderByDescending(c => c.Downloads)
            .ThenByDescending(c => c.SizeBytes);
    }

    private static bool IsRelevant(string title, string wanted)
    {
        string normalized = Normalize(title);
        if (normalized.Length < 2)
            return false;

        return normalized.Contains(wanted, StringComparison.Ordinal) ||
               (normalized.Length >= 3 && wanted.Contains(normalized, StringComparison.Ordinal));
    }

    private static string Normalize(string value)
        => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private bool PrefersChinese()
    {
        List<Language> languages = Config.Subtitles.Languages;
        if (languages is null || languages.Count == 0)
            return true;

        return languages.Any(l => string.Equals(l?.ISO6391, "zh", StringComparison.OrdinalIgnoreCase));
    }

    private bool HasQueuedStream(string url)
    {
        ObservableCollection<ExternalSubtitlesStream> streams = Selected?.ExternalSubtitlesStreamsAll;
        return streams is not null && streams.Any(x => string.Equals(x?.Url, url, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>True when the media directory already holds a subtitle for this video stem.</summary>
    private static bool HasExternalSubtitle(string mediaPath)
    {
        try
        {
            string directory = Path.GetDirectoryName(mediaPath);
            string stem = Path.GetFileNameWithoutExtension(mediaPath);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return false;

            foreach (string file in Directory.EnumerateFiles(directory))
            {
                string extension = Path.GetExtension(file);
                if (!SubtitleExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                    continue;

                string name = Path.GetFileNameWithoutExtension(file);
                if (name.Equals(stem, StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch
        {
            // Directory access problems must not block the search.
        }

        return false;
    }

    private static string Hash(string value)
    {
        byte[] bytes = SHA1.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
