using System.Text.RegularExpressions;

namespace FlyleafLib.Online;

/// <summary>
/// Language detection for SubtitleCat file names (the site encodes the language as
/// a suffix such as "-zh-CN.srt" / ".zh-TW.srt" / "-chs.srt").
/// </summary>
public static class SubtitleLanguage
{
    private static readonly Regex TagSuffix = new(
        @"[._\-](?<tag>zh[._\-]?cn|zh[._\-]?hans|zh[._\-]?sg|zh[._\-]?tw|zh[._\-]?hant|chs|cht|chi|zho|zh|eng|en|jpn|ja|kor|ko|spa|es|por|pt|fre|fr|ger|de|rus|ru|ara|ar|vie|vi|tha|th|ind|id)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex Extension = new(@"\.[A-Za-z0-9]{2,5}$", RegexOptions.Compiled);

    /// <summary>Returns a normalized tag ("zh-CN", "zh-TW", "zh", "en", ...) or "" when unknown.</summary>
    public static string DetectTag(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return "";

        string stem = Extension.Replace(fileName.Trim(), "");
        Match match = TagSuffix.Match(stem);
        if (!match.Success)
            return "";

        string raw = match.Groups["tag"].Value.ToLowerInvariant()
            .Replace(".", "").Replace("_", "").Replace("-", "");

        return raw switch
        {
            "zhcn" or "zhhans" or "zhsg" or "chs" => "zh-CN",
            "zhtw" or "zhhant" or "cht" => "zh-TW",
            "zh" or "chi" or "zho" => "zh",
            "en" or "eng" => "en",
            "ja" or "jpn" => "ja",
            "ko" or "kor" => "ko",
            "es" or "spa" => "es",
            "pt" or "por" => "pt",
            "fr" or "fre" => "fr",
            "de" or "ger" => "de",
            "ru" or "rus" => "ru",
            "ar" or "ara" => "ar",
            "vi" or "vie" => "vi",
            "th" or "tha" => "th",
            "id" or "ind" => "id",
            _ => ""
        };
    }

    /// <summary>3 = Simplified Chinese, 2 = plain Chinese, 1 = Traditional Chinese, 0 = everything else.</summary>
    public static int Rank(string tag) => tag switch
    {
        "zh-CN" => 3,
        "zh" => 2,
        "zh-TW" => 1,
        _ => 0
    };

    public static bool IsChinese(string tag) => Rank(tag) > 0;

    /// <summary>Converts a tag to the player's Language object; Traditional stays distinct.</summary>
    public static Language ToLanguage(string tag)
    {
        return tag switch
        {
            "zh-CN" => Language.Get("zh-CN"),
            "zh-TW" => Language.Get("zh-TW"),
            "zh" => Language.Get("zh"),
            "" or null => Language.Unknown,
            _ => Language.Get(tag)
        };
    }
}
