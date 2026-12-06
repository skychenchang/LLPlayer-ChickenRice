using System.Text.Json;
using AwesomeAssertions;
using FlyleafLib.Online;
using FlyleafLib.Plugins;

namespace FlyleafLib;

/// <summary>
/// Offline tests for the SubtitleCat source: query cleaning, HTML parsing,
/// language tagging and the shared cache. No network access is performed.
/// </summary>
public class SubtitleCatTests
{
    private const string SearchHtml = """
        <table class="table sub-table"><tbody>
        <tr>
        <td><a href="subs/1436/TEST%20TEST%20TEST.html">TEST TEST TEST</a> (translated from Spanish)</td>
        <td class="sub-table__stars">&nbsp;</td>
        <td class="sub-table__metric"><span class="sub-table__metric-label">Size</span><span class="sub-table__metric-value">1 KB</span></td>
        <td class="sub-table__metric"><span class="sub-table__metric-label">Downloads</span><span class="sub-table__metric-value">3</span></td>
        <td class="sub-table__metric"><span class="sub-table__metric-label">Languages</span><span class="sub-table__metric-value">3</span></td>
        </tr>
        <tr>
        <td><a href="/subs/1814/Test%20%282026%29.html">Test (2026)</a></td>
        <td class="sub-table__stars">&nbsp;</td>
        <td class="sub-table__metric"><span class="sub-table__metric-value">2.5 MB</span></td>
        <td class="sub-table__metric"><span class="sub-table__metric-value">1,204</span></td>
        <td class="sub-table__metric"><span class="sub-table__metric-value">7</span></td>
        </tr>
        </tbody></table>
        """;

    private const string DetailHtml = """
        <div class="downloads">
        <a href="/subs/1603/TEST TEST TEST-zh-CN.srt">Download</a>
        <a href="/subs/1436/TEST TEST TEST-en.srt">Download</a>
        <a href="/subs/1603/TEST TEST TEST-zh-TW.srt">Download</a>
        </div>
        """;

    [Fact]
    public void QueryBuilder_RemovesReleaseTags_AndKeepsEpisodeMarkers()
    {
        SubtitleQueryBuilder.Build("[SubsPlease] Frieren - 01 (1080p) [ABCD1234].mkv")[0]
            .Should().Be("Frieren - 01");

        SubtitleQueryBuilder.Build("Show.S01E02.1080p.WEB-DL.x265-GROUP.mkv")[0]
            .Should().Be("Show S01E02");

        SubtitleQueryBuilder.Build("Movie.2024.2160p.BluRay.x265-TEAM.mkv")[0]
            .Should().Be("Movie 2024");
    }

    [Fact]
    public void QueryBuilder_KeepsPlainTitles_AndAddsRawAlternate()
    {
        IReadOnlyList<string> queries = SubtitleQueryBuilder.Build("进击的巨人 第四季 第01集.mp4");
        queries.Should().HaveCount(1);
        queries[0].Should().Be("进击的巨人 第四季 第01集");

        // Cleaning changed the title, so the raw stem is offered as a fallback query.
        SubtitleQueryBuilder.Build("[Group] Title - 02 [x].mkv").Should().HaveCount(2);
    }

    [Fact]
    public void QueryBuilder_EmptyInput_ReturnsNothing()
    {
        SubtitleQueryBuilder.Build("").Should().BeEmpty();
        SubtitleQueryBuilder.Build(null).Should().BeEmpty();
        SubtitleQueryBuilder.Build(".mp4").Should().BeEmpty();
    }

    [Theory]
    [InlineData("TEST TEST TEST-zh-CN.srt", "zh-CN", 3)]
    [InlineData("movie.zh_hans.srt", "zh-CN", 3)]
    [InlineData("movie.chs.srt", "zh-CN", 3)]
    [InlineData("movie.zh-TW.srt", "zh-TW", 1)]
    [InlineData("movie.cht.srt", "zh-TW", 1)]
    [InlineData("movie.zh.srt", "zh", 2)]
    [InlineData("movie-en.srt", "en", 0)]
    [InlineData("movie.eng.srt", "en", 0)]
    [InlineData("movie.srt", "", 0)]
    public void Language_DetectsTagsAndRanks(string fileName, string expectedTag, int expectedRank)
    {
        SubtitleLanguage.DetectTag(fileName).Should().Be(expectedTag);
        SubtitleLanguage.Rank(expectedTag).Should().Be(expectedRank);
    }

