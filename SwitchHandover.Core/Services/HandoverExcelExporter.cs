using System.Text;
using ClosedXML.Excel;
using SwitchHandover.Core.Models;

namespace SwitchHandover.Core.Services;

public static class HandoverExcelExporter
{
    private static readonly string[] SwitchCols =
    [
        "Location", "Location Type", "Hostname", "Stack Member",
        "IP Address", "Device Type", "Make", "Model", "Sr No.",
        "Firmware Version", "Uptime", "Total Ports", "MAC Address",
        "Default Gateway", "NTP Server", "Active Power Supplies"
    ];

    private static readonly string[] PortCols =
    [
        "Location", "Location Type", "Device Type", "Hostname", "Device IP",
        "Port No.", "Description", "State", "Mode", "VLAN ID",
        "Neighbour Hostname", "Neighbour Device IP", "Neighbour Port No."
    ];

    private static readonly string[] SfpCols =
    [
        "Location", "Location Type", "Hostname", "Device IP", "Interface",
        "Description", "PID", "Serial Number", "In Use"
    ];

    private static readonly string[] VlanCols =
    [
        "Location", "Hostname", "Device IP", "VLAN ID", "VLAN Name",
        "SVI IP Address", "Subnet Mask", "SVI State", "Gateway VIP", "DHCP Helpers"
    ];

    private static readonly string[] CapacityCols =
    [
        "Location", "Hostname", "Device IP", "Model", "Total Physical Ports",
        "Connected (Up)", "Free (Down)", "Admin Down", "Err-Disabled",
        "Access Ports", "Trunk Ports", "Routed Ports", "Total SFPs", "Active SFPs", "Utilization %"
    ];

    private static readonly string[] PortChannelCols =
    [
        "Location", "Hostname", "Device IP", "Bundle ID", "Protocol Mode",
        "Mode", "VLAN ID", "Member Ports", "Member Count", "Peer Hostname"
    ];

    private static readonly string[] AuditCols =
    [
        "Severity", "Category", "Hostname", "Device IP", "Target", "Finding", "Recommendation"
    ];

