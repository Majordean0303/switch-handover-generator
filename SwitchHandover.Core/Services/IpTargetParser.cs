using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace SwitchHandover.Core.Services;

/// <summary>
/// Expands raw target device input lines supporting individual IPs, hostnames,
/// CIDR subnets (e.g., 10.10.20.0/24), and IPv4 ranges (e.g., 192.168.1.10-50).
/// </summary>
public static class IpTargetParser
{
    private const int MaxExpandedHostsPerEntry = 4094;

    private static readonly Regex CidrRegex = new(
        @"^(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})/(\d{1,2})$",
        RegexOptions.Compiled);

    private static readonly Regex ShortRangeRegex = new(
        @"^(\d{1,3}\.\d{1,3}\.\d{1,3})\.(\d{1,3})-(\d{1,3})$",
        RegexOptions.Compiled);

    private static readonly Regex FullRangeRegex = new(
        @"^(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})-(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})$",
        RegexOptions.Compiled);

    public static List<string> ExpandTargets(string? rawInput)
    {
        var results = new List<string>();
        if (string.IsNullOrWhiteSpace(rawInput)) return results;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = rawInput.Split(['\r', '\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries);

        foreach (string rawLine in lines)
        {
            string token = rawLine.Trim();
            if (string.IsNullOrEmpty(token) || token.StartsWith('#') || token.StartsWith('!') || token.StartsWith("//"))
                continue;

            foreach (var part in token.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (TryExpandCidr(part, results, seen)) continue;
                if (TryExpandShortRange(part, results, seen)) continue;
                if (TryExpandFullRange(part, results, seen)) continue;

                if (seen.Add(part))
                    results.Add(part);
            }
        }

        return results;
    }

    private static bool TryExpandCidr(string token, List<string> results, HashSet<string> seen)
    {
        var match = CidrRegex.Match(token);
        if (!match.Success) return false;

        if (!IPAddress.TryParse(match.Groups[1].Value, out var ip) ||
            ip.AddressFamily != AddressFamily.InterNetwork ||
            !int.TryParse(match.Groups[2].Value, out int prefix) ||
            prefix is < 20 or > 32)
        {
            return false;
        }

        uint baseVal = ToUint32(ip);
        if (prefix == 32)
        {
            string single = FromUint32(baseVal);
            if (seen.Add(single)) results.Add(single);
            return true;
        }

        uint mask = uint.MaxValue << (32 - prefix);
        uint network = baseVal & mask;
        uint broadcast = network | ~mask;

        uint start = prefix == 31 ? network : network + 1;
        uint end = prefix == 31 ? broadcast : broadcast - 1;

        int count = 0;
        for (uint curr = start; curr <= end && count < MaxExpandedHostsPerEntry; curr++, count++)
        {
            string host = FromUint32(curr);
            if (seen.Add(host)) results.Add(host);
        }

        return true;
    }

    private static bool TryExpandShortRange(string token, List<string> results, HashSet<string> seen)
    {
        var match = ShortRangeRegex.Match(token);
        if (!match.Success) return false;

        string prefix = match.Groups[1].Value;
        if (!int.TryParse(match.Groups[2].Value, out int startOctet) ||
            !int.TryParse(match.Groups[3].Value, out int endOctet) ||
            startOctet is < 0 or > 255 ||
            endOctet is < 0 or > 255 ||
            endOctet < startOctet)
        {
            return false;
        }

        if (!IPAddress.TryParse($"{prefix}.{startOctet}", out var checkIp) ||
            checkIp.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        for (int octet = startOctet; octet <= endOctet; octet++)
        {
            string host = $"{prefix}.{octet}";
            if (seen.Add(host)) results.Add(host);
        }

        return true;
    }

    private static bool TryExpandFullRange(string token, List<string> results, HashSet<string> seen)
    {
        var match = FullRangeRegex.Match(token);
        if (!match.Success) return false;

        if (!IPAddress.TryParse(match.Groups[1].Value, out var startIp) ||
            !IPAddress.TryParse(match.Groups[2].Value, out var endIp) ||
            startIp.AddressFamily != AddressFamily.InterNetwork ||
            endIp.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        uint startVal = ToUint32(startIp);
        uint endVal = ToUint32(endIp);
        if (endVal < startVal || (endVal - startVal) > MaxExpandedHostsPerEntry)
            return false;

        for (uint curr = startVal; curr <= endVal; curr++)
        {
            string host = FromUint32(curr);
            if (seen.Add(host)) results.Add(host);
        }

        return true;
    }

    private static uint ToUint32(IPAddress ip)
    {
        byte[] bytes = ip.GetAddressBytes();
        if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
        return BitConverter.ToUInt32(bytes, 0);
    }

    private static string FromUint32(uint value) =>
        $"{(value >> 24) & 0xFF}.{(value >> 16) & 0xFF}.{(value >> 8) & 0xFF}.{value & 0xFF}";
}
