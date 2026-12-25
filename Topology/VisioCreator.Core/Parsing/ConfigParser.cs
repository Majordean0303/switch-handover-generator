using System.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using VisioCreator.Core.Models;

namespace VisioCreator.Core.Parsing;

public class ParsedBackup
{
    public string SourceDescription { get; set; } = "Configuration backup";
    public string Hostname { get; set; } = string.Empty;
    public string ManagementIp { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public string SoftwareVersion { get; set; } = string.Empty;

    public List<ParsedInterface> Interfaces { get; set; } = new();
    public List<ParsedPortChannel> PortChannels { get; set; } = new();
    public List<ParsedNeighbor> Neighbors { get; set; } = new();
    public Dictionary<string, string> InterfaceTransceivers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int UnparsedLineCount { get; set; }
    public List<string> ParsingErrors { get; set; } = new();
    public List<string> ParsingWarnings { get; set; } = new();

    /// <summary>Informational notes, such as why a file was skipped. Not shown as warnings.</summary>
    public List<string> ParsingNotes { get; set; } = new();

    /// <summary>File or archive entry name this backup was read from.</summary>
    public string SourceName { get; set; } = string.Empty;
}

public class ParsedInterface
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty; // access, trunk
    public string Vlans { get; set; } = string.Empty;
    public bool IsShutdown { get; set; }
    public string Speed { get; set; } = string.Empty;
    public string Duplex { get; set; } = string.Empty;
    public string ChannelGroupId { get; set; } = string.Empty;
    public string ChannelGroupMode { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
}

public class ParsedPortChannel
{
    public string Id { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public List<string> MemberPorts { get; set; } = new();
}

public class ParsedNeighbor
{
    public string LocalPort { get; set; } = string.Empty;
    public string RemoteHostname { get; set; } = string.Empty;
    public string RemotePort { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string Capabilities { get; set; } = string.Empty;
    public string RemoteIp { get; set; } = string.Empty;
    public string Protocol { get; set; } = string.Empty; // CDP or LLDP
}

public partial class ConfigParser
{
    private const long MaxBackupFileBytes = 50L * 1024L * 1024L;
    private const RegexOptions CiOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^(?:\d+\.\d+\.\d+\.\d+_)?([A-Za-z0-9_\-]+?)(?:_Switch)?$", CiOptions)]
    private static partial Regex HostnameFromFilenameRegex();

    [GeneratedRegex(@"[^\w\-]")]
    private static partial Regex NonHostCharsRegex();

    [GeneratedRegex(@"^=~=~=~=~=~=~=~=~=~=~=\s*(?:PuTTY|MobaXterm|SecureCRT|TeraTerm).*=~=~=~=~=~=~=~=~=~=~=", CiOptions)]
    private static partial Regex PuTTYHeaderRegex();

    [GeneratedRegex(@"^(?:\[[0-9\-\:\.\s]+\]\s*|(?:[0-9\-\:\.]+\s+){0,3})(?:[A-Za-z0-9_\-\.\:\(\)]+[#>]\s*|\s*)(sh(?:ow)?\s+[a-zA-Z0-9_\-\.\:\s\?]+)$", CiOptions)]
    private static partial Regex CliPromptAndCommandRegex();

    [GeneratedRegex(@"^(?:\[[0-9\-\:\.\s]+\]\s*|(?:[0-9\-\:\.]+\s+){0,3})([A-Za-z0-9_\-\.]+)[#>]", RegexOptions.CultureInvariant)]
    private static partial Regex CliPromptRegex();

    [GeneratedRegex(@"^\s*(?:(?:\S+\(config[^\)]*\)#\s*)|(?:set\s+))?hostname\s+[""']?([A-Za-z0-9_\-\.]+)[""']?", CiOptions)]
    private static partial Regex ConfigHostnameRegex();

    [GeneratedRegex(@"^Command:\s+(.*)$", CiOptions)]
    private static partial Regex CustomCommandRegex();

    [GeneratedRegex(@"^show\s+cdp\s+ne\S*\s+de", CiOptions)]
    private static partial Regex ShowCdpDetailCmdRegex();

    [GeneratedRegex(@"^show\s+lldp\s+ne\S*\s+de", CiOptions)]
    private static partial Regex ShowLldpDetailCmdRegex();

    [GeneratedRegex(@"^show\s+cdp\s+ne", CiOptions)]
    private static partial Regex ShowCdpCmdRegex();

    [GeneratedRegex(@"^show\s+lldp\s+ne", CiOptions)]
    private static partial Regex ShowLldpCmdRegex();

    [GeneratedRegex(@"Version\s+([\w\.\(\)]+)(?:,|\s)")]
    private static partial Regex SoftwareVersionRegex();

    [GeneratedRegex(@"[cC]isco\s+(\S+).+processor", RegexOptions.CultureInvariant)]
    private static partial Regex HardwareProcessorRegex();

    [GeneratedRegex(@"NAME:\s*""([^""]+)"",\s*DESCR:\s*""([^""]*)""", CiOptions)]
    private static partial Regex InventoryNameDescrRegex();

    [GeneratedRegex(@"^(Gi|Te|Twe|Fo|Hu|Fa|Eth)", CiOptions)]
    private static partial Regex InventoryPortPrefixRegex();

    [GeneratedRegex(@"PID:\s*([^, ]+)")]
    private static partial Regex InventoryPidRegex();

    [GeneratedRegex(@"SN:\s*(\S+)")]
    private static partial Regex InventorySnRegex();

    [GeneratedRegex(@"^([A-Za-z0-9\/\.\-]+)\s+.*?\s+(auto|\d+|a-\d+)\s+([A-Za-z0-9\/\.\-]+(?:\s+SFP)?)\s*$", CiOptions)]
    private static partial Regex InterfaceStatusRegex();

    [GeneratedRegex(@"^(?:gi|fa|te|tw|fo|hu|eth|po)\d+(?:[\/\.]\d+)*$", CiOptions)]
    private static partial Regex InterfaceNameAsDeviceRegex();

    [GeneratedRegex(@"^(?:IP|IPv4)\s+([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)")]
    private static partial Regex CdpIpPlainRegex();

    [GeneratedRegex(@"^(?:IP|IPv4)\s+[Aa]ddress\s*:\s*([\d\.]+)")]
    private static partial Regex CdpIpAddressRegex();

    [GeneratedRegex(@"Platform:\s*([^,]+),\s*Capabilities:\s*(.+)", CiOptions)]
    private static partial Regex CdpPlatformCapsRegex();

    [GeneratedRegex(@"Interface:\s*([^,]+),\s*Port ID \(outgoing port\):\s*(.+)")]
    private static partial Regex CdpInterfaceRegex();

    [GeneratedRegex(@"Device ID\s+Local\s+Adv\s+Time To\s+Capability", CiOptions)]
    private static partial Regex SmallBizCdpHeaderRegex();

    [GeneratedRegex(@"^\s*-{3,}(?:\s+-{3,}){6}\s*$")]
    private static partial Regex SmallBizCdpSeparatorRegex();

    [GeneratedRegex(@"-{3,}")]
    private static partial Regex DashedColumnRegex();