    public static void ExportExcel(
        string filePath,
        string exportType, // "switches", "ports", "both", "full"
        IEnumerable<SwitchDetails> switchDetails,
        IEnumerable<PortMapping> portMappings,
        IEnumerable<SfpInventory>? sfps = null,
        IEnumerable<PortMapping>? completePorts = null,
        IEnumerable<VlanSummary>? vlans = null,
        IEnumerable<PortCapacitySummary>? capacities = null,
        IEnumerable<PortChannelSummary>? portChannels = null,
        IEnumerable<AuditFinding>? auditFindings = null,
        ReportBranding? branding = null)
    {
        using var workbook = new XLWorkbook();

        if (exportType is "switches" or "both" or "full")
        {
            var ws = workbook.Worksheets.Add("Switch Details");
            WriteHeaders(ws, SwitchCols);

            int r = 2;
            foreach (var item in switchDetails)
            {
                ws.Cell(r, 1).SetValue(item.Location);
                ws.Cell(r, 2).SetValue(item.LocationType);
                ws.Cell(r, 3).SetValue(item.Hostname);
                ws.Cell(r, 4).SetValue(item.StackMember);
                ws.Cell(r, 5).SetValue(item.IpAddress);
                ws.Cell(r, 6).SetValue(item.DeviceType);
                ws.Cell(r, 7).SetValue(item.Make);
                ws.Cell(r, 8).SetValue(item.Model);
                ws.Cell(r, 9).SetValue(item.SrNo);
                ws.Cell(r, 10).SetValue(item.FirmwareVersion);
                ws.Cell(r, 11).SetValue(item.Uptime);
                ws.Cell(r, 12).SetValue(item.TotalPorts);
                ws.Cell(r, 13).SetValue(item.MacAddress);
                ws.Cell(r, 14).SetValue(item.DefaultGateway);
                ws.Cell(r, 15).SetValue(item.NtpServer);
                ws.Cell(r, 16).SetValue(item.ActivePowerSupplies);
                r++;
            }
            FormatWorksheet(ws, SwitchCols.Length, r - 1);
        }

        if (exportType is "ports" or "both" or "full")
        {
            var ws = workbook.Worksheets.Add("Port Mapping");
            WriteHeaders(ws, PortCols);

            int r = 2;
            foreach (var item in portMappings)
            {
                WritePortRow(ws, r, item);
                r++;
            }
            FormatWorksheet(ws, PortCols.Length, r - 1);
        }

        if (exportType is "both" or "full")
        {
            var sfpList = sfps?.ToList();
            if (sfpList != null && sfpList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("SFP Inventory");
                WriteHeaders(ws, SfpCols);

                int r = 2;
                foreach (var item in sfpList)
                {
                    ws.Cell(r, 1).SetValue(item.Location);
                    ws.Cell(r, 2).SetValue(item.LocationType);
                    ws.Cell(r, 3).SetValue(item.Hostname);
                    ws.Cell(r, 4).SetValue(item.DeviceIp);
                    ws.Cell(r, 5).SetValue(item.Interface);
                    ws.Cell(r, 6).SetValue(item.Description);
                    ws.Cell(r, 7).SetValue(item.Pid);
                    ws.Cell(r, 8).SetValue(item.SerialNumber);
                    ws.Cell(r, 9).SetValue(item.InUse);
                    r++;
                }
                FormatWorksheet(ws, SfpCols.Length, r - 1);
            }

            var allPortList = completePorts?.ToList();
            if (allPortList != null && allPortList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Complete Port Config");
                WriteHeaders(ws, PortCols);

                int r = 2;
                foreach (var item in allPortList)
                {
                    WritePortRow(ws, r, item);
                    r++;
                }
                FormatWorksheet(ws, PortCols.Length, r - 1);
            }
        }

        if (exportType == "full")
        {
            var vlanList = vlans?.ToList();
            if (vlanList != null && vlanList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("VLAN & Subnets");
                WriteHeaders(ws, VlanCols);
                int r = 2;
                foreach (var v in vlanList)
                {
                    ws.Cell(r, 1).SetValue(v.Location);
                    ws.Cell(r, 2).SetValue(v.Hostname);
                    ws.Cell(r, 3).SetValue(v.DeviceIp);
                    ws.Cell(r, 4).SetValue(v.VlanId);
                    ws.Cell(r, 5).SetValue(v.VlanName);
                    ws.Cell(r, 6).SetValue(v.SviIpAddress);
                    ws.Cell(r, 7).SetValue(v.SubnetMask);
                    ws.Cell(r, 8).SetValue(v.SviState);
                    ws.Cell(r, 9).SetValue(v.GatewayVip);
                    ws.Cell(r, 10).SetValue(v.DhcpHelpers);
                    r++;
                }
                FormatWorksheet(ws, VlanCols.Length, r - 1);
            }

            var capList = capacities?.ToList();
            if (capList != null && capList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Port Capacity");
                WriteHeaders(ws, CapacityCols);
                int r = 2;
                foreach (var c in capList)
                {
                    ws.Cell(r, 1).SetValue(c.Location);
                    ws.Cell(r, 2).SetValue(c.Hostname);
                    ws.Cell(r, 3).SetValue(c.DeviceIp);
                    ws.Cell(r, 4).SetValue(c.Model);
                    ws.Cell(r, 5).SetValue(c.TotalPhysicalPorts);
                    ws.Cell(r, 6).SetValue(c.ConnectedUpPorts);
                    ws.Cell(r, 7).SetValue(c.FreeDownPorts);
                    ws.Cell(r, 8).SetValue(c.AdminDownPorts);
                    ws.Cell(r, 9).SetValue(c.ErrDisabledPorts);
                    ws.Cell(r, 10).SetValue(c.AccessPorts);
                    ws.Cell(r, 11).SetValue(c.TrunkPorts);
                    ws.Cell(r, 12).SetValue(c.RoutedPorts);
                    ws.Cell(r, 13).SetValue(c.TotalSfps);
                    ws.Cell(r, 14).SetValue(c.ActiveSfps);
                    ws.Cell(r, 15).SetValue(c.UtilizationPercent);
                    r++;
                }
                FormatWorksheet(ws, CapacityCols.Length, r - 1);
            }

            var pcList = portChannels?.ToList();
            if (pcList != null && pcList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Port-Channels");
                WriteHeaders(ws, PortChannelCols);
                int r = 2;
                foreach (var pc in pcList)
                {
                    ws.Cell(r, 1).SetValue(pc.Location);
                    ws.Cell(r, 2).SetValue(pc.Hostname);
                    ws.Cell(r, 3).SetValue(pc.DeviceIp);
                    ws.Cell(r, 4).SetValue(pc.BundleId);
                    ws.Cell(r, 5).SetValue(pc.ProtocolMode);
                    ws.Cell(r, 6).SetValue(pc.Mode);
                    ws.Cell(r, 7).SetValue(pc.VlanId);
                    ws.Cell(r, 8).SetValue(pc.MemberPorts);
                    ws.Cell(r, 9).SetValue(pc.MemberCount);
                    ws.Cell(r, 10).SetValue(pc.PeerHostname);
                    r++;
                }
                FormatWorksheet(ws, PortChannelCols.Length, r - 1);
            }

            var auditList = auditFindings?.ToList();
            if (auditList != null && auditList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Health Audit");
                WriteHeaders(ws, AuditCols);
                int r = 2;
                foreach (var a in auditList)
                {
                    ws.Cell(r, 1).SetValue(a.Severity);
                    ws.Cell(r, 2).SetValue(a.Category);
                    ws.Cell(r, 3).SetValue(a.Hostname);
                    ws.Cell(r, 4).SetValue(a.DeviceIp);
                    ws.Cell(r, 5).SetValue(a.Target);
                    ws.Cell(r, 6).SetValue(a.Finding);
                    ws.Cell(r, 7).SetValue(a.Recommendation);
                    r++;
                }
                FormatWorksheet(ws, AuditCols.Length, r - 1);
            }
        }

        if (branding is { IsEmpty: false })
            AddCover(workbook, branding, switchDetails);

        workbook.SaveAs(filePath);
    }

