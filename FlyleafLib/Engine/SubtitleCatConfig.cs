namespace FlyleafLib;

/// <summary>
/// Online subtitle search settings for SubtitleCat (subtitlecat.com).
/// Only used by the <see cref="Plugins.SubtitleCat"/> plugin and the settings UI.
/// </summary>
public class SubtitleCatConfig : NotifyPropertyChanged
{
    /// <summary>Master switch for the SubtitleCat online source.</summary>
    public bool Enabled { get; set => Set(ref field, value); } = true;

    /// <summary>Per-request timeout in seconds (search page / detail page).</summary>
    public int SearchTimeoutSeconds { get; set => Set(ref field, value); } = 8;

    /// <summary>Subtitle file download timeout in seconds.</summary>
    public int DownloadTimeoutSeconds { get; set => Set(ref field, value); } = 20;

    /// <summary>How many search results may be inspected (detail page fetched).</summary>
    public int MaxCandidates { get; set => Set(ref field, value); } = 3;

    /// <summary>How many Chinese alternatives may be queued under External (best first).</summary>
    public int MaxAlternatives { get; set => Set(ref field, value); } = 4;

    /// <summary>Append the literal keyword "简体中文" to the query (matches the site's language-oriented search).</summary>
    public bool AppendLanguageKeyword { get; set => Set(ref field, value); } = false;

    /// <summary>Positive cache lifetime in minutes; negative (not found) cache is fixed at 10 minutes.</summary>
    public int CacheMinutes { get; set => Set(ref field, value); } = 360;

    /// <summary>Overall budget for one automatic search (search + detail pages).</summary>
    public int OverallBudgetSeconds { get; set => Set(ref field, value); } = 10;

    /// <summary>Convert a Traditional Chinese match to Simplified before loading.</summary>
    public bool PreferSimplified { get; set => Set(ref field, value); } = true;

    /// <summary>Repair non-standard SRT timelines (full-width colons, "->", ZWSP, 4-digit ms).</summary>
    public bool NormalizeTimeline { get; set => Set(ref field, value); } = true;

    /// <summary>Remove watermark / advertising lines from downloaded subtitles.</summary>
    public bool SanitizeWatermarks { get; set => Set(ref field, value); } = true;

    /// <summary>Skip the online search when the media already has an external subtitle file.</summary>
    public bool SkipWhenExternalSubtitleExists { get; set => Set(ref field, value); } = true;
}
