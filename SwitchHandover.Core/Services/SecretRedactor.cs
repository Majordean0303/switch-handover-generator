using System.Text.RegularExpressions;

namespace SwitchHandover.Core.Services;

/// <summary>
/// Redacts sensitive credentials, Type 0/5/7/8/9 secrets, SNMP communities,
/// TACACS/RADIUS keys, PSKs, and private keys before diagnostic evidence or logs are persisted or displayed.
/// </summary>
public static class SecretRedactor
{
    private static readonly Regex PrivateKeyRegex = new(
        @"-----BEGIN (?<kind>[^\r\n]*PRIVATE KEY)-----[\s\S]*?(?:-----END \k<kind>-----|$)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Type7Regex = new(
        @"((?:password|secret)\s+7\s+)[A-Fa-f0-9]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Type5Regex = new(
        @"((?:enable\s+secret|secret|password)\s+5\s+)\$1\$[A-Za-z0-9\.\/\$]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Type89Regex = new(
        @"((?:enable\s+secret|secret|password)\s+[89]\s+)[A-Za-z0-9\.\/\$]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex EnableSecretRegex = new(
        @"(enable\s+(?:secret|password)\s+(?:0\s+)?)(?!\[REDACTED|[5789]\s+\[REDACTED)[^\r\n\s]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex UsernamePasswordRegex = new(
        @"(username\s+\S+\s+(?:privilege\s+\d+\s+)?(?:secret|password)\s+(?:0\s+)?)(?!\[REDACTED|[5789]\s+\[REDACTED)[^\r\n\s]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SnmpCommunityRegex = new(
        @"(snmp-server\s+community\s+)([^\r\n\s]+)(.*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SnmpAuthPrivRegex = new(
        @"(?im)(\b(?:auth\s+(?:md5|sha(?:-\d+)?)|priv\s+(?:aes(?:\s+\d+)?|des|3des))\s+(?:\d+\s+)?)(""[^""\r\n]*""|'[^'\r\n]*'|\S+)",
        RegexOptions.Compiled);

    private static readonly Regex TacacsRadiusKeyRegex = new(
        @"((?:tacacs-server\s+key|radius-server\s+key|^\s*key)\s+(?:(?:7|\d+)\s+)?)(?!\[REDACTED)[^\r\n\s]+",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex PskRegex = new(
        @"((?:pre-shared-key|wpa-psk|crypto\s+isakmp\s+key)\s+(?:(?:hex|ascii|\d+)\s+)?)(?!\[REDACTED)[^\r\n\s]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Masks a secret value showing at most <paramref name="visibleChars"/> leading characters.</summary>
    public static string Mask(string? value, int visibleChars = 3)
    {
        if (string.IsNullOrWhiteSpace(value)) return "***";
        string trimmed = value.Trim();
        if (trimmed.Length <= visibleChars) return "***";
        return trimmed[..visibleChars] + "***";
    }

    /// <summary>Redacts known secret patterns from CLI configuration or log snippets.</summary>
    public static string Redact(string? input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;

        string result = PrivateKeyRegex.Replace(input, "[REDACTED_PRIVATE_KEY]");
        result = Type7Regex.Replace(result, "$1[REDACTED_TYPE7]");
        result = Type5Regex.Replace(result, "$1[REDACTED_TYPE5]");
        result = Type89Regex.Replace(result, "$1[REDACTED_HASH]");
        result = EnableSecretRegex.Replace(result, "$1[REDACTED]");
        result = UsernamePasswordRegex.Replace(result, "$1[REDACTED]");
        result = SnmpCommunityRegex.Replace(result, m => $"{m.Groups[1].Value}{Mask(m.Groups[2].Value)}{m.Groups[3].Value}");
        result = SnmpAuthPrivRegex.Replace(result, "$1[REDACTED]");
        result = TacacsRadiusKeyRegex.Replace(result, "$1[REDACTED_KEY]");
        result = PskRegex.Replace(result, "$1[REDACTED_PSK]");
        return result;
    }
}
