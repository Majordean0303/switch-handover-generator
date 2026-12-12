namespace SwitchHandover.Core.Models;

public class VlanSummary
{
    public string Location { get; set; } = "Unknown";
    public string Hostname { get; set; } = "N/A";
    public string DeviceIp { get; set; } = "N/A";
    public string VlanId { get; set; } = "";
    public string VlanName { get; set; } = "-";
    public string SviIpAddress { get; set; } = "-";
    public string SubnetMask { get; set; } = "-";
    public string SviState { get; set; } = "-";
    public string GatewayVip { get; set; } = "-";
    public string DhcpHelpers { get; set; } = "-";
}

public class PortCapacitySummary
{
    public string Location { get; set; } = "Unknown";
    public string Hostname { get; set; } = "N/A";
    public string DeviceIp { get; set; } = "N/A";
    public string Model { get; set; } = "N/A";
    public int TotalPhysicalPorts { get; set; }
    public int ConnectedUpPorts { get; set; }
    public int FreeDownPorts { get; set; }
    public int AdminDownPorts { get; set; }
    public int ErrDisabledPorts { get; set; }
    public int AccessPorts { get; set; }
    public int TrunkPorts { get; set; }
    public int RoutedPorts { get; set; }
    public int TotalSfps { get; set; }
    public int ActiveSfps { get; set; }
    public string UtilizationPercent { get; set; } = "0.0%";
}

public class PortChannelSummary
{
    public string Location { get; set; } = "Unknown";
    public string Hostname { get; set; } = "N/A";
    public string DeviceIp { get; set; } = "N/A";
    public string BundleId { get; set; } = "";
    public string ProtocolMode { get; set; } = "-";
    public string Mode { get; set; } = "Trunk";
    public string VlanId { get; set; } = "All";
    public string MemberPorts { get; set; } = "";
    public int MemberCount { get; set; }
    public string PeerHostname { get; set; } = "-";
}

public class AuditFinding
{
    public string Severity { get; set; } = "Warning";
    public string Category { get; set; } = "Configuration";
    public string Hostname { get; set; } = "N/A";
    public string DeviceIp { get; set; } = "N/A";
    public string Target { get; set; } = "-";
    public string Finding { get; set; } = "";
    public string Recommendation { get; set; } = "";
}

/// <summary>What happened to one capture file (or one selected source) during analysis.</summary>
public class SourceResult
{
    public const string Parsed = "Parsed";
    public const string NotRecognised = "Not recognised";
    public const string Duplicate = "Duplicate";
    public const string Skipped = "Skipped";
    public const string Failed = "Failed";

    /// <summary>The item the user selected: a file, folder or ZIP name.</summary>
    public string Source { get; set; } = "";
    /// <summary>The file that was read; inside a folder or ZIP this differs from <see cref="Source"/>.</summary>
    public string File { get; set; } = "";
    public string Status { get; set; } = Parsed;
    public string Hostname { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool IsProblem => Status != Parsed;
}