    /// <summary>A first sheet with logo, organization, engineer, location, date and the list of sheets.</summary>
    private static void AddCover(XLWorkbook workbook, ReportBranding branding, IEnumerable<SwitchDetails> switches)
    {
        var sheets = workbook.Worksheets.ToList();
        var ws = workbook.Worksheets.Add("Cover", 1);
        ws.ShowGridLines = false;
        ws.Column(1).Width = 3;
        ws.Column(2).Width = 26;
        ws.Column(3).Width = 60;

        int r = 2;
        if (branding.LogoPng is { Length: > 0 } logo)
        {
            using var stream = new MemoryStream(logo);
            var picture = ws.AddPicture(stream, "OrganizationLogo").MoveTo(ws.Cell(r, 2));
            picture.Scale(Math.Min(1.0, Math.Min(220.0 / picture.OriginalWidth, 70.0 / picture.OriginalHeight)));
            ws.Row(r).Height = 60;
            r += 2;
        }
        var title = ws.Cell(r, 2).SetValue("Switch Handover Report");
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 18;
        title.Style.Font.FontColor = XLColor.FromArgb(0x0F, 0x17, 0x2A);
        r += 2;

        void Line(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            ws.Cell(r, 2).SetValue(name).Style.Font.Bold = true;
            ws.Cell(r, 3).SetValue(value).Style.Alignment.WrapText = true;
            ws.Range(r, 2, r, 3).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            r++;
        }

        Line("Prepared by", branding.Organization);
        Line("Engineer", branding.Engineer);
        Line("Location", ReportBranding.LocationText(switches));
        Line("Date", DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture));

        r++;
        ws.Cell(r, 2).SetValue("Sheets");
        ws.Cell(r, 3).SetValue("Rows");
        var heading = ws.Range(r, 2, r, 3);
        heading.Style.Font.Bold = true;
        heading.Style.Fill.BackgroundColor = XLColor.FromArgb(0xEB, 0xF0, 0xF5);
        foreach (var sheet in sheets)
        {
            r++;
            ws.Cell(r, 2).SetValue(sheet.Name).SetHyperlink(new XLHyperlink($"'{sheet.Name}'!A1"));
            ws.Cell(r, 3).SetValue(Math.Max(0, (sheet.LastRowUsed()?.RowNumber() ?? 1) - 1));
            ws.Cell(r, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            // "&" starts a code in a page header, so a name such as "A & B" needs it twice.
            if (branding.Organization.Length > 0)
                sheet.PageSetup.Header.Left.AddText(branding.Organization.Replace("&", "&&"));
        }
        ws.SetTabActive();
    }

