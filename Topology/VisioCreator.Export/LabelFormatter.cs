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
                    lines.Add(new LabelLine(
                        Key: "Hostname",
                        Text: expanded,
                        FontSizeInches: "0.110",
                        VisioStyle: 1,
                        DarkCardColor: "#FFFFFF",
                        LightCompanionColor: "#0F172A",
                        IsMonospace: isMonoToken,
                        IsBadge: false));
                }
                else if (isModelToken)
                {
                    lines.Add(new LabelLine(
                        Key: "Model",
                        Text: expanded,
                        FontSizeInches: "0.090",
                        VisioStyle: 1,
                        DarkCardColor: "#93C5FD",
                        LightCompanionColor: "#1E40AF",
                        IsMonospace: false,
                        IsBadge: true));
                }
                else
                {
                    lines.Add(new LabelLine(
                        Key: $"Custom_{i}",
                        Text: expanded,
                        FontSizeInches: isIpToken ? "0.092" : "0.085",
                        VisioStyle: 0,
                        DarkCardColor: "#CBD5E1",
                        LightCompanionColor: "#334155",
                        IsMonospace: isMonoToken,
                        IsBadge: false));
                }
            }

            return lines;
        }

        if (options.ShowHostname && !string.IsNullOrWhiteSpace(hostText))
        {
            lines.Add(new LabelLine(
                Key: "Hostname",
                Text: hostText,
                FontSizeInches: "0.110",
                VisioStyle: 1,
                DarkCardColor: "#FFFFFF",
                LightCompanionColor: "#0F172A",
                IsMonospace: false,
                IsBadge: false));
        }

        if (options.ShowIpAddress && !string.IsNullOrWhiteSpace(ipText))
        {
            lines.Add(new LabelLine(
                Key: "IP",
                Text: ipText,
                FontSizeInches: "0.092",
                VisioStyle: 0,
                DarkCardColor: "#CBD5E1",
                LightCompanionColor: "#334155",
                IsMonospace: true,
                IsBadge: false));
        }

        string? emittedModelText = null;
        LabelLine? deferredLeafModelLine = null;
        if (options.ShowModel && !string.IsNullOrWhiteSpace(rawModel))
        {
            bool isRedundantLeafModel = isLeaf &&
                (string.Equals(rawModel, roleText, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(rawModel, "AP", StringComparison.OrdinalIgnoreCase));

            var modelLine = new LabelLine(
                Key: "Model",
                Text: rawModel,
                FontSizeInches: "0.090",
                VisioStyle: 1,
                DarkCardColor: "#93C5FD",
                LightCompanionColor: "#1E40AF",
                IsMonospace: false,
                IsBadge: true);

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

        if (options.ShowRole && !string.IsNullOrWhiteSpace(roleText))
        {
            if (!string.Equals(roleText, emittedModelText, StringComparison.OrdinalIgnoreCase))
            {
                lines.Add(new LabelLine(
                    Key: "Role",
                    Text: roleText,
                    FontSizeInches: "0.085",
                    VisioStyle: 0,
                    DarkCardColor: "#94A3B8",
                    LightCompanionColor: "#475569",
                    IsMonospace: false,
                    IsBadge: false));
            }
        }

        if (options.ShowLocation && !string.IsNullOrWhiteSpace(dev?.Location))
        {
            lines.Add(new LabelLine(
                Key: "Location",
                Text: dev.Location!,
                FontSizeInches: "0.085",
                VisioStyle: 0,
                DarkCardColor: "#CBD5E1",
                LightCompanionColor: "#475569",
                IsMonospace: false,
                IsBadge: false));
        }

        if (options.ShowSerialNumber && !string.IsNullOrWhiteSpace(serialText))
        {
            lines.Add(new LabelLine(
                Key: "Serial",
                Text: $"SN: {serialText}",
                FontSizeInches: "0.082",
                VisioStyle: 0,
                DarkCardColor: "#94A3B8",
                LightCompanionColor: "#475569",
                IsMonospace: true,
                IsBadge: false));
        }

        if (options.ShowSoftwareVersion && !string.IsNullOrWhiteSpace(versionText))
        {
            lines.Add(new LabelLine(
                Key: "Version",
                Text: $"Ver: {versionText}",
                FontSizeInches: "0.082",
                VisioStyle: 0,
                DarkCardColor: "#94A3B8",
                LightCompanionColor: "#475569",
                IsMonospace: true,
                IsBadge: false));
        }

        if (lines.Count == 0 && deferredLeafModelLine.HasValue)
        {
            lines.Add(deferredLeafModelLine.Value);
        }

        return lines;
    }

    public static (IReadOnlyList<LabelLine> InsideLines, IReadOnlyList<LabelLine> BelowLines) ResolvePlacement(
        Device? dev,
        string fallbackId,
        string effectiveRole,
        DiagramLabelOptions? labelOptions,
        bool isLeaf,
        bool canvasCardStyle,
        bool hasPngStencil,
        bool isCustomMaster)
    {
        var options = labelOptions ?? new DiagramLabelOptions();
        var lines = FormatLines(dev, fallbackId, effectiveRole, options, isLeaf);
        string modelFallback = !string.IsNullOrWhiteSpace(dev?.Model) ? dev.Model! : effectiveRole;
        return ResolvePlacement(lines, options, canvasCardStyle, hasPngStencil, isCustomMaster, modelFallback);
    }

    public static (IReadOnlyList<LabelLine> InsideLines, IReadOnlyList<LabelLine> BelowLines) ResolvePlacement(
        IReadOnlyList<LabelLine> lines,
        DiagramLabelOptions? labelOptions,
        bool canvasCardStyle,
        bool hasPngStencil,
        bool isCustomMaster,
        string? effectiveRoleOrModel = null)
    {
        var options = labelOptions ?? new DiagramLabelOptions();

        if (canvasCardStyle)
        {
            if (options.Placement == LabelPlacementMode.BelowShape && lines.Count > 1)
            {
                int primaryIdx = -1;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].Key is "Hostname" or "Model")
                    {
                        primaryIdx = i;
                        break;
                    }
                }
                if (primaryIdx < 0) primaryIdx = 0;

                var inside = new List<LabelLine> { lines[primaryIdx] };
                var below = lines.Where((_, idx) => idx != primaryIdx).ToList();
                return (inside, below);
            }

            return (lines, Array.Empty<LabelLine>());
        }

        // Non-card style (Stencil / Master / PNG mode)
        if (options.Placement == LabelPlacementMode.InsideShape)
        {
            return (lines, Array.Empty<LabelLine>());
        }

        if (options.Placement == LabelPlacementMode.BelowShape ||
            (options.Placement == LabelPlacementMode.Auto && (hasPngStencil || isCustomMaster)))
        {
            return (Array.Empty<LabelLine>(), lines);
        }

        // SplitModelInside OR (Auto && !hasPngStencil && !isCustomMaster)
        var insideLines = new List<LabelLine>();
        var belowLines = new List<LabelLine>();

        foreach (var line in lines)
        {
            if (string.Equals(line.Key, "Model", StringComparison.OrdinalIgnoreCase))
                insideLines.Add(line);
            else
                belowLines.Add(line);
        }

        if (insideLines.Count == 0 &&
            options.ShowModel &&
            string.IsNullOrWhiteSpace(options.CustomTextTemplate) &&
            !string.IsNullOrWhiteSpace(effectiveRoleOrModel))
        {
            insideLines.Add(new LabelLine(
                Key: "Model",
                Text: effectiveRoleOrModel!,
                FontSizeInches: "0.090",
                VisioStyle: 1,
                DarkCardColor: "#93C5FD",
                LightCompanionColor: "#1E40AF",
                IsMonospace: false,
                IsBadge: true));
        }

        return (insideLines, belowLines);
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
