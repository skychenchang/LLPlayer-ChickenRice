using System.IO;
using System.Text.RegularExpressions;

namespace LLPlayer.Services;

/// <summary>
/// Guesses the spoken language from a file name, only from explicit markers
/// (".ja.", "[日语]", "Japanese", ...). Ambiguous names return "" and leave
/// the existing configuration untouched.
/// </summary>
public static class SourceLanguageGuesser
{
    private static readonly (string Code, string[] Markers)[] Rules =
    [
        ("ja", ["ja", "jpn", "japanese", "日本語", "日语", "日語"]),
        ("zh", ["zh", "chi", "zho", "chinese", "中文", "汉语", "漢語", "简体", "繁体", "chs", "cht"]),
        ("ko", ["ko", "kor", "korean", "한국어", "韩语", "韓語"]),
        ("es", ["es", "spa", "spanish", "español", "西班牙语", "西班牙語"]),
        ("en", ["en", "eng", "english", "英语", "英語"])
    ];

    public static string Guess(string pathOrName)
    {
        if (string.IsNullOrWhiteSpace(pathOrName))
            return "";

        string name = Path.GetFileNameWithoutExtension(pathOrName).ToLowerInvariant();

        foreach ((string code, string[] markers) in Rules)
        {
            foreach (string marker in markers)
            {
                // Match only as a standalone token: .ja. / [ja] / (ja) / -ja- / _ja_
                string pattern = $@"(?:^|[.\-_\s\[\(（【]){Regex.Escape(marker)}(?:$|[.\-_\s\]\)）】])";
                if (Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase))
                    return code;
            }
        }

        return "";
    }
}
