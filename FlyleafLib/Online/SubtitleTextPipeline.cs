using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace FlyleafLib.Online;

/// <summary>
/// Post-processing for downloaded subtitles: decoding, timeline normalization,
/// watermark removal and traditional-to-simplified conversion.
/// Rules are deliberately conservative: only lines that can be parsed
/// completely are rewritten, and body text is never touched.
/// </summary>
public static class SubtitleTextPipeline
{
    private static readonly Regex TimeLine = new(
        @"^(?<pre>\s*)(?<h1>\d{1,2})\s*[:：]\s*(?<m1>\d{1,2})(?:\s*[:：]\s*(?<mdup>\d{1,2}))?\s*[:：]\s*(?<s1>\d{1,2})\s*[.,:：]\s*(?<ms1>\d{1,4})\s*(?:-{1,2}>|→|—>|~>)\s*(?<h2>\d{1,2})\s*[:：]\s*(?<m2>\d{1,2})(?:\s*[:：]\s*(?<mdup2>\d{1,2}))?\s*[:：]\s*(?<s2>\d{1,2})\s*[.,:：]\s*(?<ms2>\d{1,4})(?<post>.*)$",
        RegexOptions.Compiled);

    private static readonly Regex UrlOrDomain = new(
        @"^(?:https?://|www\.)|(?:[a-z0-9-]+\.)+(?:com|net|org|cc|tv|me|io|xyz|top|vip|club|site|info)(?:/\S*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly string[] CreditMarkers =
    [
        "subtitles by", "subtitle by", "subbed by", "translated by",
        "字幕由", "字幕提供", "字幕制作", "字幕组", "更多字幕",
        "opensubtitles", "subtitlecat", "whisperjav", "hhd800", "aisubs"
    ];

    /// <summary>Decodes subtitle bytes: BOM aware, strict UTF-8 first, then GBK.</summary>
    public static string Decode(byte[] data)
    {
        if (data is null || data.Length == 0)
            return "";

        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            return new UTF8Encoding(false, false).GetString(data, 3, data.Length - 3);

        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            return Encoding.Unicode.GetString(data, 2, data.Length - 2);

        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);

        try
        {
            return new UTF8Encoding(false, true).GetString(data);
        }
        catch (DecoderFallbackException)
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(936).GetString(data);
            }
            catch
            {
                return new UTF8Encoding(false, false).GetString(data);
            }
        }
    }

    /// <summary>Normalizes non-standard SRT timelines (full-width colons, "->", ZWSP, 4-digit ms).</summary>
    public static string NormalizeTimeline(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        string cleaned = text.Replace("\u200B", "").Replace("\uFEFF", "");
        if (!cleaned.Contains("-->") && !cleaned.Contains("->") && !cleaned.Contains("："))
            return cleaned;

        string[] lines = cleaned.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            Match match = TimeLine.Match(lines[i]);
            if (!match.Success)
                continue;

            string mdup = match.Groups["mdup"].Value;
            string mdup2 = match.Groups["mdup2"].Value;
            if (mdup.Length > 0 && mdup != match.Groups["m1"].Value)
                continue;
            if (mdup2.Length > 0 && mdup2 != match.Groups["m2"].Value)
                continue;

            string start = $"{Pad2(match.Groups["h1"].Value)}:{Pad2(match.Groups["m1"].Value)}:{Pad2(match.Groups["s1"].Value)},{Ms(match.Groups["ms1"].Value)}";
            string end = $"{Pad2(match.Groups["h2"].Value)}:{Pad2(match.Groups["m2"].Value)}:{Pad2(match.Groups["s2"].Value)},{Ms(match.Groups["ms2"].Value)}";
            lines[i] = $"{match.Groups["pre"].Value}{start} --> {end}{match.Groups["post"].Value}";
        }

        return string.Join("\n", lines);
    }

    /// <summary>Drops watermark / advertising lines and bare URLs; keeps dialogue untouched.</summary>
    public static string Sanitize(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        List<string> kept = new(lines.Length);

        foreach (string line in lines)
        {
            if (IsWatermark(line))
                continue;
            kept.Add(line);
        }

        return string.Join("\n", kept);
    }

    private const uint LcmapSimplifiedChinese = 0x02000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int LCMapStringEx(
        string locale, uint mapFlags, string src, int srcLen,
        StringBuilder dest, int destLen, IntPtr version, IntPtr reserved, IntPtr sortHandle);

    /// <summary>Traditional to Simplified via the Windows NLS conversion (no data table needed).</summary>
    public static string ToSimplified(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        try
        {
            int needed = LCMapStringEx("zh-CN", LcmapSimplifiedChinese, text, text.Length,
                null, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

            if (needed <= 0)
                return text;

            StringBuilder buffer = new(needed);
            int written = LCMapStringEx("zh-CN", LcmapSimplifiedChinese, text, text.Length,
                buffer, needed, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

            return written > 0 ? buffer.ToString(0, written) : text;
        }
        catch
        {
            return text;
        }
    }

    public static bool LooksLikeAss(string text)
        => text.Contains("[Script Info]", StringComparison.OrdinalIgnoreCase) ||
           text.Contains("[V4+ Styles]", StringComparison.OrdinalIgnoreCase);

    public static bool LooksLikeSubtitle(string text)
        => text.Contains("-->", StringComparison.Ordinal) || LooksLikeAss(text);

    private static bool IsWatermark(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 160)
            return false;
        if (trimmed.Contains("-->"))
            return false;

        if (UrlOrDomain.IsMatch(trimmed))
            return true;

        string lower = trimmed.ToLowerInvariant();
        foreach (string marker in CreditMarkers)
            if (lower.Contains(marker, StringComparison.Ordinal))
                return true;

        return false;
    }

    private static string Pad2(string value) => value.PadLeft(2, '0');

    private static string Ms(string value)
    {
        return value.Length switch
        {
            1 => value + "00",
            2 => value + "0",
            3 => value,
            _ => value[..3]
        };
    }
}