    [Fact]
    public void Language_DoesNotTreatTraditionalAsSimplified()
    {
        SubtitleLanguage.IsChinese("zh-TW").Should().BeTrue();
        SubtitleLanguage.Rank("zh-TW").Should().BeLessThan(SubtitleLanguage.Rank("zh-CN"));

        // "Chinese (Traditional)" must not be mistaken for Simplified via a "chi" prefix.
        SubtitleLanguage.DetectTag("Chinese (Traditional)").Should().Be("");
    }

    [Fact]
    public void Parser_ReadsSearchRows()
    {
        IReadOnlyList<SubtitleCatCandidate> results = SubtitleCatParser.ParseSearch(SearchHtml);
        results.Should().HaveCount(2);

        results[0].Title.Should().Be("TEST TEST TEST");
        results[0].DetailUrl.Should().Be("https://www.subtitlecat.com/subs/1436/TEST%20TEST%20TEST.html");
        results[0].SizeBytes.Should().Be(1024);
        results[0].Downloads.Should().Be(3);
        results[0].LanguageCount.Should().Be(3);

        results[1].Title.Should().Be("Test (2026)");
        results[1].DetailUrl.Should().Be("https://www.subtitlecat.com/subs/1814/Test%20%282026%29.html");
        results[1].SizeBytes.Should().Be((long)(2.5 * 1024 * 1024));
        results[1].Downloads.Should().Be(1204);
    }

    [Fact]
    public void Parser_ReadsVariants_AndTagsLanguages()
    {
        IReadOnlyList<SubtitleCatVariant> variants = SubtitleCatParser.ParseVariants(DetailHtml);
        variants.Should().HaveCount(3);

        variants.Should().Contain(v => v.LanguageTag == "zh-CN");
        variants.Should().Contain(v => v.LanguageTag == "zh-TW");
        variants.Should().Contain(v => v.LanguageTag == "en");

        variants[0].FileUrl.Should().StartWith("https://www.subtitlecat.com/subs/");
        variants[0].FileName.Should().Be("TEST TEST TEST-zh-CN.srt");
    }

    [Fact]
    public void Parser_EmptyOrBrokenMarkup_ReturnsEmpty()
    {
        SubtitleCatParser.ParseSearch("").Should().BeEmpty();
        SubtitleCatParser.ParseSearch("<html><body>no results</body></html>").Should().BeEmpty();
        SubtitleCatParser.ParseVariants("<html><body>cloudflare</body></html>").Should().BeEmpty();
    }

    [Theory]
    [InlineData("1 KB", 1024)]
    [InlineData("1.2 MB", 1258291)]
    [InlineData("500B", 500)]
    [InlineData("", 0)]
    [InlineData("n/a", 0)]
    public void Parser_ParsesSizes(string text, long expected)
    {
        SubtitleCatParser.ParseSize(text).Should().Be(expected);
    }

    [Fact]
    public void Cache_HitsAndExpires()
    {
        SubtitleCatCache cache = new();
        SubtitleCatCandidate candidate = new("t", "u", "1 KB", 1024, 1, 1);

        cache.TryGet("query", out _, out _).Should().BeFalse();

        cache.Put("Query", [candidate], TimeSpan.FromMinutes(5));
        cache.TryGet("query", out IReadOnlyList<SubtitleCatCandidate> items, out bool negative).Should().BeTrue();
        items.Should().HaveCount(1);
        negative.Should().BeFalse();

        cache.PutNegative("missing", TimeSpan.FromMinutes(5));
        cache.TryGet("missing", out IReadOnlyList<SubtitleCatCandidate> negativeItems, out bool isNegative).Should().BeTrue();
        negativeItems.Should().BeEmpty();
        isNegative.Should().BeTrue();

        // Expired entries are dropped on read.
        cache.Put("expired", [candidate], TimeSpan.FromMilliseconds(1));
        Thread.Sleep(20);
        cache.TryGet("expired", out _, out _).Should().BeFalse();
    }

    [Fact]
    public void Cache_TrimsToCapacity()
    {
        SubtitleCatCache cache = new();
        SubtitleCatCandidate candidate = new("t", "u", "1 KB", 1024, 1, 1);

        // Fill past the 500-entry cap with staggered expirations, oldest first.
        for (int i = 0; i < 505; i++)
            cache.Put($"q{i}", [candidate], TimeSpan.FromMinutes(10 + i));

        // The earliest-expiring entries are evicted; the newest survive.
        cache.TryGet("q0", out _, out _).Should().BeFalse();
        cache.TryGet("q504", out _, out _).Should().BeTrue();
    }

