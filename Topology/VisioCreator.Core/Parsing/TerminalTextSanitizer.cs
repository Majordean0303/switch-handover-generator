using System;
using System.Text;
using System.Text.RegularExpressions;

namespace VisioCreator.Core.Parsing;

/// <summary>
/// Cleans raw terminal artifacts (backspaces, bell characters, ANSI escape codes)
/// and sanitizes strings to conform strictly to W3C XML 1.0 character validity for
/// OpenXML Visio (.vsdx) and Draw.io (.drawio) exporters.
/// </summary>
public static class TerminalTextSanitizer
{
    private static readonly Regex AnsiEscapeRegex = new(
        @"\x1b\[[0-9;]*[a-zA-Z]",
        RegexOptions.Compiled);

    /// <summary>
    /// Processes terminal control streams: strips ANSI escape sequences, resolves backspaces (\b / 0x08),
    /// and purges non-printable/illegal XML 1.0 control characters.
    /// </summary>
    public static string CleanTerminalArtifacts(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        if (text.Contains('\x1b'))
        {
            text = AnsiEscapeRegex.Replace(text, string.Empty);
        }

        if (text.Contains('\b'))
        {
            var buf = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\b')
                {
                    if (buf.Length > 0 && buf[^1] != '\r' && buf[^1] != '\n')
                    {
                        buf.Length--;
                    }
                }
                else
                {
                    buf.Append(c);
                }
            }
            text = buf.ToString();
        }

        return SanitizeXml(text);
    }

    /// <summary>
    /// Ensures a string contains only characters permitted by W3C XML 1.0 specifications:
    /// 0x09 (Tab), 0x0A (LF), 0x0D (CR), 0x20-0xD7FF, 0xE000-0xFFFD, 0x10000-0x10FFFF.
    /// Control characters (e.g. 0x08 backspace, 0x07 bell, 0x00 null) are eliminated.
    /// </summary>
    public static string SanitizeXml(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        bool hasInvalid = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int code = (int)c;
            if (code < 0x20 && code != 0x9 && code != 0xA && code != 0xD)
            {
                hasInvalid = true;
                break;
            }
            if (code == 0x7F || (code >= 0xD800 && code <= 0xDFFF && !char.IsSurrogatePair(text, i)))
            {
                hasInvalid = true;
                break;
            }
            if (char.IsSurrogatePair(text, i))
            {
                i++;
            }
        }

        if (!hasInvalid) return text;

        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int code = (int)c;

            if (code == 0x9 || code == 0xA || code == 0xD ||
                (code >= 0x20 && code <= 0xD7FF) ||
                (code >= 0xE000 && code <= 0xFFFD))
            {
                sb.Append(c);
            }
            else if (char.IsSurrogatePair(text, i))
            {
                int utf32 = char.ConvertToUtf32(text, i);
                if (utf32 >= 0x10000 && utf32 <= 0x10FFFF)
                {
                    sb.Append(c);
                    sb.Append(text[i + 1]);
                }
                i++;
            }
        }

        return sb.ToString();
    }
}
