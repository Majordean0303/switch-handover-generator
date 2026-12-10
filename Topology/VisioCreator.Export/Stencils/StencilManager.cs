using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace VisioCreator.Export.Stencils;

public class StencilManager
{
    private readonly ILogger<StencilManager> _logger;
    private readonly List<StencilMasterDefinition> _masters;
    private readonly Dictionary<string, StencilMasterDefinition> _keyMap;
    private List<StencilMasterDefinition>? _customMasters;
    private HashSet<StencilMasterDefinition>? _customMasterSet;

    public string? CustomStencilPath { get; set; }
    public bool HasCustomStencil => !string.IsNullOrEmpty(CustomStencilPath) && _customMasters is { Count: > 0 };
    internal int ConnectorMasterId { get; private set; } = 10;
    internal bool IsCustomMaster(StencilMasterDefinition master) => _customMasterSet?.Contains(master) == true;

    private static string NormalizeKey(string? s) =>
        string.IsNullOrWhiteSpace(s)
            ? string.Empty
            : s.Trim().ToLowerInvariant().Replace(" ", "_").Replace("-", "_");

    public static bool IsSupportedImageFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPngStencilSource(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (Directory.Exists(path)) return true;
        return File.Exists(path) && IsSupportedImageFile(path);
    }

    public static string? ResolvePngPath(
        string? stencilKey,
        string? role,
        IReadOnlyDictionary<string, string>? roleToPngMap,
        string? customStencilPath = null)
    {
        var candidates = BuildLookupCandidates(stencilKey, role);

        if (roleToPngMap is { Count: > 0 })
        {
            foreach (var candidate in candidates)
            {
                if (!roleToPngMap.TryGetValue(candidate, out var mappedPath) || string.IsNullOrWhiteSpace(mappedPath))
                {
                    var normCandidate = NormalizeKey(candidate);
                    mappedPath = roleToPngMap
                        .FirstOrDefault(kvp => NormalizeKey(kvp.Key) == normCandidate && !string.IsNullOrWhiteSpace(kvp.Value))
                        .Value;
                }

                if (!string.IsNullOrWhiteSpace(mappedPath))
                {
                    if (File.Exists(mappedPath) && IsSupportedImageFile(mappedPath))
                        return Path.GetFullPath(mappedPath);

                    if (!Path.IsPathRooted(mappedPath) && !string.IsNullOrWhiteSpace(customStencilPath))
                    {
                        string baseDir = Directory.Exists(customStencilPath)
                            ? customStencilPath
                            : (Path.GetDirectoryName(customStencilPath) ?? string.Empty);
                        if (!string.IsNullOrEmpty(baseDir))
                        {
                            string combined = Path.Combine(baseDir, mappedPath);
                            if (File.Exists(combined) && IsSupportedImageFile(combined))
                                return Path.GetFullPath(combined);
                        }
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(customStencilPath))
        {
            if (Directory.Exists(customStencilPath))
            {
                var imageFiles = Directory.EnumerateFiles(customStencilPath)
                    .Where(IsSupportedImageFile)
                    .ToList();

                if (imageFiles.Count > 0)
                {
                    var normalizedCandidates = candidates
                        .Select(NormalizeKey)
                        .Where(k => !string.IsNullOrEmpty(k))
                        .Distinct(StringComparer.Ordinal)
                        .ToList();

                    foreach (var cand in normalizedCandidates)
                    {
                        var exact = imageFiles.FirstOrDefault(f =>
                            NormalizeKey(Path.GetFileNameWithoutExtension(f)) == cand);
                        if (exact != null)
                            return Path.GetFullPath(exact);
                    }

                    foreach (var cand in normalizedCandidates)
                    {
                        var partial = imageFiles.FirstOrDefault(f =>
                        {
                            var stem = NormalizeKey(Path.GetFileNameWithoutExtension(f));
                            return stem.Length >= 2 && (stem.Contains(cand, StringComparison.Ordinal) || cand.Contains(stem, StringComparison.Ordinal));
                        });
                        if (partial != null)
                            return Path.GetFullPath(partial);
                    }
                }
            }
            else if (File.Exists(customStencilPath) && IsSupportedImageFile(customStencilPath))
            {
                return Path.GetFullPath(customStencilPath);
            }
        }

        return null;
    }

    private static List<string> BuildLookupCandidates(string? stencilKey, string? role)
    {
        var list = new List<string>();
        void AddWithAliases(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            string trimmed = raw.Trim();
            string norm = NormalizeKey(trimmed);
            list.Add(trimmed);
            list.Add(norm);

            switch (norm)
            {
                case "core":
                case "core_switch":
                    list.Add("Core");
                    list.Add("Core Switch");
                    list.Add("core");
                    list.Add("core_switch");
                    break;
                case "distribution":
                case "dist":
                case "dist_switch":
                case "distribution_switch":
                    list.Add("Distribution");
                    list.Add("Distribution Switch");
                    list.Add("distribution");
                    list.Add("dist_switch");
                    list.Add("distribution_switch");
                    list.Add("dist");
                    break;
                case "access":
                case "access_switch":
                    list.Add("Access");
                    list.Add("Access Switch");
                    list.Add("access");
                    list.Add("access_switch");
                    break;
                case "ap":
                case "access_point":
                case "campus_ap":
                    list.Add("AP");
                    list.Add("Access Point");
                    list.Add("Campus AP");
                    list.Add("ap");
                    list.Add("access_point");
                    list.Add("campus_ap");
                    break;
                case "phone":
                case "ip_phone":
                case "ip_phones":
                    list.Add("Phone");
                    list.Add("IP Phone");
                    list.Add("IP Phones");
                    list.Add("phone");
                    list.Add("ip_phone");
                    break;
                case "wlc":
                case "wlc_controller":
                case "wireless_controller":
                case "wireless_controller_(wlc)":
                    list.Add("WLC");
                    list.Add("Wireless Controller");
                    list.Add("WLC Controller");
                    list.Add("wlc");
                    list.Add("wlc_controller");
                    break;
                case "router":
                case "wan":
                    list.Add("Router");
                    list.Add("router");
                    break;
                case "firewall":
                case "fw":
                    list.Add("Firewall");
                    list.Add("firewall");
                    break;
                case "server":
                case "host":
                    list.Add("Server");
                    list.Add("server");
                    break;
                case "printer":
                    list.Add("Printer");
                    list.Add("printer");
                    break;
                case "external":
                case "external_device":
                case "rf_bridge":
                    list.Add("External");
                    list.Add("External Device");
                    list.Add("external");
                    list.Add("rf_bridge");
                    break;
            }
        }

        AddWithAliases(stencilKey);
        AddWithAliases(role);
        return list;
    }

    public StencilManager(ILogger<StencilManager>? logger = null)
    {
        _logger = logger ?? NullLogger<StencilManager>.Instance;
        _masters = StencilMasterDefinition.GetStarterMasters();
        _keyMap = new Dictionary<string, StencilMasterDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var m in _masters)
        {
            if (!string.IsNullOrEmpty(m.StencilKey))
            {
                _keyMap[m.StencilKey] = m;
            }
        }

        // Register robust aliases for role and key lookups
        if (_keyMap.TryGetValue("dist_switch", out var distM))
        {
            _keyMap["distribution_switch"] = distM;
            _keyMap["distribution"] = distM;
            _keyMap["dist"] = distM;
        }
        if (_keyMap.TryGetValue("core_switch", out var coreM))
        {
            _keyMap["core"] = coreM;
        }
        if (_keyMap.TryGetValue("access_switch", out var accessM))
        {
            _keyMap["access"] = accessM;
        }
        if (_keyMap.TryGetValue("ap", out var apM))
        {
            _keyMap["access_point"] = apM;
            _keyMap["campus_ap"] = apM;
        }
        if (_keyMap.TryGetValue("ip_phone", out var phoneM))
        {
            _keyMap["phone"] = phoneM;
            _keyMap["ip_phones"] = phoneM;
        }
        if (_keyMap.TryGetValue("wlc", out var wlcM))
        {
            _keyMap["wlc_controller"] = wlcM;
        }
        if (_keyMap.TryGetValue("server", out var serverM))
        {
            _keyMap["host"] = serverM;
        }
    }

    public IReadOnlyList<StencilMasterDefinition> Masters => _customMasters ?? _masters;

    public bool LoadFromVssx(string vssxPath)
    {
        if (IsPngStencilSource(vssxPath))
        {
            CustomStencilPath = vssxPath;
            _customMasters = null;
            _customMasterSet = null;
            return true;
        }

        if (string.IsNullOrWhiteSpace(vssxPath) || !System.IO.File.Exists(vssxPath))
        {
            _logger.LogWarning("Custom stencil file not found: {Path}", vssxPath);
            return false;
        }

        try
        {
            var mastersList = new List<StencilMasterDefinition>();
            using (var zipStream = new System.IO.FileStream(vssxPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
            using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Read))
            {
                var mastersEntry = archive.Entries.FirstOrDefault(e => e.FullName.TrimStart('/').Replace('\\', '/').Equals("visio/masters/masters.xml", StringComparison.OrdinalIgnoreCase));
                if (mastersEntry == null)
                {
                    var entriesStr = string.Join(", ", archive.Entries.Select(e => e.FullName));
                    _logger.LogWarning("No visio/masters/masters.xml found in {Path}. Entries: {Entries}", vssxPath, entriesStr);
                    return false;
                }

                using var reader = new System.IO.StreamReader(mastersEntry.Open(), System.Text.Encoding.UTF8);
                var xml = reader.ReadToEnd();
                var nt = new System.Xml.NameTable();
                var nsMgr = new System.Xml.XmlNamespaceManager(nt);
                nsMgr.AddNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                var context = new System.Xml.XmlParserContext(nt, nsMgr, null, System.Xml.XmlSpace.None);
                using var xmlReader = System.Xml.XmlReader.Create(new System.IO.StringReader(xml), new System.Xml.XmlReaderSettings { NameTable = nt }, context);
                var doc = System.Xml.Linq.XDocument.Load(xmlReader);

                var relTargets = new Dictionary<string, string>(StringComparer.Ordinal);
                var relsEntry = archive.Entries.FirstOrDefault(e => e.FullName.TrimStart('/').Replace('\\', '/').Equals("visio/masters/_rels/masters.xml.rels", StringComparison.OrdinalIgnoreCase));
                if (relsEntry != null)
                {
                    using var rStream = relsEntry.Open();
                    var relsDoc = System.Xml.Linq.XDocument.Load(rStream);
                    foreach (var rel in relsDoc.Descendants().Where(e => e.Name.LocalName.Equals("Relationship", StringComparison.OrdinalIgnoreCase)))
                    {
                        var rId = (string?)rel.Attribute("Id");
                        var target = (string?)rel.Attribute("Target");
                        if (!string.IsNullOrWhiteSpace(rId) && !string.IsNullOrWhiteSpace(target))
                        {
                            var normalized = target.Replace('\\', '/').TrimStart('/');
                            if (!normalized.StartsWith("visio/", StringComparison.OrdinalIgnoreCase))
                                normalized = "visio/masters/" + normalized;
                            relTargets[rId] = normalized;
                        }
                    }
                }

                int idx = 1;
                foreach (var mElem in doc.Descendants().Where(e => e.Name.LocalName.Equals("Master", StringComparison.OrdinalIgnoreCase)))
                {
                    var idAttr = mElem.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("ID", StringComparison.OrdinalIgnoreCase))?.Value;
                    int id = int.TryParse(idAttr, out var parsedId) ? parsedId : idx++;

                    string name = mElem.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("Name", StringComparison.OrdinalIgnoreCase))?.Value ?? $"Master {id}";
                    string nameU = mElem.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("NameU", StringComparison.OrdinalIgnoreCase))?.Value ?? name;

                    double w = 2.4, h = 1.0;
                    var pwCell = mElem.Descendants().FirstOrDefault(c => c.Name.LocalName == "Cell" && (string?)c.Attributes().FirstOrDefault(a => a.Name.LocalName == "N")?.Value == "PageWidth");
                    if (pwCell != null)
                    {
                        var valStr = pwCell.Attributes().FirstOrDefault(a => a.Name.LocalName == "V")?.Value;
                        if (double.TryParse(valStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pw))
                            w = pw;
                    }

                    var phCell = mElem.Descendants().FirstOrDefault(c => c.Name.LocalName == "Cell" && (string?)c.Attributes().FirstOrDefault(a => a.Name.LocalName == "N")?.Value == "PageHeight");
                    if (phCell != null)
                    {
                        var valStr = phCell.Attributes().FirstOrDefault(a => a.Name.LocalName == "V")?.Value;
                        if (double.TryParse(valStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ph))
                            h = ph;
                    }

                    int connPointCount = 0;
                    var relElem = mElem.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("Rel", StringComparison.OrdinalIgnoreCase));
                    var rIdAttr = relElem?.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("id", StringComparison.OrdinalIgnoreCase))?.Value;
                    if (!string.IsNullOrWhiteSpace(rIdAttr) && relTargets.TryGetValue(rIdAttr, out var masterPartPath))
                    {
                        var masterPartEntry = archive.Entries.FirstOrDefault(e => e.FullName.TrimStart('/').Replace('\\', '/').Equals(masterPartPath, StringComparison.OrdinalIgnoreCase));
                        if (masterPartEntry != null)
                        {
                            using var mStream = masterPartEntry.Open();
                            var mDoc = System.Xml.Linq.XDocument.Load(mStream);
                            var firstShape = mDoc.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals("Shape", StringComparison.OrdinalIgnoreCase));
                            if (firstShape != null)
                            {
                                var connRows = firstShape.Elements()
                                    .Where(e => e.Name.LocalName.Equals("Section", StringComparison.OrdinalIgnoreCase) &&
                                                string.Equals((string?)e.Attribute("N"), "Connection", StringComparison.OrdinalIgnoreCase))
                                    .SelectMany(s => s.Elements().Where(r => r.Name.LocalName.Equals("Row", StringComparison.OrdinalIgnoreCase)))
                                    .ToList();
                                if (connRows.Count > 0)
                                {
                                    int maxIx = connRows.Count - 1;
                                    foreach (var row in connRows)
                                    {
                                        if (int.TryParse((string?)row.Attribute("IX"), out int parsedIx) && parsedIx > maxIx)
                                            maxIx = parsedIx;
                                    }
                                    connPointCount = Math.Max(connRows.Count, maxIx + 1);
                                }
                            }
                        }
                    }

