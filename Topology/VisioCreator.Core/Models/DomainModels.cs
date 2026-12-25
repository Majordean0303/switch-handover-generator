using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace VisioCreator.Core.Models;

public class Interface
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public string Vlans { get; set; } = string.Empty;
    public bool IsShutdown { get; set; }
    public string Speed { get; set; } = string.Empty;
    public string Duplex { get; set; } = string.Empty;
}

public class PortChannel
{
    public string Id { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public List<string> MemberPorts { get; set; } = new();
}

public partial record Device
{
    [GeneratedRegex(@"(?i)RuckusAP|(?:^|[-_])(?:AP|WAP)(?:[-_\d]|$)|[-_](?:AP|WAP)\b|\b(?:AP|WAP)\d+")]
    internal static partial Regex ApHostnameRegex();

    public List<string> Evidence { get; set; } = [];
    public void RecordEvidence(string source)
    {
        if (!Evidence.Contains(source, StringComparer.OrdinalIgnoreCase)) Evidence.Add(source);
    }

    public string Hostname { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
    public string? Model { get; set; }
    public string? DeviceType { get; set; }
    public string? SerialNumber { get; set; }
    public string? SoftwareVersion { get; set; }
    public string? Location { get; set; }
    public string? StackId { get; set; }
    public string? Vendor { get; set; }
    public string? Site { get; set; }
    public string Role { get; set; } = "Unknown";
    public bool IsManualRole { get; set; }
    public int ApCount { get; set; }

    public int Tier { get; set; }
    public string? StencilKey { get; set; }
    public bool IsAp { get; set; }
    public bool IsPhone { get; set; }
    public bool IsExternal { get; set; }
    public string? ParentSwitch { get; set; }
    public string? ParentPort { get; set; }
    public string? CdpPlatform { get; set; }
    public string? CdpCapability { get; set; }
    public List<Interface> Interfaces { get; set; } = new();
    public List<PortChannel> PortChannels { get; set; } = new();

    // Creator can give a controller the Distribution layout role and a WLC stencil.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsWlcDevice =>
        Role.Contains("WLC", StringComparison.OrdinalIgnoreCase) ||
        Hostname.Contains("WLC", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(StencilKey, "wlc", StringComparison.OrdinalIgnoreCase) ||
        Model?.Contains("C9800", StringComparison.OrdinalIgnoreCase) == true ||
        Model?.Contains("AIR-CT", StringComparison.OrdinalIgnoreCase) == true ||
        Model?.Contains("AIR-WLC", StringComparison.OrdinalIgnoreCase) == true;

    public bool IsPhoneDevice =>
        IsPhone ||
        Role is "Phone" or "IP Phones" ||
        StencilKey == "ip_phone" ||
        (Model?.Contains("IP Phone", StringComparison.OrdinalIgnoreCase) == true) ||
        (Model?.StartsWith("CP-", StringComparison.OrdinalIgnoreCase) == true) ||
        (Hostname.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) && Hostname.Length == 15) ||
        Hostname.StartsWith("ATA", StringComparison.OrdinalIgnoreCase) ||
        Hostname.StartsWith("CIP-", StringComparison.OrdinalIgnoreCase) ||
        (CdpCapability?.Contains("Host Phone", StringComparison.OrdinalIgnoreCase) == true);

    public bool IsApDevice =>
        IsAp ||
        Role is "AP" or "Campus AP" or "Access Point" ||
        StencilKey == "ap" ||
        (CdpCapability?.Contains("WLAN Access Point", StringComparison.OrdinalIgnoreCase) == true) ||
        (CdpCapability?.Contains("WLAN", StringComparison.OrdinalIgnoreCase) == true && CdpCapability?.Contains("Trans-Bridge", StringComparison.OrdinalIgnoreCase) == true) ||
        IsApModel(Model) ||
        (Model?.Contains("C91", StringComparison.OrdinalIgnoreCase) == true) ||
        (Model?.Contains("CW91", StringComparison.OrdinalIgnoreCase) == true) ||
        (CdpPlatform?.Contains("C91", StringComparison.OrdinalIgnoreCase) == true) ||
        (CdpPlatform?.Contains("CW91", StringComparison.OrdinalIgnoreCase) == true) ||
        (Model?.Contains("Catalyst Wireless", StringComparison.OrdinalIgnoreCase) == true) ||
        (Model?.Contains("Aironet", StringComparison.OrdinalIgnoreCase) == true) ||
        (CdpPlatform?.Contains("Aironet", StringComparison.OrdinalIgnoreCase) == true) ||
        IsApModel(CdpPlatform);

    /// <summary>True for an "AIR-" access point model. "AIR-CT" and "AIR-WLC" models are wireless controllers.</summary>
    internal static bool IsApModel(string? model) =>
        model?.Contains("AIR-", StringComparison.OrdinalIgnoreCase) == true &&
        !model.Contains("AIR-CT", StringComparison.OrdinalIgnoreCase) &&
        !model.Contains("AIR-WLC", StringComparison.OrdinalIgnoreCase);
}

public enum LinkType
{
    Uplink,
    PortChannel,
    AP,
    Printer,
    Phone,
    Access,
    Unknown
}

public record Link
{
    public string Source { get; set; } = string.Empty;
    public string SourceInterface { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string DestinationInterface { get; set; } = string.Empty;
    public string? LinkSpeed { get; set; }
    public string? MediaType { get; set; }
    public string? Description { get; set; }
    public LinkType LinkType { get; set; } = LinkType.Unknown;
    public bool IsFiber { get; set; }
}

public class LogicalLink
{
    public string Source { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public LinkType Type { get; set; } = LinkType.Unknown;
    public string? MediaType { get; set; }
    public bool IsFiber { get; set; }
    
    // For PortChannels
    public string? SourcePortChannelId { get; set; }
    public string? DestinationPortChannelId { get; set; }
    public string? Mode { get; set; }
    
    // Physical links making up this logical link (often A->B and B->A CDP neighbors)
    public List<Link> MemberLinks { get; set; } = new();

    public string Id => string.Compare(Source, Destination, StringComparison.OrdinalIgnoreCase) < 0 
        ? $"{Source}-{Destination}" 
        : $"{Destination}-{Source}";
}

public enum IssueSeverity
{
    Info,
    Warning,
    Error
}

public class ValidationError
{
    public string Category { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int? Row { get; set; }

    /// <summary>How serious the issue is. Errors mean data was lost; warnings mean data may be wrong; info is a note.</summary>
    public IssueSeverity Severity { get; set; } = IssueSeverity.Warning;

    /// <summary>The input file the issue came from, when known (file name only).</summary>
    public string? Source { get; set; }

    /// <summary>The device the issue concerns, when known.</summary>
    public string? Device { get; set; }
}

public enum LabelPlacementMode
{
    Auto,
    InsideShape,
    BelowShape,
    SplitModelInside
}

public sealed class DiagramLabelOptions
{
    public bool ShowHostname { get; set; } = true;
    public bool ShowIpAddress { get; set; } = true;
    public bool ShowModel { get; set; } = true;
    public bool ShowRole { get; set; } = false;
    public bool ShowSerialNumber { get; set; } = false;
    public bool ShowLocation { get; set; } = false;
    public bool ShowSoftwareVersion { get; set; } = false;
    public string CustomTextTemplate { get; set; } = string.Empty;
    public LabelPlacementMode Placement { get; set; } = LabelPlacementMode.Auto;

    public DiagramLabelOptions Clone() => new()
    {
        ShowHostname = ShowHostname,
        ShowIpAddress = ShowIpAddress,
        ShowModel = ShowModel,
        ShowRole = ShowRole,
        ShowSerialNumber = ShowSerialNumber,
        ShowLocation = ShowLocation,
        ShowSoftwareVersion = ShowSoftwareVersion,
        CustomTextTemplate = CustomTextTemplate,
        Placement = Placement
    };
}
