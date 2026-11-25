using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using VisioCreator.Core.Models;

namespace VisioCreator.Export;

public readonly record struct LabelLine(
    string Key,
    string Text,
    string FontSizeInches,
    int VisioStyle,
    string DarkCardColor,
    string LightCompanionColor,
    bool IsMonospace,
    bool IsBadge);

public static class LabelFormatter
{
    public static bool IsLeafDevice(Device? dev, string? effectiveRole = null, string? parent = null)
    {
        if (!string.IsNullOrWhiteSpace(parent))
            return true;

        if (dev is not null && (dev.IsAp || dev.IsPhone || dev.IsExternal || dev.IsApDevice || dev.IsPhoneDevice))
            return true;

        string r = effectiveRole ?? dev?.Role ?? string.Empty;
        return r.Equals("AP", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("Campus AP", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("Access Point", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("Phone", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("IP Phone", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("IP Phones", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("Printer", StringComparison.OrdinalIgnoreCase) ||
               r.Equals("External", StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<LabelLine> FormatLines(
        Device? dev,
        string fallbackId,
        string effectiveRole,
        DiagramLabelOptions? labelOptions,
        bool isLeaf = false)
    {
        var options = labelOptions ?? new DiagramLabelOptions();
        var lines = new List<LabelLine>();

        string hostText = !string.IsNullOrWhiteSpace(dev?.Hostname) ? dev.Hostname : fallbackId;
        string ipText = dev?.IpAddress ?? string.Empty;
        string rawModel = !string.IsNullOrWhiteSpace(dev?.Model) ? dev.Model! : effectiveRole;
        string roleText = !string.IsNullOrWhiteSpace(effectiveRole) ? effectiveRole : (dev?.Role ?? string.Empty);
        string serialText = dev?.SerialNumber ?? string.Empty;
        string locationText = dev?.Location ?? dev?.Site ?? string.Empty;
        string siteText = dev?.Site ?? dev?.Location ?? string.Empty;
        string versionText = dev?.SoftwareVersion ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(options.CustomTextTemplate))
        {
            var rawTemplateLines = options.CustomTextTemplate
                .Replace("\r\n", "\n")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < rawTemplateLines.Length; i++)
            {
                string rawLine = rawTemplateLines[i];
                string expanded = ExpandTemplateLine(rawLine, hostText, ipText, rawModel, roleText, serialText, locationText, siteText, versionText).Trim();
                if (string.IsNullOrWhiteSpace(expanded))
                    continue;

                bool isModelToken = rawLine.Trim().Equals("{model}", StringComparison.OrdinalIgnoreCase);
                bool isIpToken = rawLine.Contains("{ip}", StringComparison.OrdinalIgnoreCase) ||
                                 rawLine.Contains("{mgmt_ip}", StringComparison.OrdinalIgnoreCase);
                bool isMonoToken = isIpToken ||
                                   rawLine.Contains("{serial}", StringComparison.OrdinalIgnoreCase) ||
                                   rawLine.Contains("{version}", StringComparison.OrdinalIgnoreCase);

                if (lines.Count == 0 && !isModelToken)
                {
                    lines.Add(new LabelLine("Hostname", expanded, "0.110", 1, "#FFFFFF", "#0F172A", isMonoToken, false));
                }
                else if (isModelToken)
                {
                    lines.Add(new LabelLine("Model", expanded, "0.090", 1, "#93C5FD", "#1E40AF", false, true));
                }
                else
                {
                    lines.Add(new LabelLine($"Custom_{i}", expanded, isIpToken ? "0.092" : "0.085", 0, "#CBD5E1", "#334155", isMonoToken, false));
                }
            }

            return lines;
        }

        if (options.ShowHostname && !string.IsNullOrWhiteSpace(hostText))
            lines.Add(new LabelLine("Hostname", hostText, "0.110", 1, "#FFFFFF", "#0F172A", false, false));

        if (options.ShowIpAddress && !string.IsNullOrWhiteSpace(ipText))
            lines.Add(new LabelLine("IP", ipText, "0.092", 0, "#CBD5E1", "#334155", true, false));

        string? emittedModelText = null;
        LabelLine? deferredLeafModelLine = null;
        if (options.ShowModel && !string.IsNullOrWhiteSpace(rawModel))
        {
            bool isRedundantLeafModel = isLeaf &&
                (string.Equals(rawModel, roleText, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(rawModel, "AP", StringComparison.OrdinalIgnoreCase));

            var modelLine = new LabelLine("Model", rawModel, "0.090", 1, "#93C5FD", "#1E40AF", false, true);

            if (!isRedundantLeafModel || options.ShowRole)
            {
                lines.Add(modelLine);
                emittedModelText = rawModel;
            }
            else
            {
                deferredLeafModelLine = modelLine;
            }
        }

        if (options.ShowRole && !string.IsNullOrWhiteSpace(roleText) &&
            !string.Equals(roleText, emittedModelText, StringComparison.OrdinalIgnoreCase))
        {
            lines.Add(new LabelLine("Role", roleText, "0.085", 0, "#94A3B8", "#475569", false, false));
        }

        if (options.ShowLocation && !string.IsNullOrWhiteSpace(dev?.Location))
            lines.Add(new LabelLine("Location", dev.Location!, "0.085", 0, "#CBD5E1", "#475569", false, false));

        if (options.ShowSerialNumber && !string.IsNullOrWhiteSpace(serialText))
            lines.Add(new LabelLine("Serial", $"SN: {serialText}", "0.082", 0, "#94A3B8", "#475569", true, false));

        if (options.ShowSoftwareVersion && !string.IsNullOrWhiteSpace(versionText))
            lines.Add(new LabelLine("Version", $"Ver: {versionText}", "0.082", 0, "#94A3B8", "#475569", true, false));

        if (lines.Count == 0 && deferredLeafModelLine.HasValue)
            lines.Add(deferredLeafModelLine.Value);

        return lines;
    }

    private static string ExpandTemplateLine(
        string templateLine,
        string hostname,
        string ip,
        string model,
        string role,
        string serial,
        string location,
        string site,
        string version)
    {
        string result = templateLine;
        result = Regex.Replace(result, @"\{hostname\}", hostname, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{mgmt_ip\}", ip, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{ip\}", ip, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{model\}", model, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{role\}", role, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{serial\}", serial, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{location\}", location, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{site\}", site, RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"\{version\}", version, RegexOptions.IgnoreCase);
        return result;
    }
}