                    string key = name.ToLowerInvariant().Replace(" ", "_").Replace("-", "_");

                    mastersList.Add(new StencilMasterDefinition
                    {
                        Id = id,
                        Name = name,
                        NameU = nameU,
                        StencilKey = key,
                        DefaultWidth = w,
                        DefaultHeight = h,
                        ConnectionPointCount = connPointCount,
                        FillColor = "#2563EB",
                        LineColor = "#1D4ED8"
                    });
                }
            }

            if (mastersList.Count > 0)
            {
                if (mastersList.Select(master => master.Id).Distinct().Count() != mastersList.Count)
                    return false;
                ConnectorMasterId = checked(mastersList.Max(master => master.Id) + 1);
                _customMasters = mastersList;
                _customMasterSet = mastersList.ToHashSet();
                CustomStencilPath = vssxPath;
                _logger.LogInformation("Loaded {Count} masters from custom stencil {Path}", mastersList.Count, vssxPath);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load custom stencil from {Path}", vssxPath);
        }
        return false;
    }

    public StencilMasterDefinition ResolveMaster(string? stencilKey, Dictionary<string, string>? customMap = null, string? roleFallback = null)
    {
        var currentMasters = Masters;

        static string Norm(string s) => s.Trim().ToLowerInvariant().Replace(" ", "_").Replace("-", "_");

        // 1. Check custom map override first if provided
        if (customMap != null && customMap.Count > 0)
        {
            var candidateKeys = new List<string>();
            if (!string.IsNullOrWhiteSpace(stencilKey))
            {
                candidateKeys.Add(stencilKey);
                candidateKeys.Add(Norm(stencilKey));
            }
            if (!string.IsNullOrWhiteSpace(roleFallback))
            {
                candidateKeys.Add(roleFallback);
                candidateKeys.Add(Norm(roleFallback));
                candidateKeys.Add(roleFallback.Trim());
            }

            foreach (var key in candidateKeys)
            {
                if (!customMap.TryGetValue(key, out var masterName))
                    masterName = customMap.FirstOrDefault(pair => Norm(pair.Key) == Norm(key)).Value;
                if (!string.IsNullOrWhiteSpace(masterName))
                {
                    // Match master by Name, NameU, StencilKey
                    var match = currentMasters.FirstOrDefault(m =>
                        m.Name.Equals(masterName, StringComparison.OrdinalIgnoreCase) ||
                        m.NameU.Equals(masterName, StringComparison.OrdinalIgnoreCase) ||
                        m.StencilKey.Equals(masterName, StringComparison.OrdinalIgnoreCase) ||
                        Norm(m.StencilKey) == Norm(masterName));

                    if (match != null) return match;

                    // Fallback to partial name match
                    var partialMatches = currentMasters.Where(m =>
                        m.Name.Contains(masterName, StringComparison.OrdinalIgnoreCase) ||
                        m.NameU.Contains(masterName, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                    if (partialMatches.Length == 1) return partialMatches[0];
                }
            }
        }

        // 2. Direct stencil key lookup
        if (!string.IsNullOrWhiteSpace(stencilKey))
        {
            if (_customMasters != null)
            {
                var match = _customMasters.FirstOrDefault(m =>
                    m.StencilKey.Equals(stencilKey, StringComparison.OrdinalIgnoreCase) ||
                    m.Name.Equals(stencilKey, StringComparison.OrdinalIgnoreCase) ||
                    m.NameU.Equals(stencilKey, StringComparison.OrdinalIgnoreCase) ||
                    Norm(m.StencilKey) == Norm(stencilKey) ||
                    Norm(m.Name) == Norm(stencilKey));
                if (match != null) return match;
            }
            else if (_keyMap.TryGetValue(stencilKey, out var master) || _keyMap.TryGetValue(Norm(stencilKey), out master))
            {
                return master;
            }
        }

        // 3. Fallback based on Role
        if (!string.IsNullOrWhiteSpace(roleFallback))
        {
            if (_customMasters != null)
            {
                var roleMatch = _customMasters.FirstOrDefault(m =>
                    Norm(m.Name) == Norm(roleFallback) || Norm(m.NameU) == Norm(roleFallback));
                if (roleMatch != null) return roleMatch;
            }

            var roleKey = Norm(roleFallback) switch
            {
                "core" or "core_switch" => "core_switch",
                "distribution" or "dist" or "dist_switch" or "distribution_switch" => "dist_switch",
                "access" or "access_switch" => "access_switch",
                "ap" or "campus_ap" or "access_point" => "ap",
                "printer" => "printer",
                "router" or "wan" => "router",
                "firewall" or "fw" => "firewall",
                "wlc" or "wlc_controller" => "wlc",
                "phone" or "ip_phone" or "ip_phones" => "ip_phone",
                "server" or "host" => "server",
                "external" => "external",
                _ => null
            };

            if (roleKey != null && _keyMap.TryGetValue(roleKey, out var roleMaster))
            {
                return roleMaster;
            }
        }

        _logger.LogWarning("Unknown or missing stencil key '{Key}'. Falling back to 'generic' shape.", stencilKey ?? "<null>");
        return _keyMap.TryGetValue("generic", out var genMaster) ? genMaster : currentMasters[0];
    }

    public void GenerateStarterStencil(string outputPath)
    {
        var outputDir = System.IO.Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !System.IO.Directory.Exists(outputDir))
        {
            System.IO.Directory.CreateDirectory(outputDir);
        }

        if (System.IO.File.Exists(outputPath))
        {
            System.IO.File.Delete(outputPath);
        }

        using var zipStream = new System.IO.FileStream(outputPath, System.IO.FileMode.Create);
        using var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create);

        // 1. [Content_Types].xml for Stencil (.vssx)
        var ctSb = new System.Text.StringBuilder();
        ctSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        ctSb.AppendLine("<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>");
        ctSb.AppendLine("  <Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml' />");
        ctSb.AppendLine("  <Default Extension='xml' ContentType='application/xml' />");
        ctSb.AppendLine("  <Override PartName='/visio/document.xml' ContentType='application/vnd.ms-visio.stencil.main+xml' />");
        ctSb.AppendLine("  <Override PartName='/visio/masters/masters.xml' ContentType='application/vnd.ms-visio.masters+xml' />");
        for (int i = 1; i <= _masters.Count; i++)
        {
            ctSb.AppendLine($"  <Override PartName='/visio/masters/master{i}.xml' ContentType='application/vnd.ms-visio.master+xml' />");
        }
        ctSb.AppendLine("</Types>");
        AddEntry(archive, "[Content_Types].xml", ctSb.ToString());

        // 2. _rels/.rels
        AddEntry(archive, "_rels/.rels", "<?xml version='1.0' encoding='utf-8'?>\n<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>\n  <Relationship Id='rId1' Type='http://schemas.microsoft.com/visio/2010/relationships/document' Target='visio/document.xml' />\n</Relationships>");

        // 3. visio/_rels/document.xml.rels
        AddEntry(archive, "visio/_rels/document.xml.rels", "<?xml version='1.0' encoding='utf-8'?>\n<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>\n  <Relationship Id='rId1' Type='http://schemas.microsoft.com/visio/2010/relationships/masters' Target='masters/masters.xml' />\n</Relationships>");

        // 4. visio/document.xml
        AddEntry(archive, "visio/document.xml", "<?xml version='1.0' encoding='utf-8'?>\n<VisioDocument xmlns='http://schemas.microsoft.com/office/visio/2012/main'>\n  <DocumentSheet NameU='TheDoc' Name='TheDoc'><Cell N='OutputFormat' V='0'/></DocumentSheet>\n</VisioDocument>");

        // 5. visio/masters/_rels/masters.xml.rels
        var relsSb = new System.Text.StringBuilder();
        relsSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>\n<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>");
        for (int i = 0; i < _masters.Count; i++)
        {
            relsSb.AppendLine($"  <Relationship Id='rId{i + 1}' Type='http://schemas.microsoft.com/visio/2010/relationships/master' Target='master{i + 1}.xml' />");
        }
        relsSb.AppendLine("</Relationships>");
        AddEntry(archive, "visio/masters/_rels/masters.xml.rels", relsSb.ToString());

        // 6. visio/masters/masters.xml
        var mastersSb = new System.Text.StringBuilder();
        mastersSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>\n<Masters xmlns='http://schemas.microsoft.com/office/visio/2012/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>");
        for (int i = 0; i < _masters.Count; i++)
        {
            var m = _masters[i];
            mastersSb.AppendLine($"  <Master ID='{m.Id}' NameU='{System.Security.SecurityElement.Escape(m.NameU)}' Name='{System.Security.SecurityElement.Escape(m.Name)}'>");
            mastersSb.AppendLine("    <PageSheet LineStyle='0' FillStyle='0' TextStyle='0'>");
            mastersSb.AppendLine($"      <Cell N='PageWidth' V='{m.DefaultWidth}'/>");
            mastersSb.AppendLine($"      <Cell N='PageHeight' V='{m.DefaultHeight}'/>");
            mastersSb.AppendLine("    </PageSheet>");
            mastersSb.AppendLine($"    <Rel r:id='rId{i + 1}'/>");
            mastersSb.AppendLine("  </Master>");
        }
        mastersSb.AppendLine("</Masters>");
        AddEntry(archive, "visio/masters/masters.xml", mastersSb.ToString());

        // 7. Each master{i}.xml
        for (int i = 0; i < _masters.Count; i++)
        {
            var m = _masters[i];
            var invW = m.DefaultWidth.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            var invH = m.DefaultHeight.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            var invPinX = (m.DefaultWidth * 0.5).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            var invPinY = (m.DefaultHeight * 0.5).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            var mSb = new System.Text.StringBuilder();
            mSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>\n<MasterContents xmlns='http://schemas.microsoft.com/office/visio/2012/main'>\n  <Shapes>");
            mSb.AppendLine($"    <Shape ID='5' Type='Shape' NameU='{System.Security.SecurityElement.Escape(m.NameU)}'>");
            mSb.AppendLine($"      <Cell N='PinX' V='{invPinX}'/><Cell N='PinY' V='{invPinY}'/>");
            mSb.AppendLine($"      <Cell N='Width' V='{invW}'/><Cell N='Height' V='{invH}'/>");
            mSb.AppendLine($"      <Cell N='LocPinX' V='{invPinX}' F='Width*0.5'/><Cell N='LocPinY' V='{invPinY}' F='Height*0.5'/>");
            mSb.AppendLine($"      <Cell N='FillForegnd' V='{m.FillColor}'/><Cell N='LineColor' V='{m.LineColor}'/>");
            if (m.ConnectionPoints.Count > 0)
            {
                mSb.AppendLine("      <Section N='Connection'>");
                for (int cIdx = 0; cIdx < m.ConnectionPoints.Count; cIdx++)
                {
                    var cp = m.ConnectionPoints[cIdx];
                    mSb.AppendLine($"        <Row T='Connection' N='{cIdx + 1}' IX='{cIdx}'><Cell N='X' V='{cp.X.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}' F='{cp.FormulaX}'/><Cell N='Y' V='{cp.Y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}' F='{cp.FormulaY}'/><Cell N='DirX' V='{cp.DirX}'/><Cell N='DirY' V='{cp.DirY}'/><Cell N='Type' V='0'/></Row>");
                }
                mSb.AppendLine("      </Section>");
            }
            mSb.AppendLine($"      <Section N='Geometry' IX='0'><Cell N='NoFill' V='0'/><Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row><Row T='LineTo' IX='2'><Cell N='X' V='{invW}' F='Width*1'/><Cell N='Y' V='0'/></Row><Row T='LineTo' IX='3'><Cell N='X' V='{invW}' F='Width*1'/><Cell N='Y' V='{invH}' F='Height*1'/></Row><Row T='LineTo' IX='4'><Cell N='X' V='0'/><Cell N='Y' V='{invH}' F='Height*1'/></Row><Row T='LineTo' IX='5'><Cell N='X' V='0' F='Geometry1.X1'/><Cell N='Y' V='0' F='Geometry1.Y1'/></Row></Section>");
            mSb.AppendLine("    </Shape>\n  </Shapes>\n</MasterContents>");
            AddEntry(archive, $"visio/masters/master{i + 1}.xml", mSb.ToString());
        }

        _logger.LogInformation("Generated starter stencil at {Path}", outputPath);
    }

    private void AddEntry(System.IO.Compression.ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName, System.IO.Compression.CompressionLevel.Optimal);
        using var writer = new System.IO.StreamWriter(entry.Open(), System.Text.Encoding.UTF8);
        writer.Write(content);
    }
}