    [Fact]
    public void Config_HasSafeDefaults_AndSurvivesJsonRoundTrip()
    {
        SubtitleCatConfig config = new();
        config.Enabled.Should().BeTrue();
        config.SearchTimeoutSeconds.Should().Be(8);
        config.MaxCandidates.Should().Be(3);
        config.MaxAlternatives.Should().Be(4);
        config.AppendLanguageKeyword.Should().BeFalse();

        config.MaxCandidates = 4;
        config.AppendLanguageKeyword = true;

        string json = JsonSerializer.Serialize(config);
        SubtitleCatConfig? restored = JsonSerializer.Deserialize<SubtitleCatConfig>(json);

        restored.Should().NotBeNull();
        restored!.MaxCandidates.Should().Be(4);
        restored.AppendLanguageKeyword.Should().BeTrue();
        restored.SearchTimeoutSeconds.Should().Be(8);
    }

    [Fact]
    public void Plugin_ImplementsOnlineSearchAndDownloadContracts()
    {
        typeof(SubtitleCat).Should().BeAssignableTo<ISearchOnlineSubtitles>();
        typeof(SubtitleCat).Should().BeAssignableTo<IDownloadSubtitles>();
    }

    [Fact]
    public void Timeline_NormalizesDirtySrtTimestamps()
    {
        string input = "1\n00：00：00.000-> 00：00：02.000\n你好\n\n2\n0：0：1.5-> 0：0：2.25\n再见";
        string output = SubtitleTextPipeline.NormalizeTimeline(input);

        output.Should().Contain("00:00:00,000 --> 00:00:02,000");
        output.Should().Contain("00:00:01,500 --> 00:00:02,250");
        output.Should().Contain("你好");
        output.Should().Contain("再见");
    }

    [Fact]
    public void Timeline_FoldsDuplicatedMinutes_OnlyWhenEqual()
    {
        SubtitleTextPipeline.NormalizeTimeline("02：12：12：50.280 -> 02：12：15.5")
            .Should().Be("02:12:50,280 --> 02:12:15,500");

        // Unequal duplicate minute segments must be left untouched.
        string broken = "02：12：13：50.280 -> 02：12：15.5";
        SubtitleTextPipeline.NormalizeTimeline(broken).Should().Be(broken);
    }

    [Fact]
    public void Timeline_RemovesZeroWidthSpaces_ButKeepsBody()
    {
        string output = SubtitleTextPipeline.NormalizeTimeline("00：01：46.0\u200B\u200B00 -> 00：01：48.0\n字幕正文");
        output.Should().Contain("00:01:46,000 --> 00:01:48,000");
        output.Should().Contain("字幕正文");
        output.Should().NotContain("\u200B");
    }

    [Fact]
    public void Sanitizer_DropsWatermarks_AndKeepsDialogue()
    {
        string input = "https://example.com\nwww.foo.com\n字幕由某某字幕组制作\nwhisperJAV\n这是正常台词。";
        string output = SubtitleTextPipeline.Sanitize(input);

        output.Should().NotContain("example.com");
        output.Should().NotContain("www.foo.com");
        output.Should().NotContain("whisperJAV");
        output.Should().NotContain("字幕组");
        output.Should().Contain("这是正常台词。");
    }

    [Fact]
    public void Decode_HandlesBomAndGbk()
    {
        SubtitleTextPipeline.Decode([0xEF, 0xBB, 0xBF, 0x41]).Should().Be("A");

        byte[] gbk = [0xC4, 0xE3, 0xBA, 0xC3];
        SubtitleTextPipeline.Decode(gbk).Should().Be("你好");

        SubtitleTextPipeline.Decode([0xFF, 0xFE, 0x41, 0x00]).Should().Be("A");
    }

    [Fact]
    public void Converter_TraditionalToSimplified()
    {
        string simplified = SubtitleTextPipeline.ToSimplified("繁體中文");
        simplified.Should().Contain("体");
        simplified.Should().NotContain("體");
    }

    [Fact]
    public void Pipeline_DetectsAssAndSubtitle()
    {
        SubtitleTextPipeline.LooksLikeAss("[Script Info]\nTitle: x").Should().BeTrue();
        SubtitleTextPipeline.LooksLikeSubtitle("1\n00:00:01,000 --> 00:00:02,000\nx").Should().BeTrue();
        SubtitleTextPipeline.LooksLikeSubtitle("<html>blocked</html>").Should().BeFalse();
    }

    [Fact]
    public void Config_HasProcessingDefaults()
    {
        SubtitleCatConfig config = new();
        config.OverallBudgetSeconds.Should().Be(10);
        config.PreferSimplified.Should().BeTrue();
        config.NormalizeTimeline.Should().BeTrue();
        config.SanitizeWatermarks.Should().BeTrue();
        config.SkipWhenExternalSubtitleExists.Should().BeTrue();
    }
}
