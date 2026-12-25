// VisioCreator.Core/Models/PortKey.cs
using System;
using System.Text.RegularExpressions;

namespace VisioCreator.Core.Models;

/// <summary>
/// Canonical interface and port resolver ensuring consistent port naming across Excel,
/// Cisco configs, CDP/LLDP neighbors, and diagram rendering.
/// Resolves abbreviations such as "Gig", "Gigabit", "Gi", "GE" to canonical "GigabitEthernet".
/// </summary>
public static partial class PortKey
{
    private const RegexOptions CiOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\s*/\s*")]
    private static partial Regex SlashSpacesRegex();

    [GeneratedRegex(@"^(Gi(g[a-zA-Z]*)?|GE)$", CiOptions)]
    private static partial Regex ExactGiRegex();
    [GeneratedRegex(@"^(Gi(g[a-zA-Z]*)?|GE)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixGiRegex();

    [GeneratedRegex(@"^(Te(n[a-zA-Z]*)?|10GE|XGE)$", CiOptions)]
    private static partial Regex ExactTeRegex();
    [GeneratedRegex(@"^(Te(n[a-zA-Z]*)?|10GE|XGE)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixTeRegex();

    [GeneratedRegex(@"^(Twe(n[a-zA-Z]*)?|25GE)$", CiOptions)]
    private static partial Regex ExactTweRegex();
    [GeneratedRegex(@"^(Twe(n[a-zA-Z]*)?|25GE)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixTweRegex();

    [GeneratedRegex(@"^(Fo(r[a-zA-Z]*)?|40GE)$", CiOptions)]
    private static partial Regex ExactFoRegex();
    [GeneratedRegex(@"^(Fo(r[a-zA-Z]*)?|40GE)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixFoRegex();

    [GeneratedRegex(@"^(Hu(n[a-zA-Z]*)?|100GE)$", CiOptions)]
    private static partial Regex ExactHuRegex();
    [GeneratedRegex(@"^(Hu(n[a-zA-Z]*)?|100GE)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixHuRegex();

    [GeneratedRegex(@"^(Fa(s[a-zA-Z]*)?|FE)$", CiOptions)]
    private static partial Regex ExactFaRegex();
    [GeneratedRegex(@"^(Fa(s[a-zA-Z]*)?|FE)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixFaRegex();

    [GeneratedRegex(@"^(Eth(ernet)?|Et)$", CiOptions)]
    private static partial Regex ExactEthRegex();
    [GeneratedRegex(@"^(Eth(ernet)?|Et)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixEthRegex();

    [GeneratedRegex(@"^(Po(rt[-_ ]?channel)?|PC)$", CiOptions)]
    private static partial Regex ExactPoRegex();
    [GeneratedRegex(@"^(Po(rt[-_ ]?channel)?|PC)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixPoRegex();

    [GeneratedRegex(@"^(Vl(an)?)$", CiOptions)]
    private static partial Regex ExactVlRegex();
    [GeneratedRegex(@"^(Vl(an)?)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixVlRegex();

    [GeneratedRegex(@"^(Lo(opback)?)$", CiOptions)]
    private static partial Regex ExactLoRegex();
    [GeneratedRegex(@"^(Lo(opback)?)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixLoRegex();

    [GeneratedRegex(@"^(Mgmt|Management)$", CiOptions)]
    private static partial Regex ExactMgmtRegex();
    [GeneratedRegex(@"^(Mgmt|Management)\s*(?=\d)", CiOptions)]
    private static partial Regex PrefixMgmtRegex();

    [GeneratedRegex(@"^([a-zA-Z]{2,10})\s+(\d)")]
    private static partial Regex GeneralSpaceRegex();

    [GeneratedRegex(@"^(?:(?:[0-9a-fA-F]{4}\.[0-9a-fA-F]{4}\.[0-9a-fA-F]{4}|[0-9a-fA-F]{12}|[0-9a-fA-F]{2}(?::[0-9a-fA-F]{2}){5}):)?P(\d+)$", CiOptions)]
    private static partial Regex PhonePortRegex();

    [GeneratedRegex(@"^Port\s*(\d+)$", CiOptions)]
    private static partial Regex PortNumberRegex();

    [GeneratedRegex(@"^[a-zA-Z0-9_\-\.:/ ]+$")]
    private static partial Regex ValidPortCharsRegex();

    private static bool TryCanonicalize(string input, Regex exact, Regex prefix, string canonical, out string result)
    {
        if (exact.IsMatch(input))
        {
            result = canonical;
            return true;
        }

        var m = prefix.Match(input);
        if (m.Success)
        {
            result = input.StartsWith(canonical, StringComparison.Ordinal) && m.Length == canonical.Length
                ? input
                : string.Concat(canonical, input.AsSpan(m.Length));
            return true;
        }

        result = input;
        return false;
    }

    /// <summary>
    /// Normalizes any port or interface variant (e.g. "Gig 1/0/1", "Gigabit 1/0/1", "Gi1/0/1", "Gi 1 / 0 / 1")
    /// to its canonical full name ("GigabitEthernet1/0/1").
    /// </summary>
    public static string Normalize(string? port)
    {
        if (string.IsNullOrWhiteSpace(port)) return string.Empty;

        var n = port.Trim();
        // Remove spaces around slashes: '1 / 0 / 1' -> '1/0/1'
        if (n.IndexOf('/') >= 0)
            n = SlashSpacesRegex().Replace(n, "/");

        string canonicalResult;
        switch (char.ToUpperInvariant(n[0]))
        {
            case 'G':
                if (TryCanonicalize(n, ExactGiRegex(), PrefixGiRegex(), "GigabitEthernet", out canonicalResult))
                    return canonicalResult;
                break;
            case 'T':
                if (TryCanonicalize(n, ExactTeRegex(), PrefixTeRegex(), "TenGigabitEthernet", out canonicalResult))
                    return canonicalResult;
                if (TryCanonicalize(n, ExactTweRegex(), PrefixTweRegex(), "TwentyFiveGigE", out canonicalResult))
                    return canonicalResult;
                break;
            case '1':
                if (TryCanonicalize(n, ExactTeRegex(), PrefixTeRegex(), "TenGigabitEthernet", out canonicalResult))
                    return canonicalResult;
                if (TryCanonicalize(n, ExactHuRegex(), PrefixHuRegex(), "HundredGigE", out canonicalResult))
                    return canonicalResult;
                break;
            case 'X':
                if (TryCanonicalize(n, ExactTeRegex(), PrefixTeRegex(), "TenGigabitEthernet", out canonicalResult))
                    return canonicalResult;
                break;
            case '2':
                if (TryCanonicalize(n, ExactTweRegex(), PrefixTweRegex(), "TwentyFiveGigE", out canonicalResult))
                    return canonicalResult;
                break;
            case 'F':
                if (TryCanonicalize(n, ExactFoRegex(), PrefixFoRegex(), "FortyGigabitEthernet", out canonicalResult))
                    return canonicalResult;
                if (TryCanonicalize(n, ExactFaRegex(), PrefixFaRegex(), "FastEthernet", out canonicalResult))
                    return canonicalResult;
                break;
            case '4':
                if (TryCanonicalize(n, ExactFoRegex(), PrefixFoRegex(), "FortyGigabitEthernet", out canonicalResult))
                    return canonicalResult;
                break;
            case 'H':
                if (TryCanonicalize(n, ExactHuRegex(), PrefixHuRegex(), "HundredGigE", out canonicalResult))
                    return canonicalResult;
                break;
            case 'E':
                if (TryCanonicalize(n, ExactEthRegex(), PrefixEthRegex(), "Ethernet", out canonicalResult))
                    return canonicalResult;
                break;
            case 'P':
                if (TryCanonicalize(n, ExactPoRegex(), PrefixPoRegex(), "Port-channel", out canonicalResult))
                    return canonicalResult;
                break;
            case 'V':
                if (TryCanonicalize(n, ExactVlRegex(), PrefixVlRegex(), "Vlan", out canonicalResult))
                    return canonicalResult;
                break;
            case 'L':
                if (TryCanonicalize(n, ExactLoRegex(), PrefixLoRegex(), "Loopback", out canonicalResult))
                    return canonicalResult;
                break;
            case 'M':
                if (TryCanonicalize(n, ExactMgmtRegex(), PrefixMgmtRegex(), "Management", out canonicalResult))
                    return canonicalResult;
                break;
        }

        // Collapse spacing between general interface prefixes and digits: e.g. "LAN 1" -> "LAN1", "eth 0" -> "eth0", "sfp 1" -> "sfp1"
        if (!n.StartsWith("Port", StringComparison.OrdinalIgnoreCase))
        {
            n = GeneralSpaceRegex().Replace(n, "$1$2");
        }

        // IP Phone port variations: Port 1, Port1, P1, <MAC>:P1
        var phoneMatch = PhonePortRegex().Match(n);
        if (phoneMatch.Success)
            return $"Port {phoneMatch.Groups[1].Value}";
        var portNumMatch = PortNumberRegex().Match(n);
        if (portNumMatch.Success)
            return $"Port {portNumMatch.Groups[1].Value}";

        return n;
    }

    public static string Of(string? port) => Normalize(port);

    /// <summary>True for a physical Ethernet interface (not a Port-channel, VLAN, loopback or phone port).</summary>
    public static bool IsPhysical(string? port) => PhysicalPortRegex().IsMatch(Normalize(port));

    [GeneratedRegex(@"^(?:GigabitEthernet|TenGigabitEthernet|TwentyFiveGigE|TwoGigabitEthernet|FortyGigabitEthernet|HundredGigE|FastEthernet|Ethernet)\d+(?:/\d+)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PhysicalPortRegex();

    /// <summary>
    /// Checks if two already-normalized port strings refer to the same interface.
    /// </summary>
    internal static bool SameNormalized(string na, string nb)
    {
        if (string.IsNullOrEmpty(na) || string.IsNullOrEmpty(nb))
            return false;
        if (string.Equals(na, nb, StringComparison.OrdinalIgnoreCase))
            return true;

        // One is "Port <N>" and other is "<N>"
        if (na.StartsWith("Port", StringComparison.OrdinalIgnoreCase))
        {
            var matchA = PortNumberRegex().Match(na);
            if (matchA.Success && matchA.Groups[1].ValueSpan.Equals(nb, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        if (nb.StartsWith("Port", StringComparison.OrdinalIgnoreCase))
        {
            var matchB = PortNumberRegex().Match(nb);
            if (matchB.Success && matchB.Groups[1].ValueSpan.Equals(na, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks if two port strings refer to the same interface regardless of abbreviation or spacing.
    /// E.g. Same("Gig 1/0/1", "GigabitEthernet1/0/1") => true.
    /// Also resolves IP Phone "Port 1" vs "1" or "P1".
    /// </summary>
    public static bool Same(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;

        if (a.AsSpan().Trim().Equals(b.AsSpan().Trim(), StringComparison.OrdinalIgnoreCase))
            return true;

        var na = Normalize(a);
        var nb = Normalize(b);
        return SameNormalized(na, nb);
    }

    /// <summary>
    /// Converts a port name to standard short form for diagram badges (e.g. "Gi1/0/1", "Te1/1/1", "Po1").
    /// </summary>
    public static string FormatShort(string? port)
    {
        if (string.IsNullOrWhiteSpace(port)) return string.Empty;
        var norm = Normalize(port);
        return norm
            .Replace("TwentyFiveGigE", "25GE")
            .Replace("TenGigabitEthernet", "Te")
            .Replace("FortyGigabitEthernet", "40GE")
            .Replace("HundredGigE", "100GE")
            .Replace("GigabitEthernet", "Gi")
            .Replace("FastEthernet", "Fa")
            .Replace("Port-channel", "Po")
            .Replace("Ethernet", "Eth")
            .Replace("Loopback", "Lo")
            .Replace("Vlan", "Vl")
            .Replace("Management", "Mgmt");
    }

    public static string FormatChannel(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return string.Empty;
        var value = id.Trim();
        if (value.All(char.IsAsciiDigit)) return $"Po{value}";
        return FormatShort(value);
    }

    /// <summary>
    /// Cleans, normalizes, and validates user port inputs from UI dialogs.
    /// Handles spaces, common abbreviations, dropdown suffixes, and flags invalid syntax.
    /// </summary>
    public static (bool IsValid, string CleanedPort, string? ErrorMessage) ValidateAndCleanPort(string? rawPort)
    {
        if (string.IsNullOrWhiteSpace(rawPort))
            return (false, string.Empty, "Interface name cannot be empty.");

        var trimmed = rawPort.Trim();
        // Remove dropdown suffixes like " (available)" or " (in use - RemoteHost)"
        int paren = trimmed.IndexOf(" (", StringComparison.Ordinal);
        if (paren > 0) trimmed = trimmed.Substring(0, paren).Trim();

        if (string.IsNullOrWhiteSpace(trimmed))
            return (false, string.Empty, "Interface name cannot be empty.");

        // Normalize spaces around slashes and prefix spacing
        var normalized = Normalize(trimmed);

        // Network interface names should consist of letters, digits, slashes, colons, dots, dashes, underscores, spaces (for Port N)
        if (!ValidPortCharsRegex().IsMatch(normalized))
            return (false, normalized, $"Interface name '{trimmed}' contains invalid characters. Expected e.g. Gi1/0/1, eth0, or Port 1.");

        return (true, normalized, null);
    }
}