    public static void ExportCsv(
        string filePath,
        string csvType, // "switches", "ports", "sfp", "allports", "vlans", "capacity", "portchannels", "audit"
        IEnumerable<SwitchDetails> switchDetails,
        IEnumerable<PortMapping> portMappings,
        IEnumerable<SfpInventory>? sfps = null,
        IEnumerable<PortMapping>? completePorts = null,
        IEnumerable<VlanSummary>? vlans = null,
        IEnumerable<PortCapacitySummary>? capacities = null,
        IEnumerable<PortChannelSummary>? portChannels = null,
        IEnumerable<AuditFinding>? auditFindings = null)
    {
        string content = GenerateCsvString(csvType, switchDetails, portMappings, sfps, completePorts, vlans, capacities, portChannels, auditFindings);
        File.WriteAllText(filePath, content, Encoding.UTF8);
    }

    public static string GenerateCsvString(
        string csvType,
        IEnumerable<SwitchDetails> switchDetails,
        IEnumerable<PortMapping> portMappings,
        IEnumerable<SfpInventory>? sfps = null,
        IEnumerable<PortMapping>? completePorts = null,
        IEnumerable<VlanSummary>? vlans = null,
        IEnumerable<PortCapacitySummary>? capacities = null,
        IEnumerable<PortChannelSummary>? portChannels = null,
        IEnumerable<AuditFinding>? auditFindings = null)
    {
        var sb = new StringBuilder();

        switch (csvType.ToLowerInvariant())
        {
            case "switches":
                sb.AppendLine(string.Join(",", SwitchCols));
                foreach (var s in switchDetails)
                {
                    sb.AppendLine(CsvRow(
                        s.Location, s.LocationType, s.Hostname, s.StackMember,
                        s.IpAddress, s.DeviceType, s.Make, s.Model, s.SrNo,
                        s.FirmwareVersion, s.Uptime, s.TotalPorts, s.MacAddress,
                        s.DefaultGateway, s.NtpServer, s.ActivePowerSupplies
                    ));
                }
                break;

            case "ports":
                sb.AppendLine(string.Join(",", PortCols));
                foreach (var p in portMappings)
                {
                    sb.AppendLine(CsvRow(
                        p.Location, p.LocationType, p.DeviceType, p.Hostname, p.DeviceIp,
                        p.PortNo, p.Description, p.State, p.Mode, p.VlanId,
                        p.NeighbourHostname, p.NeighbourDeviceIp, p.NeighbourPortNo
                    ));
                }
                break;

            case "sfp":
                sb.AppendLine(string.Join(",", SfpCols));
                if (sfps != null)
                {
                    foreach (var sfp in sfps)
                    {
                        sb.AppendLine(CsvRow(
                            sfp.Location, sfp.LocationType, sfp.Hostname, sfp.DeviceIp,
                            sfp.Interface, sfp.Description, sfp.Pid, sfp.SerialNumber, sfp.InUse
                        ));
                    }
                }
                break;

            case "allports":
                sb.AppendLine(string.Join(",", PortCols));
                if (completePorts != null)
                {
                    foreach (var p in completePorts)
                    {
                        sb.AppendLine(CsvRow(
                            p.Location, p.LocationType, p.DeviceType, p.Hostname, p.DeviceIp,
                            p.PortNo, p.Description, p.State, p.Mode, p.VlanId,
                            p.NeighbourHostname, p.NeighbourDeviceIp, p.NeighbourPortNo
                        ));
                    }
                }
                break;

            case "vlans":
                sb.AppendLine(string.Join(",", VlanCols));
                if (vlans != null)
                {
                    foreach (var v in vlans)
                    {
                        sb.AppendLine(CsvRow(
                            v.Location, v.Hostname, v.DeviceIp, v.VlanId, v.VlanName,
                            v.SviIpAddress, v.SubnetMask, v.SviState, v.GatewayVip, v.DhcpHelpers
                        ));
                    }
                }
                break;

            case "capacity":
                sb.AppendLine(string.Join(",", CapacityCols));
                if (capacities != null)
                {
                    foreach (var c in capacities)
                    {
                        sb.AppendLine(CsvRow(
                            c.Location, c.Hostname, c.DeviceIp, c.Model,
                            c.TotalPhysicalPorts.ToString(), c.ConnectedUpPorts.ToString(),
                            c.FreeDownPorts.ToString(), c.AdminDownPorts.ToString(),
                            c.ErrDisabledPorts.ToString(), c.AccessPorts.ToString(),
                            c.TrunkPorts.ToString(), c.RoutedPorts.ToString(),
                            c.TotalSfps.ToString(), c.ActiveSfps.ToString(), c.UtilizationPercent
                        ));
                    }
                }
                break;

            case "portchannels":
                sb.AppendLine(string.Join(",", PortChannelCols));
                if (portChannels != null)
                {
                    foreach (var pc in portChannels)
                    {
                        sb.AppendLine(CsvRow(
                            pc.Location, pc.Hostname, pc.DeviceIp, pc.BundleId, pc.ProtocolMode,
                            pc.Mode, pc.VlanId, pc.MemberPorts, pc.MemberCount.ToString(), pc.PeerHostname
                        ));
                    }
                }
                break;

            case "audit":
                sb.AppendLine(string.Join(",", AuditCols));
                if (auditFindings != null)
                {
                    foreach (var a in auditFindings)
                    {
                        sb.AppendLine(CsvRow(
                            a.Severity, a.Category, a.Hostname, a.DeviceIp, a.Target, a.Finding, a.Recommendation
                        ));
                    }
                }
                break;
        }

        return sb.ToString();
    }