    [GeneratedRegex(@"^([A-Za-z0-9\/\.\-]+(?:\s+\d+\/\d+(?:\/\d+)?)?)\s+(\d+)\s+([A-Za-z]+(?:\s+[A-Za-z]+)*)\s+((?:IP\s+Phone|\S+))\s+(Port\s+\d+|(?:Gig|Ten|Twe|Fas|Eth)\s+\d+(?:\/\d+)*|[A-Za-z0-9\/\.\-]+(?:\s+\d+\/\d+(?:\/\d+)?)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex CdpIndentedNeighborRegex();

    [GeneratedRegex(@"^(\S+)\s+([A-Za-z0-9\/\.\-]+(?:\s+\d+\/\d+(?:\/\d+)?)?)\s+(\d+)\s+([A-Za-z]+(?:\s+[A-Za-z]+)*)\s+((?:IP\s+Phone|\S+))\s+(Port\s+\d+|(?:Gig|Ten|Twe|Fas|Eth)\s+\d+(?:\/\d+)*|[A-Za-z0-9\/\.\-]+(?:\s+\d+\/\d+(?:\/\d+)?)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex CdpSingleLineNeighborRegex();

    [GeneratedRegex(@"^\d+\.\d+\.\d+\.\d+")]
    private static partial Regex LeadingIpv4Regex();

    [GeneratedRegex(@"^(.+?)(Gi\d+\S*|Te\d+\S*|Twe\d+\S*|Fa\d+\S*|Eth\d+\S*)\s+(\d+)\s+(?:([A-Za-z,]+(?:\s+[A-Za-z,]+)*)\s+)?([A-Za-z0-9\/\.\-]+)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex LldpConcatNeighborRegex();

    [GeneratedRegex(@"^(?:[B,RWTHSO]+|\d+)$")]
    private static partial Regex LldpCapabilityTokenRegex();

    [GeneratedRegex(@"^[0-9a-fA-F]{4}\.[0-9a-fA-F]{4}\.[0-9a-fA-F]{4}$")]
    private static partial Regex CiscoMacRegex();

    [GeneratedRegex(@"^[0-9a-fA-F]{2}(?:[:-][0-9a-fA-F]{2}){5}$")]
    private static partial Regex ColonDashMacRegex();

    [GeneratedRegex(@"^[0-9a-fA-F]{12}$")]
    private static partial Regex RawMacRegex();

    [GeneratedRegex(@"-(?:D|L)\d{3,}$", CiOptions)]
    private static partial Regex ClientHostSuffixRegex();

    [GeneratedRegex(@"^(?:[A-Z0-9]+-(?:D|L)\d+|DESKTOP-[A-Z0-9]+|DELL-?[A-Z0-9]{7}|LAPTOP-[A-Z0-9]+|PC-[A-Z0-9]+)$", CiOptions)]
    private static partial Regex ClientHostFullRegex();

    [GeneratedRegex(@"^\s*(\d+)\s+([A-Za-z0-9\-]+)(?:\([^\)]*\))?\s+(?:[A-Za-z0-9\-]+)?\s+(.+)$")]
    private static partial Regex EtherchannelSummaryRegex();

    [GeneratedRegex(@"([A-Za-z]+[0-9\/\.\-]+)(?:\([^\)]*\))?")]
    private static partial Regex EtherchannelPortRegex();

    [GeneratedRegex(@"^([A-Za-z0-9\/\.\-]+)\s+([\d\.]+)\s+(?:YES|NO)\s+\S+\s+up\s+up", CiOptions)]
    private static partial Regex IpInterfaceBriefRegex();

    private readonly Action<string, int, string> _unparsedLogger;

    public ConfigParser(Action<string, int, string>? unparsedLogger = null)
    {
        _unparsedLogger = unparsedLogger ?? ((file, lineNo, line) => { });
    }

    public static string NormalizeInterfaceName(string name) => PortKey.Normalize(name);

    internal static bool IsLikelyBinaryFile(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] buffer = new byte[4096];
            int read = stream.Read(buffer, 0, buffer.Length);
            return IsLikelyBinaryHeader(buffer.AsSpan(0, read));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when the bytes look like binary data. Text with a UTF-16/32 byte order mark, or
    /// UTF-16 without a BOM (every other byte zero), is not binary.
    /// </summary>
    public static bool IsLikelyBinaryHeader(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length == 0) return false;
        if (buffer.Length >= 2 && ((buffer[0] == 0xFF && buffer[1] == 0xFE) || (buffer[0] == 0xFE && buffer[1] == 0xFF)))
            return false;
        if (DetectUtf16WithoutBom(buffer) is not null) return false;
        return buffer.IndexOf((byte)0) >= 0;
    }

    /// <summary>Recognises UTF-16 text saved without a byte order mark (common for PowerShell captures).</summary>
    public static Encoding? DetectUtf16WithoutBom(ReadOnlySpan<byte> buffer)
    {
        int pairs = buffer.Length / 2;
        if (pairs < 4) return null;
        int evenZero = 0, oddZero = 0;
        for (int i = 0; i < pairs; i++)
        {
            if (buffer[2 * i] == 0) evenZero++;
            if (buffer[2 * i + 1] == 0) oddZero++;
        }
        if (oddZero > pairs * 0.4 && evenZero < pairs * 0.05) return Encoding.Unicode;
        if (evenZero > pairs * 0.4 && oddZero < pairs * 0.05) return Encoding.BigEndianUnicode;
        return null;
    }

    private static string[] ReadAllLinesDetectingEncoding(string filePath)
    {
        byte[] head = new byte[4096];
        int read;
        using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            read = stream.Read(head, 0, head.Length);
        var utf16 = DetectUtf16WithoutBom(head.AsSpan(0, read));
        return utf16 is null ? File.ReadAllLines(filePath) : File.ReadAllLines(filePath, utf16);
    }

    public const string NoRecognisableContentNote =
        "no recognisable network device output (expected show running-config, show version, show cdp/lldp neighbors or similar)";

    public ParsedBackup ParseFile(string filePath, string[]? mgmtIpOrder = null)
    {
        mgmtIpOrder ??= new[] { "mgmt", "vlan", "loopback" };
        var name = Path.GetFileName(filePath);
        var backup = new ParsedBackup { SourceDescription = $"Backup {name}", SourceName = name };

        try
        {
            var info = new FileInfo(filePath);
            if (info.Length == 0)
            {
                backup.ParsingNotes.Add($"Skipped '{name}': the file is empty.");
                return backup;
            }
            if (info.Length > MaxBackupFileBytes)
            {
                backup.ParsingWarnings.Add($"Skipped oversized file '{name}' ({info.Length / (1024 * 1024)} MB). The limit is {MaxBackupFileBytes / (1024 * 1024)} MB.");
                return backup;
            }
            if (IsLikelyBinaryFile(filePath))
            {
                backup.ParsingNotes.Add($"Skipped '{name}': it is a binary file, not a text capture.");
                return backup;
            }

            var lines = ReadAllLinesDetectingEncoding(filePath);
            ParseLines(lines, backup, filePath, mgmtIpOrder, $"backup '{name}'");
        }
        catch (Exception ex)
        {
            backup.ParsingErrors.Add($"Could not read backup '{name}': {ex.Message}");
        }

        return backup;
    }

    private void ParseLines(string[] lines, ParsedBackup backup, string identifier, string[] mgmtIpOrder, string what)
    {
        var sections = SplitIntoSections(lines, out var promptHost, out var configHost);

        foreach (var section in sections)
        {
            ParseSection(section, backup, identifier);
        }

        DetermineManagementIp(backup, mgmtIpOrder);
        LinkPortChannels(backup);

        ApplyHostnameFallbacks(backup, identifier, promptHost, configHost);

        if (string.IsNullOrWhiteSpace(backup.Hostname))
        {
            if (HasDeviceEvidence(backup))
                backup.ParsingWarnings.Add($"No valid hostname detected in {what}. Its data was not added to the diagram.");
            else
                backup.ParsingNotes.Add($"Skipped {what}: {NoRecognisableContentNote}.");
        }
    }

    private static bool HasDeviceEvidence(ParsedBackup backup) =>
        backup.Interfaces.Count > 0 ||
        backup.Neighbors.Count > 0 ||
        backup.PortChannels.Count > 0 ||
        !string.IsNullOrEmpty(backup.Model) ||
        !string.IsNullOrEmpty(backup.SerialNumber) ||
        !string.IsNullOrEmpty(backup.SoftwareVersion) ||
        !string.IsNullOrEmpty(backup.ManagementIp);

    public ParsedBackup ParseText(string text, string identifier = "live_session", string[]? mgmtIpOrder = null)
    {
        mgmtIpOrder ??= new[] { "mgmt", "vlan", "loopback" };
        var name = Path.GetFileName(identifier);
        var backup = new ParsedBackup { SourceDescription = $"Capture {name}", SourceName = name };

        try
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                backup.ParsingNotes.Add($"Skipped '{name}': the capture is empty.");
                return backup;
            }
            var lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            ParseLines(lines, backup, identifier, mgmtIpOrder, $"'{name}'");
        }
        catch (Exception ex)
        {
            backup.ParsingErrors.Add($"Error parsing text session '{identifier}': {ex.Message}");
        }

        return backup;
    }

    private void ApplyHostnameFallbacks(ParsedBackup backup, string identifier, string? promptHost, string? configHost)
    {
        if (string.IsNullOrEmpty(backup.Hostname) ||
            !IsValidCiscoDeviceId(backup.Hostname) ||
            backup.Hostname.Equals("cisco", StringComparison.OrdinalIgnoreCase) ||
            backup.Hostname.Equals("switch", StringComparison.OrdinalIgnoreCase) ||
            backup.Hostname.Equals("router", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrEmpty(configHost) &&
                !configHost.Equals("cisco", StringComparison.OrdinalIgnoreCase) &&
                !configHost.Equals("switch", StringComparison.OrdinalIgnoreCase) &&
                !configHost.Equals("router", StringComparison.OrdinalIgnoreCase))
            {
                backup.Hostname = configHost;
            }
            else if (!string.IsNullOrEmpty(promptHost) &&
                     !promptHost.Equals("cisco", StringComparison.OrdinalIgnoreCase) &&
                     !promptHost.Equals("switch", StringComparison.OrdinalIgnoreCase) &&
                     !promptHost.Equals("router", StringComparison.OrdinalIgnoreCase))
            {
                backup.Hostname = promptHost;
            }
            else
            {
                var fname = Path.GetFileNameWithoutExtension(identifier);
                var m = HostnameFromFilenameRegex().Match(fname);
                // A file name alone is not evidence of a device: notes.txt must not become device "notes".
                if (HasDeviceEvidence(backup) && m.Success && !string.IsNullOrWhiteSpace(m.Groups[1].Value) &&
                    !m.Groups[1].Value.Equals("cisco", StringComparison.OrdinalIgnoreCase) &&
                    !m.Groups[1].Value.Equals("switch", StringComparison.OrdinalIgnoreCase) &&
                    !m.Groups[1].Value.Equals("router", StringComparison.OrdinalIgnoreCase))
                {
                    backup.Hostname = m.Groups[1].Value.Replace('=', '-');
                }
                else if (!string.IsNullOrEmpty(backup.ManagementIp))
                {
                    backup.Hostname = backup.ManagementIp;
                }
                else if (backup.Neighbors.Count > 0 || backup.Interfaces.Count > 0)
                {
                    var cleanName = NonHostCharsRegex().Replace(fname, "_").Trim('_');
                    if (!string.IsNullOrEmpty(cleanName) &&
                        !cleanName.Equals("cisco", StringComparison.OrdinalIgnoreCase) &&
                        !cleanName.Equals("switch", StringComparison.OrdinalIgnoreCase))
                    {
                        backup.Hostname = cleanName;
                    }
                }
            }
        }
    }

    private void DetermineManagementIp(ParsedBackup backup, string[] order)
    {
        var interfaces = backup.Interfaces.Where(i => !string.IsNullOrEmpty(i.IpAddress)).ToList();
        foreach (var prefix in order)
        {
            foreach (var intf in interfaces)
            {
                if (intf.Name.Contains(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    backup.ManagementIp = intf.IpAddress;
                    return;
                }
            }
        }

        if (string.IsNullOrEmpty(backup.ManagementIp) && interfaces.Any())
        {
            backup.ManagementIp = interfaces.First().IpAddress;
        }
    }

    private void LinkPortChannels(ParsedBackup backup)
    {
        foreach (var intf in backup.Interfaces)
        {
            if (!string.IsNullOrEmpty(intf.ChannelGroupId))
            {
                var pc = backup.PortChannels.FirstOrDefault(p => p.Id == intf.ChannelGroupId);
                if (pc == null)
                {
                    pc = new ParsedPortChannel { Id = intf.ChannelGroupId, Mode = intf.ChannelGroupMode };
                    backup.PortChannels.Add(pc);
                }
                if (!pc.MemberPorts.Contains(intf.Name))
                {
                    pc.MemberPorts.Add(intf.Name);
                }
                // Mode might be extracted from interface if not present in PC
                if (string.IsNullOrEmpty(pc.Mode)) pc.Mode = intf.ChannelGroupMode;
            }
        }
    }

    private List<Section> SplitIntoSections(string[] lines, out string? promptHost, out string? configHost)
    {
        var sections = new List<Section>();
        Section? current = null;
        promptHost = null;
        configHost = null;

        for (int i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i];
            if (string.IsNullOrWhiteSpace(rawLine)) continue;

            // Strip ANSI escapes, terminal backspaces, invalid XML control characters, and CR artifacts common in terminal/PuTTY/MobaXterm logs
            var line = TerminalTextSanitizer.CleanTerminalArtifacts(rawLine).TrimEnd('\r');
            if (line.StartsWith("=~=~", StringComparison.Ordinal) && PuTTYHeaderRegex().IsMatch(line)) continue;

            // Extract hostname from config statements (e.g. "hostname SW1", "Switch(config)# hostname SW1", "set hostname "SW1"")
            if (line.Contains("hostname", StringComparison.OrdinalIgnoreCase))
            {
                var cfgHostMatch = ConfigHostnameRegex().Match(line);
                if (cfgHostMatch.Success)
                {
                    var cand = cfgHostMatch.Groups[1].Value.Trim(' ', '"', '\'', ';');
                    if (string.IsNullOrEmpty(configHost) &&
                        IsValidCiscoDeviceId(cand) &&
                        !cand.Equals("Switch", StringComparison.OrdinalIgnoreCase) &&
                        !cand.Equals("Router", StringComparison.OrdinalIgnoreCase) &&
                        !cand.Equals("cisco", StringComparison.OrdinalIgnoreCase))
                    {
                        configHost = cand;
                    }
                }
            }

            // Extract hostname from CLI prompt (e.g. "SW1#", "SITE-ACCESS-SW18#", "APACC3.E551.8FA0>")
            if (line.IndexOf('#') >= 0 || line.IndexOf('>') >= 0)
            {
                var pMatch = CliPromptRegex().Match(line);
                if (pMatch.Success)
                {
                    var cand = pMatch.Groups[1].Value.Trim();
                    if (IsValidCiscoDeviceId(cand) &&
                        !cand.Equals("Switch", StringComparison.OrdinalIgnoreCase) &&
                        !cand.Equals("Router", StringComparison.OrdinalIgnoreCase) &&
                        !cand.Equals("cisco", StringComparison.OrdinalIgnoreCase))
                    {
                        promptHost = cand;
                    }
                }
            }

            // Match custom headers
            var customMatch = line.StartsWith("Command:", StringComparison.OrdinalIgnoreCase)
                ? CustomCommandRegex().Match(line)
                : Match.Empty;
            // Match CLI prompts or bare commands like "SW1#sh run", "sh run", "show cdp nei"
            var cliMatch = line.Contains("sh", StringComparison.OrdinalIgnoreCase)
                ? CliPromptAndCommandRegex().Match(line)
                : Match.Empty;

            if (customMatch.Success || cliMatch.Success)
            {
                if (current != null) sections.Add(current);
                var cmdText = customMatch.Success ? customMatch.Groups[1].Value : cliMatch.Groups[1].Value;
                var cmd = NormalizeCommand(cmdText);
                current = new Section { Command = cmd };
            }
            else if (current != null)
            {
                // Skip the equal signs separators
                if (!line.StartsWith("==========") && !line.StartsWith("----------"))
                {
                    current.Lines.Add(new LineInfo { Text = line, LineNumber = i + 1 });
                }
            }
            else
            {
                // Auto-detect raw config dumps (no "show run" command at top, e.g. from copy run tftp, .conf, .cfg)
                if (IsRawConfigStartLine(line))
                {
                    current = new Section { Command = "show running-config" };
                    current.Lines.Add(new LineInfo { Text = line, LineNumber = i + 1 });
                }
            }
        }
        if (current != null) sections.Add(current);

        return sections;
    }

    private static string NormalizeCommand(string cmdText)
    {
        var cmd = cmdText.Trim().ToLowerInvariant();
        if (cmd.StartsWith("sh ")) cmd = "show " + cmd.Substring(3).Trim();

        if (cmd.StartsWith("show run") || cmd.StartsWith("show config") || cmd.StartsWith("show running"))
            return "show running-config";
        if (cmd.StartsWith("show ver"))
            return "show version";
        if (cmd.StartsWith("show inv"))
            return "show inventory";
        if (cmd.StartsWith("show int") && (cmd.Contains("status") || cmd.Contains("stat")))
            return "show interfaces status";
        if (ShowCdpDetailCmdRegex().IsMatch(cmd))
            return "show cdp neighbors detail";
        if (ShowLldpDetailCmdRegex().IsMatch(cmd))
            return "show lldp neighbors detail";
        if (ShowCdpCmdRegex().IsMatch(cmd))
            return "show cdp neighbors";
        if (ShowLldpCmdRegex().IsMatch(cmd))
            return "show lldp neighbors";
        if (cmd.StartsWith("show etherchannel") || cmd.StartsWith("show ether-channel") || cmd.StartsWith("show ether"))
            return "show etherchannel summary";
        if (cmd.StartsWith("show ip int") || cmd.StartsWith("show ip interface"))
            return "show ip interface brief";

        return cmd;
    }

    private static bool IsRawConfigStartLine(string line)
    {
        var trimmed = line.Trim();
        return trimmed.StartsWith("Building configuration", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("Current configuration", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("! Last configuration change", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("version 1", StringComparison.OrdinalIgnoreCase) ||
               (trimmed.StartsWith("hostname ", StringComparison.OrdinalIgnoreCase) && !trimmed.Contains(':')) ||
               trimmed.StartsWith("service timestamps", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("service password", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("config system global", StringComparison.OrdinalIgnoreCase);
    }

    private void ParseSection(Section section, ParsedBackup backup, string filePath)
    {
        if (section.Command.StartsWith("show version")) ParseShowVersion(section, backup, filePath);
        else if (section.Command.StartsWith("show inventory")) ParseShowInventory(section, backup, filePath);
        else if (section.Command.StartsWith("show interfaces status")) ParseShowInterfacesStatus(section, backup, filePath);
        else if (section.Command.StartsWith("show running-config")) ParseShowRunningConfig(section, backup, filePath);
        else if (section.Command.StartsWith("show cdp neighbors detail")) ParseShowCdpNeighborsDetail(section, backup, filePath);
        else if (section.Command.StartsWith("show cdp neighbors")) ParseShowCdpNeighbors(section, backup, filePath);
        else if (section.Command.StartsWith("show lldp neighbors detail")) ParseShowLldpNeighborsDetail(section, backup, filePath);
        else if (section.Command.StartsWith("show lldp neighbors")) ParseShowLldpNeighbors(section, backup, filePath);
        else if (section.Command.StartsWith("show etherchannel summary")) ParseShowEtherchannelSummary(section, backup, filePath);
        else if (section.Command.StartsWith("show ip interface brief")) ParseShowIpInterfaceBrief(section, backup, filePath);
    }

    private void ParseShowVersion(Section section, ParsedBackup backup, string filePath)
    {
        foreach (var line in section.Lines)
        {
            var text = line.Text;
            var verMatch = SoftwareVersionRegex().Match(text);
            if (verMatch.Success && string.IsNullOrEmpty(backup.SoftwareVersion))
                backup.SoftwareVersion = verMatch.Groups[1].Value;

            var hwMatch = HardwareProcessorRegex().Match(text);
            if (hwMatch.Success && string.IsNullOrEmpty(backup.Model))
                backup.Model = hwMatch.Groups[1].Value;
        }
    }

    private void ParseShowInventory(Section section, ParsedBackup backup, string filePath)
    {
        for (int i = 0; i < section.Lines.Count; i++)
        {
            var text = section.Lines[i].Text;
            var nameMatch = InventoryNameDescrRegex().Match(text);
            if (nameMatch.Success)
            {
                var name = nameMatch.Groups[1].Value.Trim();
                var descr = nameMatch.Groups[2].Value.Trim();
                if (InventoryPortPrefixRegex().IsMatch(name))
                {
                    var normIntf = NormalizeInterfaceName(name);
                    string transceiverInfo = descr;
                    if (i + 1 < section.Lines.Count)
                    {
                        var nextText = section.Lines[i + 1].Text;
                        var transPidMatch = InventoryPidRegex().Match(nextText);
                        if (transPidMatch.Success)
                        {
                            transceiverInfo = $"{descr} ({transPidMatch.Groups[1].Value})";
                        }
                    }
                    backup.InterfaceTransceivers[normIntf] = transceiverInfo;
                    backup.InterfaceTransceivers[PortKey.FormatShort(name)] = transceiverInfo;
                    backup.InterfaceTransceivers[name] = transceiverInfo;
                }
            }

            var pidMatch = InventoryPidRegex().Match(text);
            if (pidMatch.Success && string.IsNullOrEmpty(backup.Model)) backup.Model = pidMatch.Groups[1].Value;

            var snMatch = InventorySnRegex().Match(text);
            if (snMatch.Success && string.IsNullOrEmpty(backup.SerialNumber)) backup.SerialNumber = snMatch.Groups[1].Value;
        }
    }

    private void ParseShowInterfacesStatus(Section section, ParsedBackup backup, string filePath)
    {
        foreach (var line in section.Lines)
        {
            var text = line.Text.Trim();
            if (text.StartsWith("Port ", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("---") ||
                text.StartsWith("==="))
                continue;

            var match = InterfaceStatusRegex().Match(text);
            if (match.Success)
            {
                var port = match.Groups[1].Value;
                var mediaType = match.Groups[3].Value;
                var norm = NormalizeInterfaceName(port);
                if (!backup.InterfaceTransceivers.ContainsKey(norm))
                {
                    backup.InterfaceTransceivers[norm] = mediaType;
                    backup.InterfaceTransceivers[PortKey.FormatShort(port)] = mediaType;
                    backup.InterfaceTransceivers[port] = mediaType;
                }
            }
        }
    }

    private void ParseShowRunningConfig(Section section, ParsedBackup backup, string filePath)
    {
        ParsedInterface? currentIntf = null;

        for (int i = 0; i < section.Lines.Count; i++)
        {
            var lineInfo = section.Lines[i];
            var text = lineInfo.Text.Trim();
            if (string.IsNullOrEmpty(text)) continue;

            if (string.IsNullOrEmpty(backup.Model))
            {
                if (text.Contains("/ RCBS", StringComparison.OrdinalIgnoreCase) || text.Contains("CBS350", StringComparison.OrdinalIgnoreCase) || text.Contains("RCBS3.0", StringComparison.OrdinalIgnoreCase))
                {
                    backup.Model = "CBS350";
                }
                else if (text.StartsWith("#config-version=", StringComparison.OrdinalIgnoreCase))
                {
                    var ver = text.Substring(16).Split(new[] { ':', '-' })[0];
                    if (!string.IsNullOrWhiteSpace(ver)) backup.Model = ver;
                }
            }
            if (text.StartsWith("set alias ", StringComparison.OrdinalIgnoreCase))
            {
                var alias = text.Substring(10).Trim(' ', '"', '\'', ';');
                if (alias.Contains("FortiGate", StringComparison.OrdinalIgnoreCase) || alias.StartsWith("FG", StringComparison.OrdinalIgnoreCase))
                {
                    backup.Model = alias;
                }
            }

            if (text.StartsWith("hostname ", StringComparison.OrdinalIgnoreCase))
            {
                var cand = text.Substring(9).Trim(' ', '"', '\'', '\r', '\n', ';', ':');
                if (IsValidCiscoDeviceId(cand))
                {
                    backup.Hostname = cand;
                }
            }
            else if (text.StartsWith("set hostname ", StringComparison.OrdinalIgnoreCase))
            {
                var cand = text.Substring(13).Trim(' ', '"', '\'', '\r', '\n', ';');
                if (string.IsNullOrEmpty(backup.Hostname) && IsValidCiscoDeviceId(cand))
                {
                    backup.Hostname = cand;
                }
            }
            else if (text.StartsWith("interface ", StringComparison.OrdinalIgnoreCase))
            {
                currentIntf = new ParsedInterface { Name = NormalizeInterfaceName(text.Substring(10).Trim()) };
                backup.Interfaces.Add(currentIntf);
            }
            else if (currentIntf != null && (lineInfo.Text.StartsWith(' ') || lineInfo.Text.StartsWith('\t')))
            {
                // inside interface block
                if (text.StartsWith("description ", StringComparison.OrdinalIgnoreCase))
                    currentIntf.Description = text.Substring(12).Trim();
                else if (text.StartsWith("shutdown", StringComparison.OrdinalIgnoreCase))
                    currentIntf.IsShutdown = true;
                else if (text.StartsWith("switchport mode ", StringComparison.OrdinalIgnoreCase))
                    currentIntf.Mode = text.Substring(16).Trim();
                else if (text.StartsWith("switchport access vlan ", StringComparison.OrdinalIgnoreCase))
                    currentIntf.Vlans = text.Substring(23).Trim();
                else if (text.StartsWith("switchport trunk allowed vlan ", StringComparison.OrdinalIgnoreCase))
                    currentIntf.Vlans = text.Substring(30).Trim();
                else if (text.StartsWith("channel-group ", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = text.Split(' ');
                    if (parts.Length >= 2) currentIntf.ChannelGroupId = parts[1];
                    if (parts.Length >= 4 && parts[2].Equals("mode", StringComparison.OrdinalIgnoreCase))
                        currentIntf.ChannelGroupMode = parts[3];
                }
                else if (text.StartsWith("ip address ", StringComparison.OrdinalIgnoreCase) && !text.Contains("no ip address"))
                {
                    var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    // "ip address dhcp" and "ip address negotiated" are not addresses; NX-OS writes 10.1.1.1/24.
                    if (parts.Length >= 3 && TryCleanIpv4(parts[2]) is { } ip) currentIntf.IpAddress = ip;
                }
                else if (text.StartsWith("speed ", StringComparison.OrdinalIgnoreCase))
                    currentIntf.Speed = text.Substring(6).Trim();
                else if (text.StartsWith("duplex ", StringComparison.OrdinalIgnoreCase))
                    currentIntf.Duplex = text.Substring(7).Trim();
                else
                {
                    backup.UnparsedLineCount++;
                    _unparsedLogger(filePath, lineInfo.LineNumber, lineInfo.Text);
                }
            }
            else
            {
                currentIntf = null; // exit interface block
            }
        }
    }

    /// <summary>Returns the address without a "/prefix" mask, or null when the text is not an IPv4 address.</summary>
    public static string? TryCleanIpv4(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        int slash = v.IndexOf('/');
        if (slash > 0) v = v[..slash];
        return System.Net.IPAddress.TryParse(v, out var addr) && addr.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
               v.Count(c => c == '.') == 3
            ? v
            : null;
    }

    /// <summary>
    /// CDP often appends the serial or model to the device ID, e.g. SW1(FOC1234ABCD). Keep just the name.
    /// </summary>
    public static string StripSerialSuffix(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return string.Empty;
        var d = deviceId.Trim();
        int paren = d.IndexOf('(');
        return paren > 0 && d.EndsWith(')') ? d[..paren].Trim() : d;
    }

    /// <summary>
    /// Port names from non-Cisco or older platforms (ge-0/0/1, 1/1/1, port12, ethernet1/1).
    /// They are kept as-is instead of dropping the neighbour.
    /// </summary>
    public static bool IsGenericInterface(string? port)
    {
        if (string.IsNullOrWhiteSpace(port)) return false;
        return GenericInterfaceRegex().IsMatch(port.Trim());
    }

    [GeneratedRegex(@"^(?:[A-Za-z]{1,16}-?\d+(?:[/:.\-]\d+)*|\d+(?:[/:.]\d+)+)$", RegexOptions.CultureInvariant)]
    private static partial Regex GenericInterfaceRegex();

    public static readonly HashSet<string> InvalidHostKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "NAME:", "NAME", "PID", "PID:", "SN", "SN:", "DESCR", "DESCR:", "VID", "VID:",
        "Power", "Supply", "PS1", "PS2", "PS3", "Status", "States", "Model", "Type",
        "Capacity", "Fan", "Total", "System", "Module", "Voltage", "Current", "mV",
        "Threshold", "Temperature", "Sensor", "SUCCEEDED", "UCCEEDED", "FAILED", "ERROR", "WARNING",
        "INFO", "Configured", "Console", "Line", "Vlan", "VLAN", "Interface", "IP", "MAC",
        "Address", "Speed", "Duplex", "Unknown", "na", "n/a", "none", "switch", "core",
        "B", "D", "TP", "Port", "GE", "GigabitEthernet", "TenGigabitEthernet", "FastEthernet", "Ethernet",
        "configure", "telephone;", "Repeater;", "Other", "Bridge;", "Router;", "Wlan", "DOCSIS", "Device"
    };

    public static bool IsValidCiscoDeviceId(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        string d = deviceId.Trim();
        if (d.Length < 2 || d.Length > 64) return false;
        if (d.Contains(':') || d.Contains('"') || d.Contains('\'') || d.Contains('=')) return false;
        if (d.IndexOfAny(new[] { '*', '\\', '/', '^', '$', '?', '[', ']', '(', ')' }) >= 0) return false;
        if (int.TryParse(d, out _)) return false;
        if (InvalidHostKeywords.Contains(d)) return false;
        if (IsMacAddress(d)) return false;
        if (d.Contains("SUCCEED", StringComparison.OrdinalIgnoreCase) || d.Contains("CCEEDED", StringComparison.OrdinalIgnoreCase)) return false;
        if (d.StartsWith("config", StringComparison.OrdinalIgnoreCase)) return false;
        if (InterfaceNameAsDeviceRegex().IsMatch(d)) return false;
        return true;
    }

    public static bool IsValidCiscoInterface(string? port)
    {
        if (string.IsNullOrWhiteSpace(port)) return false;
        string p = port.Trim();
        if (p.Length < 2) return false;
        if (p.EndsWith(':') || p.Contains('"') || p.Contains('\'') || p.Contains('=')) return false;
        if (p.Equals("-", StringComparison.OrdinalIgnoreCase) ||
            p.Equals("none", StringComparison.OrdinalIgnoreCase) ||
            p.Equals("configure", StringComparison.OrdinalIgnoreCase) ||
            p.Contains(";") ||
            p.Contains("Repeater") ||
            p.Contains("telephone") ||
            p.Contains("Other")) return false;

        return p.StartsWith("Gi", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Fa", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Te", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Tw", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Fo", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Hu", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Eth", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Po", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("mgmt", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Lo", StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith("Port", StringComparison.OrdinalIgnoreCase);
    }

    private void ParseShowCdpNeighborsDetail(Section section, ParsedBackup backup, string filePath)
    {
        ParsedNeighbor? current = null;
        for (int i = 0; i < section.Lines.Count; i++)
        {
            var lineInfo = section.Lines[i];
            var text = lineInfo.Text.Trim();

            if (text.StartsWith("Device ID: ", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Device-ID: ", StringComparison.OrdinalIgnoreCase))
            {
                if (current != null)
                {
                    AddNeighbor(backup, current);
                }
                string devId = StripSerialSuffix(text.Substring(text.IndexOf(':') + 1).Trim());
                current = new ParsedNeighbor { Protocol = "CDP", RemoteHostname = devId };
            }
            else if (current != null)
            {
                if (text.StartsWith("IP address: ", StringComparison.OrdinalIgnoreCase))
                    current.RemoteIp = text.Substring(12).Trim();
                else if (text.StartsWith("IPv4 Address: ", StringComparison.OrdinalIgnoreCase))
                    current.RemoteIp = text.Substring(14).Trim();
                else if (CdpIpPlainRegex().Match(text) is { Success: true } ipPlainMatch)
                {
                    current.RemoteIp = ipPlainMatch.Groups[1].Value.Trim();
                }
                else if (CdpIpAddressRegex().Match(text) is { Success: true } ipAddrMatch)
                {
                    current.RemoteIp = ipAddrMatch.Groups[1].Value.Trim();
                }
                else if (text.StartsWith("Platform: ", StringComparison.OrdinalIgnoreCase))
                {
                    var match = CdpPlatformCapsRegex().Match(text);
                    if (match.Success)
                    {
                        current.Platform = match.Groups[1].Value.Trim();
                        current.Capabilities = match.Groups[2].Value.Trim();
                    }
                    else
                    {
                        current.Platform = text.Substring(10).Trim();
                    }
                }
                else if (text.StartsWith("Capabilities: ", StringComparison.OrdinalIgnoreCase))
                {
                    current.Capabilities = text.Substring(14).Trim();
                }
                else if (text.StartsWith("SysName: ", StringComparison.OrdinalIgnoreCase))
                {
                    var sname = text.Substring(9).Trim();
                    if (!string.IsNullOrEmpty(sname) && (!IsValidCiscoDeviceId(current.RemoteHostname) || IsMacAddress(current.RemoteHostname)))
                    {
                        current.RemoteHostname = sname;
                    }
                }
                else if (text.StartsWith("Interface: "))
                {
                    var match = CdpInterfaceRegex().Match(text);
                    if (match.Success)
                    {
                        current.LocalPort = NormalizeInterfaceName(match.Groups[1].Value.Trim());
                        current.RemotePort = NormalizeInterfaceName(match.Groups[2].Value.Trim());
                    }
                    else
                    {
                        backup.UnparsedLineCount++;
                        _unparsedLogger(filePath, lineInfo.LineNumber, lineInfo.Text);
                    }
                }
                else
                {
                    // Ignore empty lines and known safe noise
                    if (!string.IsNullOrEmpty(text) && !text.StartsWith("Holdtime") && !text.StartsWith("Version") && !text.StartsWith("Cisco IOS") && !text.StartsWith("Technical") && !text.StartsWith("Copyright") && !text.StartsWith("Compiled") && !text.StartsWith("advertisement") && !text.StartsWith("Peer Source") && !text.StartsWith("VTP") && !text.StartsWith("Native VLAN") && !text.StartsWith("Duplex") && !text.StartsWith("Management address") && !text.StartsWith("Total cdp"))
                    {
                        backup.UnparsedLineCount++;
                        _unparsedLogger(filePath, lineInfo.LineNumber, lineInfo.Text);
                    }
                }
            }
        }
        if (current != null)
        {
            AddNeighbor(backup, current);
        }
    }

    private void ParseShowCdpNeighbors(Section section, ParsedBackup backup, string filePath)
    {
        string? pendingHost = null;

        // Support CBS350 / Small Business CDP table
        bool isSmallBizCdp = false;
        Match[]? sbColumns = null;
        string[]? sbCells = null;
        bool sbPlatformWrapped = false;

        void FinishSbRow()
        {
            if (sbCells == null || !IsValidCiscoDeviceId(sbCells[0]) ||
                !IsValidCiscoInterface(sbCells[1]) || !IsValidCiscoInterface(sbCells[6])) return;

            var neighbor = new ParsedNeighbor
            {
                Protocol = "CDP",
                RemoteHostname = sbCells[0],
                LocalPort = NormalizeInterfaceName(sbCells[1]),
                RemotePort = NormalizeInterfaceName(sbCells[6]),
                Platform = sbCells[5]
            };
            AddNeighbor(backup, neighbor);
        }

        for (int i = 0; i < section.Lines.Count; i++)
        {
            var text = section.Lines[i].Text.Trim();
            if (string.IsNullOrEmpty(text) ||
                text.StartsWith("Capability", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Device ID", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Total ", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("(") ||
                text.StartsWith("%") ||
                text.StartsWith("---") ||
                text.StartsWith("==="))
            {
                if (SmallBizCdpHeaderRegex().IsMatch(text))
                {
                    isSmallBizCdp = true;
                }
                if (isSmallBizCdp && sbColumns == null && SmallBizCdpSeparatorRegex().IsMatch(text))
                {
                    sbColumns = DashedColumnRegex().Matches(text).Cast<Match>().ToArray();
                }
                continue;
            }

            if (isSmallBizCdp && sbColumns != null)
            {
                var rawLine = section.Lines[i].Text;
                var parts = sbColumns.Select(c => rawLine.Length <= c.Index ? "" :
                    rawLine.Substring(c.Index, Math.Min(c.Length, rawLine.Length - c.Index)).Trim()).ToArray();
                bool startsRow = parts.Length > 6 && IsValidCiscoInterface(parts[1]) &&
                    int.TryParse(parts[2], out _) && int.TryParse(parts[3], out _);
                if (startsRow)
                {
                    FinishSbRow();
                    sbCells = parts;
                    sbPlatformWrapped = parts[5].Length == sbColumns[5].Length;
                }
                else if (sbCells != null && parts.Length > 6 && parts[1].Length == 0 && parts[2].Length == 0 && parts[3].Length == 0)
                {
                    sbCells[0] += parts[0];
                    sbCells[6] += parts[6];
                    if (parts[5].Length > 0)
                    {
                        sbCells[5] += sbPlatformWrapped || sbCells[5].Length == 0 ? parts[5] : " " + parts[5];
                        sbPlatformWrapped = parts[5].Length == sbColumns[5].Length;
                    }
                }
                continue;
            }

            var matchIndented = !string.IsNullOrEmpty(pendingHost) ? CdpIndentedNeighborRegex().Match(text) : Match.Empty;
            if (matchIndented.Success && !string.IsNullOrEmpty(pendingHost))
            {
                var localPort = NormalizeInterfaceName(matchIndented.Groups[1].Value.Trim());
                var platform = matchIndented.Groups[4].Value.Trim();
                var remotePort = NormalizeInterfaceName(matchIndented.Groups[5].Value.Trim());

                if (pendingHost.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) || platform.Contains("Phone", StringComparison.OrdinalIgnoreCase))
                {
                    if (remotePort == "1" || remotePort.StartsWith("P1", StringComparison.OrdinalIgnoreCase))
                        remotePort = "Port 1";
                    if (platform.Equals("Port", StringComparison.OrdinalIgnoreCase))
                        platform = "IP Phone";
                }

                var neighbor = new ParsedNeighbor
                {
                    Protocol = "CDP",
                    RemoteHostname = pendingHost,
                    LocalPort = localPort,
                    RemotePort = remotePort,
                    Platform = platform
                };
                AddNeighbor(backup, neighbor);
                pendingHost = null;
                continue;
            }

            var matchSingle = CdpSingleLineNeighborRegex().Match(text);
            if (matchSingle.Success)
            {
                var host = matchSingle.Groups[1].Value.Trim();
                var localPort = NormalizeInterfaceName(matchSingle.Groups[2].Value.Trim());
                var platform = matchSingle.Groups[5].Value.Trim();
                var remotePort = NormalizeInterfaceName(matchSingle.Groups[6].Value.Trim());

                if (host.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) || platform.Contains("Phone", StringComparison.OrdinalIgnoreCase))
                {
                    if (remotePort == "1" || remotePort.StartsWith("P1", StringComparison.OrdinalIgnoreCase))
                        remotePort = "Port 1";
                    if (platform.Equals("Port", StringComparison.OrdinalIgnoreCase))
                        platform = "IP Phone";
                }

                var neighbor = new ParsedNeighbor
                {
                    Protocol = "CDP",
                    RemoteHostname = host,
                    LocalPort = localPort,
                    RemotePort = remotePort,
                    Platform = platform
                };
                AddNeighbor(backup, neighbor);
                pendingHost = null;
                continue;
            }

            if (!text.Contains(" ") && text.Length > 2)
            {
                pendingHost = text;
            }
        }

        if (isSmallBizCdp)
        {
            FinishSbRow();
        }
    }

    private void ParseShowLldpNeighborsDetail(Section section, ParsedBackup backup, string filePath)
    {
        ParsedNeighbor? current = null;
        string? candidateChassisId = null;

        for (int i = 0; i < section.Lines.Count; i++)
        {
            var lineInfo = section.Lines[i];
            var text = lineInfo.Text.Trim();

            if (text.StartsWith("Local Intf:", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Local Interface:", StringComparison.OrdinalIgnoreCase))
            {
                if (current != null)
                {
                    if (string.IsNullOrEmpty(current.RemoteHostname) && !string.IsNullOrEmpty(candidateChassisId) && !IsMacAddress(candidateChassisId))
                    {
                        current.RemoteHostname = candidateChassisId;
                    }
                    AddNeighbor(backup, current);
                }
                current = new ParsedNeighbor { Protocol = "LLDP", LocalPort = NormalizeInterfaceName(text.Substring(12).Trim()) };
                candidateChassisId = null;
            }
            else if (current != null)
            {
                if (text.StartsWith("Chassis id: "))
                {
                    var cid = text.Substring(12).Trim();
                    if (!cid.Equals("- not advertised", StringComparison.OrdinalIgnoreCase))
                        candidateChassisId = cid;
                }
                else if (text.StartsWith("System Name: "))
                {
                    var sname = text.Substring(13).Trim();
                    if (!sname.Equals("- not advertised", StringComparison.OrdinalIgnoreCase))
                        current.RemoteHostname = sname;
                }
                else if (text.StartsWith("Port id: "))
                {
                    var pid = text.Substring(9).Trim();
                    if (!pid.Equals("- not advertised", StringComparison.OrdinalIgnoreCase))
                        current.RemotePort = NormalizeInterfaceName(pid);
                }
                else if (text.StartsWith("System Description:", StringComparison.OrdinalIgnoreCase))
                {
                    var sdesc = text.Length > 19 ? text.Substring(19).Trim(' ', ':') : "";
                    if (string.IsNullOrEmpty(sdesc) && i + 1 < section.Lines.Count)
                    {
                        var nextLine = section.Lines[i + 1].Text.Trim();
                        if (!string.IsNullOrEmpty(nextLine) && !nextLine.Contains(':') && !nextLine.StartsWith("Time remaining", StringComparison.OrdinalIgnoreCase))
                        {
                            sdesc = nextLine;
                        }
                    }
                    if (!sdesc.Equals("- not advertised", StringComparison.OrdinalIgnoreCase))
                        current.Platform = sdesc;
                }
                else if (text.StartsWith("System Capabilities: "))
                {
                    var caps = text.Substring(21).Trim();
                    if (!caps.Equals("- not advertised", StringComparison.OrdinalIgnoreCase))
                        current.Capabilities = caps;
                }
                else if (text.StartsWith("Device type: "))
                {
                    if (text.Contains("Endpoint Class", StringComparison.OrdinalIgnoreCase))
                        current.Capabilities = "Endpoint Class";
                }
                else if (text.StartsWith("Management Address:") || text.StartsWith("IP: "))
                {
                    if (text.StartsWith("IP: "))
                    {
                        current.RemoteIp = text.Substring(4).Trim();
                    }
                    else if (i + 1 < section.Lines.Count)
                    {
                        var nextLine = section.Lines[i + 1].Text.Trim();
                        if (LeadingIpv4Regex().IsMatch(nextLine))
                            current.RemoteIp = nextLine;
                    }
                }
            }
        }
        if (current != null)
        {
            if (string.IsNullOrEmpty(current.RemoteHostname) && !string.IsNullOrEmpty(candidateChassisId) && !IsMacAddress(candidateChassisId))
            {
                current.RemoteHostname = candidateChassisId;
            }
            AddNeighbor(backup, current);
        }
    }

    private void ParseShowLldpNeighbors(Section section, ParsedBackup backup, string filePath)
    {
        ParsedNeighbor? lastNeighbor = null;

        for (int i = 0; i < section.Lines.Count; i++)
        {
            var text = section.Lines[i].Text.Trim();
            if (string.IsNullOrEmpty(text) ||
                text.StartsWith("Capability", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("System capability", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("B - Bridge", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("D - DOCSIS", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("TP - Two Ports", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Device ID", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Port ", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Total ", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("GigabitEthernet", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("GE ", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("|", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("<CR>", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("(") ||
                text.StartsWith("%") ||
                text.StartsWith("---") ||
                text.StartsWith("==="))
            {
                continue;
            }

            var matchConcat = LldpConcatNeighborRegex().Match(text);
            if (matchConcat.Success)
            {
                var host = matchConcat.Groups[1].Value.Trim().TrimEnd('.');
                var localPort = NormalizeInterfaceName(matchConcat.Groups[2].Value.Trim());
                var remotePort = NormalizeInterfaceName(matchConcat.Groups[5].Value.Trim());

                var neighbor = new ParsedNeighbor
                {
                    Protocol = "LLDP",
                    RemoteHostname = host,
                    LocalPort = localPort,
                    RemotePort = remotePort
                };
                AddNeighbor(backup, neighbor);
                lastNeighbor = neighbor;
                continue;
            }

            var parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 1 && text.Length <= 10 && lastNeighbor != null && !IsValidCiscoInterface(text))
            {
                // Continuation of wrapped System Name (e.g. GUAL + IGATE or DISTRIBUTION-SW35 + 0)
                lastNeighbor.RemoteHostname += text;
                continue;
            }

            if (parts.Length < 2) continue;

            // Check if Column 0 is a local port (CBS350 format: Port | Device ID | Port ID | System Name ...)
            if (IsValidCiscoInterface(parts[0]))
            {
                var localPort = NormalizeInterfaceName(parts[0]);
                var candidatePortId = parts.Length > 2 ? NormalizeInterfaceName(parts[2]) : "";
                string? remoteHost = null;

                // Look for System Name in parts[3]
                if (parts.Length >= 4)
                {
                    if (!LldpCapabilityTokenRegex().IsMatch(parts[3]) && IsValidCiscoDeviceId(parts[3]))
                    {
                        remoteHost = parts[3];
                    }
                }

                // If System Name wasn't set or valid, check parts[1] (Device ID)
                if (string.IsNullOrEmpty(remoteHost) && IsValidCiscoDeviceId(parts[1]))
                {
                    remoteHost = parts[1];
                }

                if (!string.IsNullOrEmpty(remoteHost))
                {
                    var neighbor = new ParsedNeighbor
                    {
                        Protocol = "LLDP",
                        RemoteHostname = remoteHost,
                        LocalPort = localPort,
                        RemotePort = IsValidCiscoInterface(candidatePortId) ? candidatePortId : ""
                    };
                    AddNeighbor(backup, neighbor);
                    lastNeighbor = neighbor;
                }
                continue;
            }

            if (parts.Length >= 5)
            {
                // Standard Cisco Catalyst format: RemoteHost | LocalPort | ... | RemotePort
                if (IsValidCiscoDeviceId(parts[0]) && IsValidCiscoInterface(parts[1]))
                {
                    var neighbor = new ParsedNeighbor
                    {
                        Protocol = "LLDP",
                        RemoteHostname = parts[0],
                        LocalPort = NormalizeInterfaceName(parts[1]),
                        RemotePort = IsValidCiscoInterface(parts[^1]) ? NormalizeInterfaceName(parts[^1]) : ""
                    };
                    AddNeighbor(backup, neighbor);
                    lastNeighbor = neighbor;
                }
            }
        }
    }

    public static bool IsMacAddress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var trimmed = value.Trim();
        if (trimmed.Length == 14) return CiscoMacRegex().IsMatch(trimmed);
        if (trimmed.Length == 17) return ColonDashMacRegex().IsMatch(trimmed);
        if (trimmed.Length == 12) return RawMacRegex().IsMatch(trimmed);
        return false;
    }

    public static bool IsClientEndpoint(string? host, string? remotePort, string? platform = null, string? capabilities = null)
    {
        if (string.IsNullOrWhiteSpace(host)) return true;
        var trimmedHost = host.Trim();

        // Host is raw MAC
        if (IsMacAddress(trimmedHost)) return true;

        // Remote port is a MAC address (e.g. LLDP learned MAC address on switch access port)
        if (IsMacAddress(remotePort)) return true;

        // CLI header noise / capability code lines / syslog prompts / wrapped fragments
        if (trimmedHost.StartsWith("(") ||
            trimmedHost.StartsWith("%") ||
            trimmedHost.StartsWith("---") ||
            trimmedHost.StartsWith("===") ||
            trimmedHost.Equals("Gig", StringComparison.OrdinalIgnoreCase) ||
            trimmedHost.Equals("Te", StringComparison.OrdinalIgnoreCase) ||
            trimmedHost.Equals("Twe", StringComparison.OrdinalIgnoreCase) ||
            trimmedHost.Equals("Fa", StringComparison.OrdinalIgnoreCase) ||
            trimmedHost.Equals("Eth", StringComparison.OrdinalIgnoreCase) ||
            trimmedHost.Equals("Total", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Hostname represents end-user client PCs, laptops, desktops, or workstations:
        // Examples: CORP-SITE-D0050, CORP-SITE-L0108, DESKTOP-7L19BN1
        if (ClientHostSuffixRegex().IsMatch(trimmedHost) ||
            ClientHostFullRegex().IsMatch(trimmedHost))
        {
            return true;
        }

        // LLDP-MED endpoint class check
        if (!string.IsNullOrEmpty(platform) && platform.Contains("Endpoint Class", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (!string.IsNullOrEmpty(capabilities) && capabilities.Contains("Endpoint Class", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static bool IsPrefixOrTruncatedMatch(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        var normA = HostKey.Of(a);
        var normB = HostKey.Of(b);
        if (normA.Equals(normB, StringComparison.OrdinalIgnoreCase)) return true;

        // One is truncated prefix of the other (Cisco table column cutoff at ~18-20 chars)
        if (normA.StartsWith(normB, StringComparison.OrdinalIgnoreCase) && normB.Length >= 8) return true;
        if (normB.StartsWith(normA, StringComparison.OrdinalIgnoreCase) && normA.Length >= 8) return true;
        return false;
    }

    private void ParseShowEtherchannelSummary(Section section, ParsedBackup backup, string filePath)
    {
        foreach (var lineInfo in section.Lines)
        {
            var text = lineInfo.Text.Trim();
            if (string.IsNullOrEmpty(text) || text.StartsWith("Group", StringComparison.OrdinalIgnoreCase) || text.StartsWith("---") || text.StartsWith("Flags:", StringComparison.OrdinalIgnoreCase))
                continue;

            var match = EtherchannelSummaryRegex().Match(text);
            if (match.Success)
            {
                var grp = match.Groups[1].Value;
                var poName = match.Groups[2].Value;
                var portsText = match.Groups[3].Value;

                var pc = backup.PortChannels.FirstOrDefault(p => p.Id == grp || p.Id.Equals(poName, StringComparison.OrdinalIgnoreCase));
                if (pc == null)
                {
                    pc = new ParsedPortChannel { Id = grp, Mode = "active" };
                    backup.PortChannels.Add(pc);
                }

                var portMatches = EtherchannelPortRegex().Matches(portsText);
                foreach (Match pm in portMatches)
                {
                    var pName = NormalizeInterfaceName(pm.Groups[1].Value.Trim());
                    if (!pc.MemberPorts.Contains(pName))
                    {
                        pc.MemberPorts.Add(pName);
                    }
                }
            }
        }
    }

    private void ParseShowIpInterfaceBrief(Section section, ParsedBackup backup, string filePath)
    {
        foreach (var lineInfo in section.Lines)
        {
            var text = lineInfo.Text.Trim();
            var match = IpInterfaceBriefRegex().Match(text);
            if (match.Success)
            {
                var intfName = NormalizeInterfaceName(match.Groups[1].Value);
                var ip = match.Groups[2].Value;
                if (ip != "unassigned" && !ip.StartsWith("127."))
                {
                    var existing = backup.Interfaces.FirstOrDefault(i => PortKey.Same(i.Name, intfName));
                    if (existing == null)
                    {
                        existing = new ParsedInterface { Name = intfName };
                        backup.Interfaces.Add(existing);
                    }
                    existing.IpAddress = ip;
                }
            }
        }
    }

    private static void AddNeighbor(ParsedBackup backup, ParsedNeighbor neighbor)
    {
        if (string.IsNullOrWhiteSpace(neighbor.LocalPort) || string.IsNullOrWhiteSpace(neighbor.RemoteHostname))
        {
            return;
        }

        neighbor.RemoteHostname = StripSerialSuffix(neighbor.RemoteHostname);
        if (!IsValidCiscoDeviceId(neighbor.RemoteHostname))
        {
            return;
        }

        if (!IsValidCiscoInterface(neighbor.LocalPort))
        {
            if (!IsGenericInterface(neighbor.LocalPort)) return;
            const string note = "Kept port names that are not in Cisco format (for example ge-0/0/1 or 1/1/1) as written.";
            if (!backup.ParsingNotes.Contains(note)) backup.ParsingNotes.Add(note);
        }

        if (IsClientEndpoint(neighbor.RemoteHostname, neighbor.RemotePort, neighbor.Platform, neighbor.Capabilities))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(neighbor.RemotePort) && !IsValidCiscoInterface(neighbor.RemotePort) &&
            !IsGenericInterface(neighbor.RemotePort))
        {
            neighbor.RemotePort = string.Empty;
        }

        var existing = backup.Neighbors.FirstOrDefault(n =>
            PortKey.Same(n.LocalPort, neighbor.LocalPort) &&
            (HostKey.Same(n.RemoteHostname, neighbor.RemoteHostname) ||
             IsPrefixOrTruncatedMatch(n.RemoteHostname, neighbor.RemoteHostname)));

        if (existing == null)
        {
            backup.Neighbors.Add(neighbor);
        }
        else
        {
            // Prefer longer, untruncated hostname
            if (neighbor.RemoteHostname.Length > existing.RemoteHostname.Length &&
                !neighbor.RemoteHostname.EndsWith("."))
            {
                existing.RemoteHostname = neighbor.RemoteHostname;
            }

            if (string.IsNullOrEmpty(existing.RemoteIp) && !string.IsNullOrEmpty(neighbor.RemoteIp))
                existing.RemoteIp = neighbor.RemoteIp;
            if (string.IsNullOrEmpty(existing.Platform) && !string.IsNullOrEmpty(neighbor.Platform))
                existing.Platform = neighbor.Platform;
            if (string.IsNullOrEmpty(existing.Capabilities) && !string.IsNullOrEmpty(neighbor.Capabilities))
                existing.Capabilities = neighbor.Capabilities;
            if (string.IsNullOrEmpty(existing.RemotePort) ||
                (existing.RemotePort == "1" && neighbor.RemotePort == "Port 1") ||
                (existing.RemotePort.Contains(":") && neighbor.RemotePort == "Port 1") ||
                (!string.IsNullOrEmpty(neighbor.RemotePort) && PortKey.Same(existing.RemotePort, neighbor.RemotePort) && neighbor.RemotePort.Length > existing.RemotePort.Length))
            {
                existing.RemotePort = neighbor.RemotePort;
            }

            if (existing.RemoteHostname.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) && existing.RemotePort == "1")
            {
                existing.RemotePort = "Port 1";
            }
        }
    }
}

public class Section
{
    public string Command { get; set; } = string.Empty;
    public List<LineInfo> Lines { get; set; } = new();
}

public class LineInfo
{
    public string Text { get; set; } = string.Empty;
    public int LineNumber { get; set; }
}
