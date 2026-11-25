using System;
using System.Collections.Generic;
using VisioCreator.Core.Models;

namespace VisioCreator.Export.Configuration;

public enum VisioBackendType
{
    OpenXml,
    Com
}

public class VisioExportOptions
{
    public bool CanvasCardStyle { get; set; }
    public bool BundlePortChannels { get; set; } = false;
    public VisioBackendType Backend { get; set; } = VisioBackendType.OpenXml;
    public string LabelTemplate { get; set; } = "{hostname}\n{mgmt_ip}\n{model}";
    public bool PagePerSite { get; set; } = true;
    public string CustomStencilPath { get; set; } = string.Empty;
    public Dictionary<string, string> RoleToPngPathMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DiagramLabelOptions LabelOptions { get; set; } = new();

    public Dictionary<string, string> StencilKeyToMasterMap { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["core_switch"] = "Core Switch",
        ["core"] = "Core Switch",
        ["dist_switch"] = "Distribution Switch",
        ["distribution_switch"] = "Distribution Switch",
        ["distribution"] = "Distribution Switch",
        ["access_switch"] = "Access Switch",
        ["access"] = "Access Switch",
        ["ap"] = "Access Point",
        ["router"] = "Router",
        ["firewall"] = "Firewall",
        ["wlc"] = "Wireless Controller",
        ["server"] = "Server",
        ["printer"] = "Printer",
        ["external"] = "External Device",
        ["ip_phone"] = "IP Phone",
        ["phone"] = "IP Phone",
        ["rf_bridge"] = "External Device",
        ["generic"] = "Generic Switch"
    };

    public static VisioExportOptions Default => new();
}