    private static string CsvRow(params string[] values)
    {
        return string.Join(",", values.Select(v => $"\"{v?.Replace("\"", "\"\"") ?? ""}\""));
    }

    private static void WritePortRow(IXLWorksheet ws, int row, PortMapping item)
    {
        ws.Cell(row, 1).SetValue(item.Location);
        ws.Cell(row, 2).SetValue(item.LocationType);
        ws.Cell(row, 3).SetValue(item.DeviceType);
        ws.Cell(row, 4).SetValue(item.Hostname);
        ws.Cell(row, 5).SetValue(item.DeviceIp);
        ws.Cell(row, 6).SetValue(item.PortNo);
        ws.Cell(row, 7).SetValue(item.Description);
        ws.Cell(row, 8).SetValue(item.State);
        ws.Cell(row, 9).SetValue(item.Mode);
        ws.Cell(row, 10).SetValue(item.VlanId);
        ws.Cell(row, 11).SetValue(item.NeighbourHostname);
        ws.Cell(row, 12).SetValue(item.NeighbourDeviceIp);
        ws.Cell(row, 13).SetValue(item.NeighbourPortNo);
    }

    private static void WriteHeaders(IXLWorksheet ws, string[] headers)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.SetValue(headers[i]);
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.FromArgb(0x1F, 0x24, 0x2E);
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0xEB, 0xF0, 0xF5);
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(0x8C, 0x8C, 0x8C);
        }
    }

    private static void FormatWorksheet(IXLWorksheet ws, int colCount, int lastRow)
    {
        int safeLastRow = Math.Max(lastRow, 1);
        var tableRange = ws.Range(1, 1, safeLastRow, colCount);

        tableRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        tableRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        tableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        tableRange.Style.Border.InsideBorderColor = XLColor.FromArgb(0xE2, 0xE8, 0xF0);
        tableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tableRange.Style.Border.OutsideBorderColor = XLColor.FromArgb(0x8C, 0x8C, 0x8C);

        ws.Row(1).Height = 26;

        for (int r = 2; r <= lastRow; r++)
        {
            ws.Row(r).Height = 20;
            if (r % 2 == 1)
            {
                ws.Range(r, 1, r, colCount).Style.Fill.BackgroundColor = XLColor.FromArgb(0xF8, 0xFA, 0xFC);
            }
        }

        tableRange.SetAutoFilter();

        for (int i = 1; i <= colCount; i++)
        {
            ws.Column(i).AdjustToContents(1, safeLastRow);
            if (ws.Column(i).Width < 14)
                ws.Column(i).Width = 14;
            else
                ws.Column(i).Width += 3;
        }
    }
}
