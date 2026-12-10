using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;
using VisioCreator.Core.Models;
using VisioCreator.Export.Abstractions;
using VisioCreator.Export.Configuration;
using VisioCreator.Export.Stencils;

namespace VisioCreator.Export.OpenXml;

// Synced with Network Health Reporter NetHealth.Core/Topology/Export/OpenXmlVisioExporter.cs (2026-12-11).

public class OpenXmlVisioExporter : IVisioExporter
{
    private readonly ILogger<OpenXmlVisioExporter> _logger;
    private readonly StencilManager _stencilManager;

    private int ConnectorMasterId => _stencilManager.HasCustomStencil ? _stencilManager.ConnectorMasterId : 10;

    private bool IsCustomMaster(StencilMasterDefinition master) =>
        _stencilManager.IsCustomMaster(master);

    private int EmittedMasterConnectionCount(StencilMasterDefinition master, bool canvasCardStyle)
    {
        if (canvasCardStyle) return 0;
        if (IsCustomMaster(master)) return master.ConnectionPointCount;
        return _stencilManager.HasCustomStencil ? 0 : master.ConnectionPoints.Count;
    }

    private string DeviceShapeAttributes(StencilMasterDefinition master)
    {
        if (IsCustomMaster(master)) return $"Master='{master.Id}' Type='Shape'";
        var masterReference = _stencilManager.HasCustomStencil ? "" : $"Master='{master.Id}' ";
        return masterReference + "Type='Shape' LineStyle='3' FillStyle='3' TextStyle='3'";
    }

    public OpenXmlVisioExporter(ILogger<OpenXmlVisioExporter>? logger = null, StencilManager? stencilManager = null)
    {
        _logger = logger ?? NullLogger<OpenXmlVisioExporter>.Instance;
        _stencilManager = stencilManager ?? new StencilManager();
    }

    private void WriteContentTypes(ZipArchive archive, int pageCount, int masterCount, bool includeImageExtensions = false)
    {
        var sb = new StringBuilder();
        var emittedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "rels", "xml" };
        sb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        sb.AppendLine("<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>");
        sb.AppendLine("  <Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml' />");
        sb.AppendLine("  <Default Extension='xml' ContentType='application/xml' />");
        sb.AppendLine("  <Override PartName='/visio/document.xml' ContentType='application/vnd.ms-visio.drawing.main+xml' />");
        sb.AppendLine("  <Override PartName='/visio/windows.xml' ContentType='application/vnd.ms-visio.windows+xml' />");
        sb.AppendLine("  <Override PartName='/visio/masters/masters.xml' ContentType='application/vnd.ms-visio.masters+xml' />");
        sb.AppendLine("  <Override PartName='/visio/pages/pages.xml' ContentType='application/vnd.ms-visio.pages+xml' />");

        if (_stencilManager.HasCustomStencil)
        {
            using var source = ZipFile.OpenRead(_stencilManager.CustomStencilPath!);
            var types = ReadPart(source, "[Content_Types].xml");
            foreach (var type in types.Root!.Elements())
            {
                string? part = (string?)type.Attribute("PartName");
                string? extension = (string?)type.Attribute("Extension");
                if (part is not null && IsStencilPart(part.TrimStart('/')) &&
                    !part.Equals("/visio/masters/masters.xml", StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine(type.ToString(SaveOptions.DisableFormatting));
                else if (extension is not null && emittedExtensions.Add(extension))
                    sb.AppendLine(type.ToString(SaveOptions.DisableFormatting));
            }
            sb.AppendLine($"  <Override PartName='/visio/masters/{CustomConnectorPart}' ContentType='application/vnd.ms-visio.master+xml' />");
        }
        else
        {
            for (int i = 1; i <= masterCount; i++)
                sb.AppendLine($"  <Override PartName='/visio/masters/master{i}.xml' ContentType='application/vnd.ms-visio.master+xml' />");
        }

        if (includeImageExtensions)
        {
            if (emittedExtensions.Add("png"))
                sb.AppendLine("  <Default Extension='png' ContentType='image/png' />");
            if (emittedExtensions.Add("jpg"))
                sb.AppendLine("  <Default Extension='jpg' ContentType='image/jpeg' />");
            if (emittedExtensions.Add("jpeg"))
                sb.AppendLine("  <Default Extension='jpeg' ContentType='image/jpeg' />");
        }

        for (int i = 1; i <= pageCount; i++)
        {
            sb.AppendLine($"  <Override PartName='/visio/pages/page{i}.xml' ContentType='application/vnd.ms-visio.page+xml' />");
        }

        sb.AppendLine("</Types>");
        AddZipEntry(archive, "[Content_Types].xml", sb.ToString());
    }

    private void WriteRootRels(ZipArchive archive)
    {
        var xml = "<?xml version='1.0' encoding='utf-8'?>\n" +
                  "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>\n" +
                  "  <Relationship Id='rId1' Type='http://schemas.microsoft.com/visio/2010/relationships/document' Target='visio/document.xml' />\n" +
                  "</Relationships>";
        AddZipEntry(archive, "_rels/.rels", xml);
    }

    private void WriteDocumentRels(ZipArchive archive)
    {
        var xml = "<?xml version='1.0' encoding='utf-8'?>\n" +
                  "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>\n" +
                  "  <Relationship Id='rId1' Type='http://schemas.microsoft.com/visio/2010/relationships/pages' Target='pages/pages.xml' />\n" +
                  "  <Relationship Id='rId2' Type='http://schemas.microsoft.com/visio/2010/relationships/masters' Target='masters/masters.xml' />\n" +
                  "  <Relationship Id='rId3' Type='http://schemas.microsoft.com/visio/2010/relationships/windows' Target='windows.xml' />\n" +
                  "</Relationships>";
        AddZipEntry(archive, "visio/_rels/document.xml.rels", xml);
    }

    private void WriteDocumentXml(ZipArchive archive)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        sb.AppendLine("<VisioDocument xmlns='http://schemas.microsoft.com/office/visio/2012/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' xml:space='preserve'>");
        sb.AppendLine("  <DocumentSettings>");
        sb.AppendLine("    <GlueSettings>9</GlueSettings>");
        sb.AppendLine("    <SnapSettings>65535</SnapSettings>");
        sb.AppendLine("    <SnapExtensions>34</SnapExtensions>");
        sb.AppendLine("  </DocumentSettings>");
        sb.AppendLine("  <Colors/>");
        sb.AppendLine("  <FaceNames>");
        sb.AppendLine("    <FaceName NameU='Calibri' UnicodeRanges='-469750017 -1040178053 9 0' CharSets='536871423 0' Panose='2 15 5 2 2 2 4 3 2 4' Flags='357'/>");
        sb.AppendLine("  </FaceNames>");
        sb.AppendLine("  <StyleSheets>");
        sb.AppendLine("    <StyleSheet ID='0' NameU='No Style' Name='No Style'>");
        sb.AppendLine("      <Cell N='EnableFillProps' V='1'/>");
        sb.AppendLine("      <Cell N='EnableLineProps' V='1'/>");
        sb.AppendLine("      <Cell N='EnableTextProps' V='1'/>");
        sb.AppendLine("    </StyleSheet>");
        sb.AppendLine("    <StyleSheet ID='3' NameU='Normal' Name='Normal'>");
        sb.AppendLine("      <Cell N='EnableFillProps' V='1'/>");
        sb.AppendLine("      <Cell N='EnableLineProps' V='1'/>");
        sb.AppendLine("      <Cell N='EnableTextProps' V='1'/>");
        sb.AppendLine("      <Cell N='LineWeight' V='0.01'/>");
        sb.AppendLine("      <Cell N='LineColor' V='#333333'/>");
        sb.AppendLine("      <Cell N='FillForegnd' V='#FFFFFF'/>");
        sb.AppendLine("      <Cell N='VerticalAlign' V='1'/>");
        sb.AppendLine("      <Section N='Character'>");
        AppendCharacterRow(sb, "        ", 0, "0.11", 0, "#1A1A1A");
        sb.AppendLine("      </Section>");
        sb.AppendLine("      <Section N='Paragraph'>");
        AppendParagraphRow(sb, "        ", 0, "1", "0");
        sb.AppendLine("      </Section>");
        sb.AppendLine("    </StyleSheet>");
        sb.AppendLine("  </StyleSheets>");
        sb.AppendLine("  <DocumentSheet NameU='TheDoc' Name='TheDoc'>");
        sb.AppendLine("    <Cell N='OutputFormat' V='0'/>");
        sb.AppendLine("  </DocumentSheet>");
        sb.AppendLine("</VisioDocument>");
        string documentXml = sb.ToString();
        if (_stencilManager.HasCustomStencil)
        {
            using var source = ZipFile.OpenRead(_stencilManager.CustomStencilPath!);
            var sourceDocument = ReadPart(source, "visio/document.xml");
            var document = XDocument.Parse(documentXml);
            var ns = document.Root!.Name.Namespace;
            foreach (var sectionName in new[] { "Colors", "FaceNames", "StyleSheets" })
            {
                var custom = sourceDocument.Root?.Element(ns + sectionName);
                var target = document.Root.Element(ns + sectionName)!;
                if (custom is null) continue;
                if (sectionName == "StyleSheets")
                {
                    var customIds = custom.Elements().Select(style => (string?)style.Attribute("ID")).ToHashSet();
                    target.Elements().Where(style => customIds.Contains((string?)style.Attribute("ID"))).Remove();
                    target.Add(custom.Elements());
                }
                else if (sectionName == "FaceNames")
                {
                    var existingNames = custom.Elements()
                        .Select(f => (string?)f.Attribute("NameU") ?? (string?)f.Attribute("Name"))
                        .Where(n => !string.IsNullOrEmpty(n))
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var merged = new XElement(custom);
                    if (!existingNames.Contains("Calibri"))
                        merged.Add(new XElement(target.Elements().First()));
                    target.ReplaceWith(merged);
                }
                else
                {
                    target.ReplaceWith(new XElement(custom));
                }
            }
            documentXml = document.ToString(SaveOptions.DisableFormatting);
        }
        AddZipEntry(archive, "visio/document.xml", documentXml);
    }

    private void WriteWindowsXml(ZipArchive archive)
    {
        var xml = "<?xml version='1.0' encoding='utf-8'?>\n" +
                  "<Windows xmlns='http://schemas.microsoft.com/office/visio/2012/main'>\n" +
                  "  <Window ID='0' WindowType='Drawing' WindowState='1073741824'>\n" +
                  "    <ShowRulers>1</ShowRulers>\n" +
                  "    <ShowGrid>1</ShowGrid>\n" +
                  "    <ShowPageBreaks>0</ShowPageBreaks>\n" +
                  "    <ShowGuides>1</ShowGuides>\n" +
                  "    <ShowConnectionPoints>1</ShowConnectionPoints>\n" +
                  "    <GlueOn>1</GlueOn>\n" +
                  "    <SnapOn>1</SnapOn>\n" +
                  "  </Window>\n" +
                  "</Windows>";
        AddZipEntry(archive, "visio/windows.xml", xml);
    }

    private const string MastersPart = "visio/masters/masters.xml";
    private const string MasterRelationshipsPart = "visio/masters/_rels/masters.xml.rels";
    private const string CustomConnectorPart = "visiocreator-dynamic-connector.xml";

    private static bool IsStencilPart(string name) =>
        name.StartsWith("visio/masters/", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("visio/media/", StringComparison.OrdinalIgnoreCase);

    private static XDocument ReadPart(ZipArchive archive, string name)
    {
        var entry = archive.Entries.FirstOrDefault(item => item.FullName.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Custom stencil is missing {name}.");
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    private void CopyCustomMasters(ZipArchive archive, string vssxPath)
    {
        using var srcStream = new FileStream(vssxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var srcZip = new ZipArchive(srcStream, ZipArchiveMode.Read);
        var masters = ReadPart(srcZip, MastersPart);
        var relationships = ReadPart(srcZip, MasterRelationshipsPart);
        var masterRoot = masters.Root!;
        var relRoot = relationships.Root!;
        XNamespace relAttributeNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var ids = relRoot.Elements().Select(element => (string?)element.Attribute("Id")).ToHashSet(StringComparer.Ordinal);
        int relationNumber = 1;
        while (ids.Contains($"rId{relationNumber}")) relationNumber++;
        string connectorRelation = $"rId{relationNumber}";

        var masterNs = masterRoot.Name.Namespace;
        masterRoot.Add(new XElement(masterNs + "Master",
            new XAttribute("ID", ConnectorMasterId),
            new XAttribute("Name", "Visio Creator Connector"),
            new XAttribute("NameU", "Visio Creator Connector"),
            new XElement(masterNs + "Rel", new XAttribute(relAttributeNs + "id", connectorRelation))));
        relRoot.Add(new XElement(relRoot.Name.Namespace + "Relationship",
            new XAttribute("Id", connectorRelation),
            new XAttribute("Type", "http://schemas.microsoft.com/visio/2010/relationships/master"),
            new XAttribute("Target", CustomConnectorPart)));

        foreach (var entry in srcZip.Entries)
        {
            if (!IsStencilPart(entry.FullName) || entry.Name.Length == 0 ||
                entry.FullName.Equals(MastersPart, StringComparison.OrdinalIgnoreCase) ||
                entry.FullName.Equals(MasterRelationshipsPart, StringComparison.OrdinalIgnoreCase))
                continue;
            if (entry.FullName.Equals($"visio/masters/{CustomConnectorPart}", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The custom stencil contains a reserved connector part name.");

            var target = archive.CreateEntry(entry.FullName, CompressionLevel.Optimal);
            using var inStream = entry.Open();
            using var outStream = target.Open();
            inStream.CopyTo(outStream);
        }

        AddZipEntry(archive, MastersPart, masters.ToString(SaveOptions.DisableFormatting));
        AddZipEntry(archive, MasterRelationshipsPart, relationships.ToString(SaveOptions.DisableFormatting));
        var mSb = new StringBuilder();
        mSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        mSb.AppendLine("<MasterContents xmlns='http://schemas.microsoft.com/office/visio/2012/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' xml:space='preserve'>");
        mSb.AppendLine("  <Shapes>");
        mSb.AppendLine("    <Shape ID='5' Type='Shape' NameU='Dynamic connector' LineStyle='3' FillStyle='3' TextStyle='3'>");
        mSb.AppendLine("      <Cell N='PinX' V='0' F='GUARD((BeginX+EndX)/2)'/>");
        mSb.AppendLine("      <Cell N='PinY' V='0' F='GUARD((BeginY+EndY)/2)'/>");
        mSb.AppendLine("      <Cell N='Width' V='1' F='GUARD(EndX-BeginX)'/>");
        mSb.AppendLine("      <Cell N='Height' V='1' F='GUARD(EndY-BeginY)'/>");
        mSb.AppendLine("      <Cell N='LocPinX' V='0' F='GUARD(Width*0.5)'/>");
        mSb.AppendLine("      <Cell N='LocPinY' V='0' F='GUARD(Height*0.5)'/>");
        mSb.AppendLine("      <Cell N='Angle' V='0' F='GUARD(0DA)'/>");
        mSb.AppendLine("      <Cell N='ObjType' V='2'/>");
        mSb.AppendLine("      <Cell N='GlueType' V='2'/>");
        mSb.AppendLine("      <Cell N='DynFeedback' V='2'/>");
        mSb.AppendLine("      <Cell N='ShapeRouteStyle' V='1'/>");
        mSb.AppendLine("      <Cell N='ConFixedCode' V='0'/>");
        mSb.AppendLine("      <Cell N='ConLineRouteExt' V='1'/>");
        mSb.AppendLine("      <Cell N='ConLineJumpCode' V='1'/>");
        mSb.AppendLine("      <Section N='Geometry' IX='0'>");
        mSb.AppendLine("        <Cell N='NoFill' V='1'/>");
        mSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
        mSb.AppendLine("        <Row T='LineTo' IX='2'><Cell N='X' V='1' F='Width*1'/><Cell N='Y' V='0'/></Row>");
        mSb.AppendLine("      </Section>");
        mSb.AppendLine("    </Shape>");
        mSb.AppendLine("  </Shapes>");
        mSb.AppendLine("</MasterContents>");
        AddZipEntry(archive, $"visio/masters/{CustomConnectorPart}", mSb.ToString());
    }

    private void WriteMasters(ZipArchive archive, List<StencilMasterDefinition> masters)
    {
        if (_stencilManager.HasCustomStencil)
        {
            CopyCustomMasters(archive, _stencilManager.CustomStencilPath!);
            return;
        }

        // 1. visio/masters/_rels/masters.xml.rels
        var relsSb = new StringBuilder();
        relsSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        relsSb.AppendLine("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>");
        for (int i = 0; i < masters.Count; i++)
        {
            relsSb.AppendLine($"  <Relationship Id='rId{i + 1}' Type='http://schemas.microsoft.com/visio/2010/relationships/master' Target='master{i + 1}.xml' />");
        }
        relsSb.AppendLine("</Relationships>");
        AddZipEntry(archive, "visio/masters/_rels/masters.xml.rels", relsSb.ToString());

        // 2. visio/masters/masters.xml
        var mastersSb = new StringBuilder();
        mastersSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        mastersSb.AppendLine("<Masters xmlns='http://schemas.microsoft.com/office/visio/2012/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>");
        for (int i = 0; i < masters.Count; i++)
        {
            var m = masters[i];
            mastersSb.AppendLine($"  <Master ID='{m.Id}' NameU='{Escape(m.NameU)}' Name='{Escape(m.Name)}' BaseID='{{{Guid.NewGuid()}}}' PatternFlags='0' Hidden='0'>");
            mastersSb.AppendLine("    <PageSheet LineStyle='0' FillStyle='0' TextStyle='0'>");
            mastersSb.AppendLine($"      <Cell N='PageWidth' V='{Inv(m.DefaultWidth)}'/>");
            mastersSb.AppendLine($"      <Cell N='PageHeight' V='{Inv(m.DefaultHeight)}'/>");
            mastersSb.AppendLine("    </PageSheet>");
            mastersSb.AppendLine($"    <Rel r:id='rId{i + 1}'/>");
            mastersSb.AppendLine("  </Master>");
        }
        mastersSb.AppendLine("</Masters>");
        AddZipEntry(archive, "visio/masters/masters.xml", mastersSb.ToString());

        // 3. Each visio/masters/master{i}.xml
        for (int i = 0; i < masters.Count; i++)
        {
            var m = masters[i];
            var mSb = new StringBuilder();
            mSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
            mSb.AppendLine("<MasterContents xmlns='http://schemas.microsoft.com/office/visio/2012/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' xml:space='preserve'>");
            mSb.AppendLine("  <Shapes>");

            if (m.Id == 10) // Dynamic connector master
            {
                mSb.AppendLine($"    <Shape ID='5' Type='Shape' NameU='Dynamic connector' LineStyle='3' FillStyle='3' TextStyle='3'>");
                mSb.AppendLine("      <Cell N='PinX' V='0' F='GUARD((BeginX+EndX)/2)'/>");
                mSb.AppendLine("      <Cell N='PinY' V='0' F='GUARD((BeginY+EndY)/2)'/>");
                mSb.AppendLine("      <Cell N='Width' V='1' F='GUARD(EndX-BeginX)'/>");
                mSb.AppendLine("      <Cell N='Height' V='1' F='GUARD(EndY-BeginY)'/>");
                mSb.AppendLine("      <Cell N='LocPinX' V='0' F='GUARD(Width*0.5)'/>");
                mSb.AppendLine("      <Cell N='LocPinY' V='0' F='GUARD(Height*0.5)'/>");
                mSb.AppendLine("      <Cell N='Angle' V='0' F='GUARD(0DA)'/>");
                mSb.AppendLine("      <Cell N='ObjType' V='2'/>");
                mSb.AppendLine("      <Cell N='GlueType' V='2'/>");
                mSb.AppendLine("      <Cell N='DynFeedback' V='2'/>");
                mSb.AppendLine("      <Cell N='ConFixedCode' V='0'/>");
                mSb.AppendLine("      <Cell N='ConLineRouteExt' V='1'/>");
                mSb.AppendLine("      <Cell N='ConLineJumpCode' V='1'/>");
                mSb.AppendLine("      <Cell N='ShapeRouteStyle' V='1'/>");
                mSb.AppendLine($"      <Cell N='LineColor' V='{m.LineColor}'/>");
                mSb.AppendLine("      <Cell N='LineWeight' V='0.02'/>");
                mSb.AppendLine("      <Section N='Geometry' IX='0'>");
                mSb.AppendLine("        <Cell N='NoFill' V='1'/>");
                mSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
                mSb.AppendLine("        <Row T='LineTo' IX='2'><Cell N='X' V='1' F='Width*1'/><Cell N='Y' V='0'/></Row>");
                mSb.AppendLine("      </Section>");
                mSb.AppendLine("    </Shape>");
            }
            else // Regular node master
            {
                mSb.AppendLine($"    <Shape ID='5' Type='Shape' NameU='{Escape(m.NameU)}' LineStyle='3' FillStyle='3' TextStyle='3'>");
                mSb.AppendLine($"      <Cell N='PinX' V='{Inv(m.DefaultWidth * 0.5)}'/>");
                mSb.AppendLine($"      <Cell N='PinY' V='{Inv(m.DefaultHeight * 0.5)}'/>");
                mSb.AppendLine($"      <Cell N='Width' V='{Inv(m.DefaultWidth)}'/>");
                mSb.AppendLine($"      <Cell N='Height' V='{Inv(m.DefaultHeight)}'/>");
                mSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(m.DefaultWidth * 0.5)}' F='Width*0.5'/>");
                mSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(m.DefaultHeight * 0.5)}' F='Height*0.5'/>");
                mSb.AppendLine($"      <Cell N='FillForegnd' V='{m.FillColor}'/>");
                mSb.AppendLine($"      <Cell N='LineColor' V='{m.LineColor}'/>");
                mSb.AppendLine("      <Cell N='LineWeight' V='0.02'/>");
                mSb.AppendLine("      <Cell N='Rounding' V='0.08'/>");

                // Connection points
                mSb.AppendLine("      <Section N='Connection'>");
                for (int cIdx = 0; cIdx < m.ConnectionPoints.Count; cIdx++)
                {
                    var cp = m.ConnectionPoints[cIdx];
                    mSb.AppendLine($"        <Row T='Connection' N='{cIdx + 1}' IX='{cIdx}'>");
                    mSb.AppendLine($"          <Cell N='X' V='{Inv(cp.X)}' F='{cp.FormulaX}'/>");
                    mSb.AppendLine($"          <Cell N='Y' V='{Inv(cp.Y)}' F='{cp.FormulaY}'/>");
                    mSb.AppendLine($"          <Cell N='DirX' V='{cp.DirX}'/>");
                    mSb.AppendLine($"          <Cell N='DirY' V='{cp.DirY}'/>");
                    mSb.AppendLine("          <Cell N='Type' V='0'/>");
                    mSb.AppendLine("        </Row>");
                }
                mSb.AppendLine("      </Section>");

                // Geometry
                mSb.AppendLine("      <Section N='Geometry' IX='0'>");
                mSb.AppendLine("        <Cell N='NoFill' V='0'/>");
                mSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
                mSb.AppendLine($"        <Row T='LineTo' IX='2'><Cell N='X' V='{Inv(m.DefaultWidth)}' F='Width*1'/><Cell N='Y' V='0'/></Row>");
                mSb.AppendLine($"        <Row T='LineTo' IX='3'><Cell N='X' V='{Inv(m.DefaultWidth)}' F='Width*1'/><Cell N='Y' V='{Inv(m.DefaultHeight)}' F='Height*1'/></Row>");
                mSb.AppendLine($"        <Row T='LineTo' IX='4'><Cell N='X' V='0'/><Cell N='Y' V='{Inv(m.DefaultHeight)}' F='Height*1'/></Row>");
                mSb.AppendLine("        <Row T='LineTo' IX='5'><Cell N='X' V='0' F='Geometry1.X1'/><Cell N='Y' V='0' F='Geometry1.Y1'/></Row>");
                mSb.AppendLine("      </Section>");
                mSb.AppendLine("      <Cell N='VerticalAlign' V='1'/>");
                mSb.AppendLine($"      <Cell N='TxtWidth' V='{Inv(m.DefaultWidth)}' F='Width*1'/>");
                mSb.AppendLine($"      <Cell N='TxtHeight' V='{Inv(m.DefaultHeight)}' F='Height*1'/>");
                mSb.AppendLine($"      <Cell N='TxtPinX' V='{Inv(m.DefaultWidth * 0.5)}' F='Width*0.5'/>");
                mSb.AppendLine($"      <Cell N='TxtPinY' V='{Inv(m.DefaultHeight * 0.5)}' F='Height*0.5'/>");
                mSb.AppendLine($"      <Cell N='TxtLocPinX' V='{Inv(m.DefaultWidth * 0.5)}' F='TxtWidth*0.5'/>");
                mSb.AppendLine($"      <Cell N='TxtLocPinY' V='{Inv(m.DefaultHeight * 0.5)}' F='TxtHeight*0.5'/>");
                mSb.AppendLine("      <Cell N='TopMargin' V='0.04'/>");
                mSb.AppendLine("      <Cell N='BottomMargin' V='0.04'/>");
                mSb.AppendLine("      <Cell N='LeftMargin' V='0.05'/>");
                mSb.AppendLine("      <Cell N='RightMargin' V='0.05'/>");
                mSb.AppendLine("      <Section N='Character'>");
                mSb.AppendLine("        <Row IX='0'>");
                mSb.AppendLine("          <Cell N='Size' V='0.11'/>");
                mSb.AppendLine("          <Cell N='Color' V='#FFFFFF'/>");
                mSb.AppendLine("          <Cell N='Style' V='1'/>");
                mSb.AppendLine("        </Row>");
                mSb.AppendLine("      </Section>");
                mSb.AppendLine("      <Section N='Paragraph'>");
                mSb.AppendLine("        <Row IX='0'><Cell N='HorzAlign' V='1'/></Row>");
                mSb.AppendLine("      </Section>");
                mSb.AppendLine("    </Shape>");
            }

            mSb.AppendLine("  </Shapes>");
            mSb.AppendLine("</MasterContents>");
            AddZipEntry(archive, $"visio/masters/master{i + 1}.xml", mSb.ToString());
        }
    }

    private static readonly string[] PageLayers =
    [
        "Core", "Distribution", "Access", "AP", "Printer", "External", "Uplink", "PortChannel", "Leaf", "Phone", "WLC", "RouterFirewall"
    ];

    private static void AppendPageSheetSection(StringBuilder sb, string indent, double pageWidth, double pageHeight, double lineToNodeClearance = 0.95)
    {
        sb.AppendLine($"{indent}<PageSheet LineStyle='0' FillStyle='0' TextStyle='0'>");
        sb.AppendLine($"{indent}  <Cell N='PageWidth' V='{Inv(pageWidth)}'/>");
        sb.AppendLine($"{indent}  <Cell N='PageHeight' V='{Inv(pageHeight)}'/>");
        sb.AppendLine($"{indent}  <Cell N='DrawingSizeType' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='DrawingResizeType' V='1'/>");
        sb.AppendLine($"{indent}  <Cell N='RouteStyle' V='1'/>");
        sb.AppendLine($"{indent}  <Cell N='LineToNodeX' V='{Inv(lineToNodeClearance)}'/>");
        sb.AppendLine($"{indent}  <Cell N='LineToNodeY' V='{Inv(lineToNodeClearance)}'/>");
        sb.AppendLine($"{indent}  <Cell N='LineToLineX' V='0.125'/>");
        sb.AppendLine($"{indent}  <Cell N='LineToLineY' V='0.125'/>");
        sb.AppendLine($"{indent}  <Cell N='AvenueSizeX' V='{Inv(lineToNodeClearance)}'/>");
        sb.AppendLine($"{indent}  <Cell N='AvenueSizeY' V='{Inv(lineToNodeClearance)}'/>");
        sb.AppendLine($"{indent}  <Section N='Layer'>");
        for (int l = 0; l < PageLayers.Length; l++)
        {
            string name = PageLayers[l];
            sb.AppendLine($"{indent}    <Row IX='{l}'>");
            sb.AppendLine($"{indent}      <Cell N='Name' V='{name}'/>");
            sb.AppendLine($"{indent}      <Cell N='NameUniv' V='{name}'/>");
            sb.AppendLine($"{indent}      <Cell N='Color' V='255'/>");
            sb.AppendLine($"{indent}      <Cell N='Status' V='0'/>");
            sb.AppendLine($"{indent}      <Cell N='Visible' V='1'/>");
            sb.AppendLine($"{indent}      <Cell N='Print' V='1'/>");
            sb.AppendLine($"{indent}      <Cell N='Active' V='0'/>");
            sb.AppendLine($"{indent}      <Cell N='Lock' V='0'/>");
            sb.AppendLine($"{indent}      <Cell N='Snap' V='1'/>");
            sb.AppendLine($"{indent}      <Cell N='Glue' V='1'/>");
            sb.AppendLine($"{indent}      <Cell N='ColorTrans' V='0'/>");
            sb.AppendLine($"{indent}    </Row>");
        }
        sb.AppendLine($"{indent}  </Section>");
        sb.AppendLine($"{indent}</PageSheet>");
    }

    private int GetRoleLayerIndex(string? role)
    {
        var r = role?.Trim() ?? "";
        return r switch
        {
            "Core" or "Core Switch" => 0,
            "Distribution" or "Distribution Switch" => 1,
            "Access" or "Access Switch" => 2,
            "AP" or "Campus AP" => 3,
            "Printer" => 4,
            "Phone" or "IP Phone" or "IP Phones" => 9,
            "WLC" or "WLC Controller" or "Wireless Controller" or "Wireless Controller (WLC)" => 10,
            "Router" or "Firewall" => 11,
            _ => 5
        };
    }

    private static int GetLinkLayerIndex(string? kind, bool isPortChannel)
    {
        if (isPortChannel) return 7;
        return kind switch
        {
            "Uplink" => 6,
            "AP" or "Campus AP" => 3,
            "Phone" or "IP Phone" or "IP Phones" => 9,
            "Printer" => 4,
            _ => 8
        };
    }

    private static (string Color, string Weight, string Pattern) GetConnectorStyle(string? kind, bool isFiber, bool isPortChannel)
    {
        if (isPortChannel) return ("#8B5CF6", "0.035", "1");
        if (isFiber) return ("#D4A800", "0.025", "1");
        if (kind is "AP" or "Campus AP") return ("#10B981", "0.02", "2");
        if (kind is "Phone" or "IP Phone" or "IP Phones") return ("#F59E0B", "0.02", "2");
        if (kind is "Printer") return ("#64748B", "0.02", "2");
        return ("#1A1A1A", "0.02", "1");
    }

    private static (string Fill, string Border, string Text) GetPillStyle(string? kind, bool isFiber, bool isPortChannel)
    {
        if (isPortChannel) return ("#EDE9FE", "#8B5CF6", "#5B21B6");
        if (isFiber) return ("#FEF9C3", "#CA8A04", "#854D0E");
        if (kind is "AP" or "Campus AP") return ("#DCFCE7", "#16A34A", "#14532D");
        if (kind is "Phone" or "IP Phone" or "IP Phones") return ("#FEF3C7", "#D97706", "#78350F");
        if (kind is "Printer") return ("#F1F5F9", "#64748B", "#334155");
        return ("#E0F2FE", "#0284C7", "#075985");
    }

    private static void AppendCharacterRow(StringBuilder sb, string indent, int index, string size, int style, string color)
    {
        sb.AppendLine($"{indent}<Row IX='{index}'>");
        sb.AppendLine($"{indent}  <Cell N='Font' V='Calibri'/>");
        sb.AppendLine($"{indent}  <Cell N='Color' V='{color}'/>");
        sb.AppendLine($"{indent}  <Cell N='Style' V='{style}'/>");
        sb.AppendLine($"{indent}  <Cell N='Case' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='Pos' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='FontScale' V='1'/>");
        sb.AppendLine($"{indent}  <Cell N='Size' V='{size}'/>");
        sb.AppendLine($"{indent}  <Cell N='DblUnderline' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='Overline' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='Strikethru' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='DoubleStrikethrough' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='Letterspace' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='ColorTrans' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='AsianFont' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='ComplexScriptFont' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='ComplexScriptSize' V='-1'/>");
        sb.AppendLine($"{indent}</Row>");
    }

    private static void AppendParagraphRow(StringBuilder sb, string indent, int index = 0, string horzAlign = "1", string spAfter = "0")
    {
        sb.AppendLine($"{indent}<Row IX='{index}'>");
        sb.AppendLine($"{indent}  <Cell N='IndFirst' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='IndLeft' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='IndRight' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='SpLine' V='-1.2'/>");
        sb.AppendLine($"{indent}  <Cell N='SpBefore' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='SpAfter' V='{spAfter}'/>");
        sb.AppendLine($"{indent}  <Cell N='HorzAlign' V='{horzAlign}'/>");
        sb.AppendLine($"{indent}  <Cell N='Bullet' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='BulletStr' V=''/>");
        sb.AppendLine($"{indent}  <Cell N='BulletFont' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='BulletFontSize' V='-1'/>");
        sb.AppendLine($"{indent}  <Cell N='TextPosAfterBullet' V='0'/>");
        sb.AppendLine($"{indent}  <Cell N='Flags' V='0'/>");
        sb.AppendLine($"{indent}</Row>");
    }

    private static string Inv(double val, string format = "F3") =>
        val.ToString(format, CultureInfo.InvariantCulture);

    private static string FormatOffsetFormula(int shapeId, string cellName, double offset)
    {
        if (Math.Abs(offset) < 0.0001)
            return $"Sheet.{shapeId}!{cellName}";
        string val = Math.Abs(offset).ToString("F3", CultureInfo.InvariantCulture);
        if (offset > 0)
            return $"Sheet.{shapeId}!{cellName}+({val})";
        return $"Sheet.{shapeId}!{cellName}-({val})";
    }

    private string Escape(string val)
    {
        if (string.IsNullOrEmpty(val)) return "";
        return SecurityElement.Escape(SanitizeXml(val)) ?? "";
    }

    private string EscapeFormula(string? val) => Escape((val ?? "").Replace("\"", "\"\""));

    private void AddZipEntry(ZipArchive archive, string entryName, string content)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    /// <summary>Page-per-site LayoutResult export (pre-sync contract) kept for the COM fallback.</summary>
    public void Export(TopologyGraph graph, LayoutResult layout, string outputPath, VisioExportOptions? options = null) =>
        new LegacyOpenXmlVisioExporter(null, _stencilManager).Export(graph, layout, outputPath, options);

    public void Export(TopologyGraph graph, DiagramLayout layout, string outputPath, VisioExportOptions? options = null)
    {
        options ??= VisioExportOptions.Default;

        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        if (File.Exists(outputPath))
        {
            File.Delete(outputPath);
        }

        using var zipStream = new FileStream(outputPath, FileMode.Create);
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Create);

        var masters = _stencilManager.Masters.ToList();

        // 1 page
        int pageCount = 1;

        // 2. Write _rels/.rels
        WriteRootRels(archive);

        // 3. Write visio/_rels/document.xml.rels
        WriteDocumentRels(archive);

        // 4. Write visio/document.xml
        WriteDocumentXml(archive);

        // 5. Write visio/windows.xml
        WriteWindowsXml(archive);

        // 6. Write Masters
        WriteMasters(archive, masters);

        // 7. Write Pages & Page Contents (also embeds any PNG stencil images)
        bool hasEmbeddedImages = WriteDiagramPages(archive, graph, layout, masters, options);

        // 8. Write [Content_Types].xml
        WriteContentTypes(archive, pageCount, masters.Count, hasEmbeddedImages);

        _logger.LogInformation("Exported Visio diagram to {Path} (1 page)", outputPath);
    }

    private bool WriteDiagramPages(ZipArchive archive, TopologyGraph graph, DiagramLayout layout, List<StencilMasterDefinition> masters, VisioExportOptions options)
    {
        var activeLayout = PrepareDiagramLayout(layout, options, out var bundleMembers);

        // 1. visio/pages/_rels/pages.xml.rels
        var relsSb = new StringBuilder();
        relsSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        relsSb.AppendLine("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>");
        relsSb.AppendLine("  <Relationship Id='rId1' Type='http://schemas.microsoft.com/visio/2010/relationships/page' Target='page1.xml' />");
        relsSb.AppendLine("</Relationships>");
        AddZipEntry(archive, "visio/pages/_rels/pages.xml.rels", relsSb.ToString());

        double marginX = 1.0;
        double marginY = 1.0;
        double labelW = activeLayout.LabelWidth;
        double labelH = activeLayout.LabelHeight;

        // Track nodes with bottom ports so Stencil companion labels clear bottom port pills cleanly
        var nodesWithBottomPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in activeLayout.Links)
        {
            if (l.Points.Count < 2) continue;
            if (string.Equals(l.ASide, "bottom", StringComparison.OrdinalIgnoreCase))
                nodesWithBottomPorts.Add(HostKey.Of(l.A));
            if (string.Equals(l.BSide, "bottom", StringComparison.OrdinalIgnoreCase))
                nodesWithBottomPorts.Add(HostKey.Of(l.B));
        }

        var devicesByKey = graph.Nodes.Values
            .GroupBy(d => HostKey.Of(d.Hostname))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        string? effectiveCustomStencilPath = !string.IsNullOrWhiteSpace(options.CustomStencilPath)
            ? options.CustomStencilPath
            : _stencilManager.CustomStencilPath;

        var pngPathToRel = new Dictionary<string, (string RelId, string ZipPath, string RelTarget, string CompressionType)>(StringComparer.OrdinalIgnoreCase);
        var nodePlans = new Dictionary<string, (
            Device? Dev,
            string EffectiveRole,
            StencilMasterDefinition Master,
            string? PngRelId,
            string? PngCompression,
            IReadOnlyList<LabelLine> InsideLines,
            IReadOnlyList<LabelLine> BelowLines)>(StringComparer.OrdinalIgnoreCase);

        foreach (var n in activeLayout.Nodes.Values)
        {
            devicesByKey.TryGetValue(HostKey.Of(n.Id), out var dev);
            string effectiveRole = !string.IsNullOrWhiteSpace(dev?.Role) &&
                                   !dev.Role.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
                ? dev.Role
                : n.Role;
            var master = _stencilManager.ResolveMaster(dev?.StencilKey, options.StencilKeyToMasterMap, effectiveRole);

            string? pngPath = !options.CanvasCardStyle
                ? StencilManager.ResolvePngPath(dev?.StencilKey, effectiveRole, options.RoleToPngPathMap, effectiveCustomStencilPath)
                : null;

            string? pngRelId = null;
            string? pngCompression = null;
            if (!string.IsNullOrEmpty(pngPath))
            {
                if (!pngPathToRel.TryGetValue(pngPath, out var relInfo))
                {
                    int idx = pngPathToRel.Count + 1;
                    string ext = Path.GetExtension(pngPath);
                    bool isJpeg = ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                  ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
                    relInfo = (
                        RelId: $"rIdImg{idx}",
                        ZipPath: $"visio/media/stencil_img_{idx}.png",
                        RelTarget: $"../media/stencil_img_{idx}.png",
                        CompressionType: isJpeg ? "JPEG" : "PNG");
                    pngPathToRel[pngPath] = relInfo;
                }
                pngRelId = relInfo.RelId;
                pngCompression = relInfo.CompressionType;
            }

            bool hasPng = !string.IsNullOrEmpty(pngRelId);
            bool isCustom = !hasPng && IsCustomMaster(master);
            bool isLeaf = LabelFormatter.IsLeafDevice(dev, effectiveRole, n.Parent);

            var devForLabels = dev;
            if (devForLabels != null && string.IsNullOrWhiteSpace(devForLabels.Location) && !string.IsNullOrWhiteSpace(n.Location))
                devForLabels = devForLabels with { Location = n.Location };

            var (insideLines, belowLines) = LabelFormatter.ResolvePlacement(
                devForLabels,
                n.Id,
                effectiveRole,
                options.LabelOptions,
                isLeaf,
                options.CanvasCardStyle,
                hasPng,
                isCustom);

            nodePlans[n.Id] = (dev, effectiveRole, master, pngRelId, pngCompression, insideLines, belowLines);
        }

        if (pngPathToRel.Count > 0)
        {
            var page1RelsSb = new StringBuilder();
            page1RelsSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
            page1RelsSb.AppendLine("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>");
            foreach (var (filePath, relInfo) in pngPathToRel)
            {
                var imgEntry = archive.CreateEntry(relInfo.ZipPath, CompressionLevel.Optimal);
                using (var inStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var outStream = imgEntry.Open())
                {
                    inStream.CopyTo(outStream);
                }
                page1RelsSb.AppendLine($"  <Relationship Id='{relInfo.RelId}' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/image' Target='{relInfo.RelTarget}' />");
            }
            page1RelsSb.AppendLine("</Relationships>");
            AddZipEntry(archive, "visio/pages/_rels/page1.xml.rels", page1RelsSb.ToString());
        }

        // Calculate diagram bounds directly from containers, nodes, companion labels, links, and rotated pills
        double minX = double.MaxValue;
        double minY = double.MaxValue;
        double maxX = double.MinValue;
        double maxY = double.MinValue;

        foreach (var c in activeLayout.Containers)
        {
            minX = Math.Min(minX, c.X);
            minY = Math.Min(minY, c.Y);
            maxX = Math.Max(maxX, c.X + c.W);
            maxY = Math.Max(maxY, c.Y + c.H);
        }

        if (activeLayout.Nodes.Values.Any())
        {
            foreach (var n in activeLayout.Nodes.Values)
            {
                minX = Math.Min(minX, n.X);
                minY = Math.Min(minY, n.Y);
                maxX = Math.Max(maxX, n.Right);
                double labelExtendY = 0;
                if (nodePlans.TryGetValue(n.Id, out var plan) && plan.BelowLines.Count > 0)
                {
                    double nodeLabelH = Math.Max(0.22, plan.BelowLines.Count * 0.145 + 0.04);
                    double nodeLabelW = Math.Max(n.W, plan.BelowLines.Max(l => l.Text.Length) * 0.072 + 0.16);
                    bool hasBottom = nodesWithBottomPorts.Contains(HostKey.Of(n.Id));
                    double clearance = hasBottom ? (labelW + 0.08) : 0.06;
                    labelExtendY = clearance + nodeLabelH;
                    minX = Math.Min(minX, n.CenterX - nodeLabelW * 0.5);
                    maxX = Math.Max(maxX, n.CenterX + nodeLabelW * 0.5);
                }
                maxY = Math.Max(maxY, n.Bottom + labelExtendY);
            }
        }
        else if (minX == double.MaxValue)
        {
            minX = 0; minY = 0; maxX = 10; maxY = 10;
        }

        foreach (var l in activeLayout.Links)
        {
            foreach (var pt in l.Points)
            {
                minX = Math.Min(minX, pt.X);
                minY = Math.Min(minY, pt.Y);
                maxX = Math.Max(maxX, pt.X);
                maxY = Math.Max(maxY, pt.Y);
            }
            if (l.Points.Count >= 2 && !string.IsNullOrWhiteSpace(l.APort))
            {
                double aW = l.AIsVertical ? labelH : labelW;
                double aH = l.AIsVertical ? labelW : labelH;
                var (offX, offY) = PortLabelOffset(l.ASide, labelW);
                double cx = l.Points[0].X + offX;
                double cy = l.Points[0].Y - offY;
                minX = Math.Min(minX, Math.Min(l.ALabel.X, cx - aW * 0.5));
                minY = Math.Min(minY, Math.Min(l.ALabel.Y, cy - aH * 0.5));
                maxX = Math.Max(maxX, Math.Max(l.ALabel.X + aW, cx + aW * 0.5));
                maxY = Math.Max(maxY, Math.Max(l.ALabel.Y + aH, cy + aH * 0.5));
            }
            if (l.Points.Count >= 2 && !string.IsNullOrWhiteSpace(l.BPort))
            {
                double bW = l.BIsVertical ? labelH : labelW;
                double bH = l.BIsVertical ? labelW : labelH;
                var (offX, offY) = PortLabelOffset(l.BSide, labelW);
                double cx = l.Points[^1].X + offX;
                double cy = l.Points[^1].Y - offY;
                minX = Math.Min(minX, Math.Min(l.BLabel.X, cx - bW * 0.5));
                minY = Math.Min(minY, Math.Min(l.BLabel.Y, cy - bH * 0.5));
                maxX = Math.Max(maxX, Math.Max(l.BLabel.X + bW, cx + bW * 0.5));
                maxY = Math.Max(maxY, Math.Max(l.BLabel.Y + bH, cy + bH * 0.5));
            }
        }

        foreach (var h in activeLayout.Highlights)
        {
            minX = Math.Min(minX, h.X);
            minY = Math.Min(minY, h.Y);
            maxX = Math.Max(maxX, h.X + h.W);
            maxY = Math.Max(maxY, h.Y + h.H);
        }

        double pageWidth = Math.Max(17.0, (maxX - minX) + 2 * marginX);
        double pageHeight = Math.Max(11.0, (maxY - minY) + 2 * marginY);

        // 2. visio/pages/pages.xml (authoritative PageWidth, PageHeight, and Layers)
        var pagesSb = new StringBuilder();
        pagesSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        pagesSb.AppendLine("<Pages xmlns='http://schemas.microsoft.com/office/visio/2012/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>");
        pagesSb.AppendLine("  <Page ID='0' NameU='Network Topology' Name='Network Topology' IsCustomName='1'>");
        AppendPageSheetSection(pagesSb, "    ", pageWidth, pageHeight, Math.Max(0.95, labelW + 0.11));
        pagesSb.AppendLine("    <Rel r:id='rId1'/>");
        pagesSb.AppendLine("  </Page>");
        pagesSb.AppendLine("</Pages>");
        AddZipEntry(archive, "visio/pages/pages.xml", pagesSb.ToString());

        // 3. visio/pages/page1.xml
        var pageSb = new StringBuilder();
        pageSb.AppendLine("<?xml version='1.0' encoding='utf-8'?>");
        pageSb.AppendLine("<PageContents xmlns='http://schemas.microsoft.com/office/visio/2012/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' xml:space='preserve'>");
        pageSb.AppendLine("  <Shapes>");

        int nextShapeId = 1;
        var nodeShapeMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var nodeConnBaseCount = new Dictionary<int, int>();

        var terminals = new Dictionary<string, List<(RoutePoint Point, string Side)>>(StringComparer.OrdinalIgnoreCase);
        var linkSlots = new Dictionary<DiagramLink, (int A, int B)>();
        foreach (var link in activeLayout.Links.Where(link => link.Points.Count >= 2))
            linkSlots.Add(link, (AddTerminal(link.A, link.Points[0], link.ASide), AddTerminal(link.B, link.Points[^1], link.BSide)));

        int AddTerminal(string id, RoutePoint point, string side)
        {
            if (!terminals.TryGetValue(id, out var slots)) terminals[id] = slots = new();
            slots.Add((point, side));
            return slots.Count - 1;
        }

        // 0. Location Containers (emitted first so they sit behind device shapes)
        foreach (var c in activeLayout.Containers)
        {
            int cShapeId = nextShapeId++;
            double cPinX = marginX + (c.X - minX) + c.W * 0.5;
            double cPinY = pageHeight - (marginY + (c.Y - minY) + c.H * 0.5);

            pageSb.AppendLine($"    <Shape ID='{cShapeId}' Name='Container' NameU='Container' Type='Shape' LineStyle='3' FillStyle='3' TextStyle='3'>");
            pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(cPinX)}'/>");
            pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(cPinY)}'/>");
            pageSb.AppendLine($"      <Cell N='Width' V='{Inv(c.W)}'/>");
            pageSb.AppendLine($"      <Cell N='Height' V='{Inv(c.H)}'/>");
            pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(c.W * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(c.H * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine("      <Cell N='FillForegnd' V='#F8FAFC'/>");
            pageSb.AppendLine("      <Cell N='FillForegndTrans' V='0.5'/>");
            pageSb.AppendLine("      <Cell N='FillPattern' V='1'/>");
            pageSb.AppendLine("      <Cell N='LineColor' V='#94A3B8'/>");
            pageSb.AppendLine("      <Cell N='LineWeight' V='0.015'/>");
            pageSb.AppendLine("      <Cell N='LinePattern' V='1'/>");
            pageSb.AppendLine("      <Cell N='Rounding' V='0.10'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeableX' V='1'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeableY' V='1'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeablePlace' V='1'/>");
            pageSb.AppendLine("      <Cell N='VerticalAlign' V='0'/>");
            pageSb.AppendLine($"      <Cell N='TxtWidth' V='{Inv(c.W)}' F='Width*1'/>");
            pageSb.AppendLine($"      <Cell N='TxtHeight' V='{Inv(c.H)}' F='Height*1'/>");
            pageSb.AppendLine($"      <Cell N='TxtPinX' V='{Inv(c.W * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtPinY' V='{Inv(c.H * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtLocPinX' V='{Inv(c.W * 0.5)}' F='TxtWidth*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtLocPinY' V='{Inv(c.H * 0.5)}' F='TxtHeight*0.5'/>");
            pageSb.AppendLine("      <Cell N='TopMargin' V='0.08'/>");
            pageSb.AppendLine("      <Cell N='BottomMargin' V='0.04'/>");
            pageSb.AppendLine("      <Cell N='LeftMargin' V='0.08'/>");
            pageSb.AppendLine("      <Cell N='RightMargin' V='0.08'/>");
            pageSb.AppendLine("      <Section N='User'>");
            pageSb.AppendLine("        <Row N='msvStructureType'><Cell N='Value' V='Container' F='&quot;Container&quot;'/></Row>");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Character'>");
            AppendCharacterRow(pageSb, "        ", 0, "0.11", 1, "#475569");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Geometry' IX='0'>");
            pageSb.AppendLine("        <Cell N='NoFill' V='0'/>");
            pageSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
            pageSb.AppendLine($"        <Row T='LineTo' IX='2'><Cell N='X' V='{Inv(c.W)}' F='Width*1'/><Cell N='Y' V='0'/></Row>");
            pageSb.AppendLine($"        <Row T='LineTo' IX='3'><Cell N='X' V='{Inv(c.W)}' F='Width*1'/><Cell N='Y' V='{Inv(c.H)}' F='Height*1'/></Row>");
            pageSb.AppendLine($"        <Row T='LineTo' IX='4'><Cell N='X' V='0'/><Cell N='Y' V='{Inv(c.H)}' F='Height*1'/></Row>");
            pageSb.AppendLine("        <Row T='LineTo' IX='5'><Cell N='X' V='0' F='Geometry1.X1'/><Cell N='Y' V='0' F='Geometry1.Y1'/></Row>");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Paragraph'>");
            AppendParagraphRow(pageSb, "        ", 0, "1", "0");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine($"      <Text>{Escape(c.Name)}</Text>");
            pageSb.AppendLine("    </Shape>");
        }

        // 1. Devices (Nodes) - emitted to establish Shape IDs for glue & formula attachments
        foreach (var n in activeLayout.Nodes.Values)
        {
            int shapeId = nextShapeId++;
            var (dev, effectiveRole, master, pngRelId, pngCompression, insideLines, belowLines) = nodePlans[n.Id];
            bool hasPng = !string.IsNullOrEmpty(pngRelId);

            double switchH = n.H;
            double pinX = marginX + (n.X - minX) + n.W / 2.0;
            double pinY = pageHeight - (marginY + (n.Y - minY) + switchH / 2.0);

            nodeShapeMap[n.Id] = shapeId;
            nodeShapeMap[HostKey.Of(n.Id)] = shapeId;
            if (dev != null)
            {
                nodeShapeMap[dev.Hostname] = shapeId;
            }

            bool hasPortTerminals = terminals.TryGetValue(n.Id, out var ports) && ports.Count > 0;
            int baseCp = hasPng ? 0 : EmittedMasterConnectionCount(master, options.CanvasCardStyle);
            nodeConnBaseCount[shapeId] = baseCp;

            int layerIdx = GetRoleLayerIndex(effectiveRole);
            string hostText = dev?.Hostname ?? n.Id;
            string ipText = dev?.IpAddress ?? "";

            if (hasPng)
            {
                pageSb.AppendLine($"    <Shape ID='{shapeId}' NameU='{Escape(hostText)}' Type='Foreign' LineStyle='0' FillStyle='0' TextStyle='3'>");
                pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(pinX)}'/>");
                pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(pinY)}'/>");
                pageSb.AppendLine($"      <Cell N='Width' V='{Inv(n.W)}'/>");
                pageSb.AppendLine($"      <Cell N='Height' V='{Inv(switchH)}'/>");
                pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(n.W * 0.5)}' F='Width*0.5'/>");
                pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(switchH * 0.5)}' F='Height*0.5'/>");
                pageSb.AppendLine("      <Cell N='ImgOffsetX' V='0' F='Width*0'/>");
                pageSb.AppendLine("      <Cell N='ImgOffsetY' V='0' F='Height*0'/>");
                pageSb.AppendLine($"      <Cell N='ImgWidth' V='{Inv(n.W)}' F='Width*1'/>");
                pageSb.AppendLine($"      <Cell N='ImgHeight' V='{Inv(switchH)}' F='Height*1'/>");
                pageSb.AppendLine("      <Cell N='FillPattern' V='0'/>");
                pageSb.AppendLine("      <Cell N='LinePattern' V='0'/>");
                pageSb.AppendLine($"      <Cell N='LayerMember' V='{layerIdx}'/>");
            }
            else
            {
                pageSb.AppendLine($"    <Shape ID='{shapeId}' {(options.CanvasCardStyle ? "Type='Shape' LineStyle='3' FillStyle='3' TextStyle='3'" : DeviceShapeAttributes(master))}>");
                pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(pinX)}'/>");
                pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(pinY)}'/>");
                pageSb.AppendLine($"      <Cell N='Width' V='{Inv(n.W)}'/>");
                pageSb.AppendLine($"      <Cell N='Height' V='{Inv(switchH)}'/>");
                pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(n.W * 0.5)}' F='Width*0.5'/>");
                pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(switchH * 0.5)}' F='Height*0.5'/>");
                if (options.CanvasCardStyle || !IsCustomMaster(master))
                {
                    pageSb.AppendLine($"      <Cell N='FillForegnd' V='{(options.CanvasCardStyle ? "#1E293B" : master.FillColor)}'/>");
                    pageSb.AppendLine($"      <Cell N='LineColor' V='{(options.CanvasCardStyle ? CanvasRoleColor(effectiveRole) : master.LineColor)}'/>");
                    pageSb.AppendLine($"      <Cell N='LineWeight' V='{(options.CanvasCardStyle ? "0.025" : "0.02")}'/>");
                }
                pageSb.AppendLine($"      <Cell N='LayerMember' V='{layerIdx}'/>");
                pageSb.AppendLine("      <Cell N='Rounding' V='0.08'/>");
                pageSb.AppendLine("      <Cell N='VerticalAlign' V='1'/>");
                pageSb.AppendLine($"      <Cell N='TxtWidth' V='{Inv(n.W)}' F='Width*1'/>");
                pageSb.AppendLine($"      <Cell N='TxtHeight' V='{Inv(switchH)}' F='Height*1'/>");
                pageSb.AppendLine($"      <Cell N='TxtPinX' V='{Inv(n.W * 0.5)}' F='Width*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtPinY' V='{Inv(switchH * 0.5)}' F='Height*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtLocPinX' V='{Inv(n.W * 0.5)}' F='TxtWidth*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtLocPinY' V='{Inv(switchH * 0.5)}' F='TxtHeight*0.5'/>");
                pageSb.AppendLine("      <Cell N='TopMargin' V='0.04'/>");
                pageSb.AppendLine("      <Cell N='BottomMargin' V='0.04'/>");
                pageSb.AppendLine("      <Cell N='LeftMargin' V='0.05'/>");
                pageSb.AppendLine("      <Cell N='RightMargin' V='0.05'/>");
            }

            if (!hasPng || insideLines.Count > 0)
            {
                if (options.CanvasCardStyle && insideLines.Count > 0)
                {
                    bool compactCardFont = insideLines.Count > 3;
                    pageSb.AppendLine("      <Section N='Character'>");
                    for (int r = 0; r < insideLines.Count; r++)
                    {
                        var line = insideLines[r];
                        string fontSize = compactCardFont
                            ? (r == 0 ? "0.100" : "0.082")
                            : line.FontSizeInches;
                        AppendCharacterRow(pageSb, "        ", r, fontSize, line.VisioStyle, line.DarkCardColor);
                    }
                    pageSb.AppendLine("      </Section>");
                }
                else if (insideLines.Count > 1)
                {
                    pageSb.AppendLine("      <Section N='Character'>");
                    for (int r = 0; r < insideLines.Count; r++)
                    {
                        var line = insideLines[r];
                        string fontSize = r == 0 ? "0.100" : "0.085";
                        string color = hasPng ? line.LightCompanionColor : "#FFFFFF";
                        AppendCharacterRow(pageSb, "        ", r, fontSize, line.VisioStyle, color);
                    }
                    pageSb.AppendLine("      </Section>");
                }
                else
                {
                    pageSb.AppendLine("      <Section N='Character'>");
                    AppendCharacterRow(pageSb, "        ", 0, "0.10", 1, hasPng ? "#0F172A" : "#FFFFFF");
                    pageSb.AppendLine("      </Section>");
                }

                if (!hasPng && (options.CanvasCardStyle || !IsCustomMaster(master)))
                {
                    pageSb.AppendLine("      <Section N='Geometry' IX='0'>");
                    pageSb.AppendLine("        <Cell N='NoFill' V='0'/>");
                    pageSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
                    pageSb.AppendLine($"        <Row T='LineTo' IX='2'><Cell N='X' V='{Inv(n.W)}' F='Width*1'/><Cell N='Y' V='0'/></Row>");
                    pageSb.AppendLine($"        <Row T='LineTo' IX='3'><Cell N='X' V='{Inv(n.W)}' F='Width*1'/><Cell N='Y' V='{Inv(switchH)}' F='Height*1'/></Row>");
                    pageSb.AppendLine($"        <Row T='LineTo' IX='4'><Cell N='X' V='0'/><Cell N='Y' V='{Inv(switchH)}' F='Height*1'/></Row>");
                    pageSb.AppendLine("        <Row T='LineTo' IX='5'><Cell N='X' V='0' F='Geometry1.X1'/><Cell N='Y' V='0' F='Geometry1.Y1'/></Row>");
                    pageSb.AppendLine("      </Section>");
                }

                pageSb.AppendLine("      <Section N='Paragraph'>");
                AppendParagraphRow(pageSb, "        ", 0, "1", "0.02");
                pageSb.AppendLine("      </Section>");
            }

            if (hasPortTerminals && ports != null)
            {
                pageSb.AppendLine("      <Section N='Connection'>");
                for (int index = 0; index < ports.Count; index++)
                {
                    var (point, side) = ports[index];
                    double x = Math.Clamp(point.X - n.X, 0, n.W);
                    double y = Math.Clamp(n.Bottom - point.Y, 0, switchH);
                    var (dirX, dirY) = InwardConnectionDirection(side, x, y, n.W, switchH);
                    pageSb.AppendLine($"        <Row T='Connection' N='VC_Port_{index + 1}' IX='{baseCp + index}'><Cell N='X' V='{Inv(x)}' F='Width*{Inv(x / n.W, "F4")}'/><Cell N='Y' V='{Inv(y)}' F='Height*{Inv(y / switchH, "F4")}'/><Cell N='DirX' V='{dirX}'/><Cell N='DirY' V='{dirY}'/><Cell N='Type' V='0'/></Row>");
                }
                pageSb.AppendLine("      </Section>");
            }

            pageSb.AppendLine("      <Section N='Property'>");
            pageSb.AppendLine($"        <Row N='Hostname'><Cell N='Value' V='{Escape(hostText)}' F='&quot;{EscapeFormula(hostText)}&quot;'/><Cell N='Label' V='Hostname' F='&quot;Hostname&quot;'/><Cell N='Type' V='0'/></Row>");
            pageSb.AppendLine($"        <Row N='IP'><Cell N='Value' V='{Escape(ipText)}' F='&quot;{EscapeFormula(ipText)}&quot;'/><Cell N='Label' V='IP Address' F='&quot;IP Address&quot;'/><Cell N='Type' V='0'/></Row>");
            pageSb.AppendLine($"        <Row N='Model'><Cell N='Value' V='{Escape(dev?.Model ?? "")}' F='&quot;{EscapeFormula(dev?.Model)}&quot;'/><Cell N='Label' V='Model' F='&quot;Model&quot;'/><Cell N='Type' V='0'/></Row>");
            pageSb.AppendLine($"        <Row N='Role'><Cell N='Value' V='{Escape(effectiveRole)}' F='&quot;{EscapeFormula(effectiveRole)}&quot;'/><Cell N='Label' V='Role' F='&quot;Role&quot;'/><Cell N='Type' V='0'/></Row>");
            pageSb.AppendLine($"        <Row N='Location'><Cell N='Value' V='{Escape(dev?.Location ?? n.Location ?? "")}' F='&quot;{EscapeFormula(dev?.Location ?? n.Location)}&quot;'/><Cell N='Label' V='Location' F='&quot;Location&quot;'/><Cell N='Type' V='0'/></Row>");
            pageSb.AppendLine($"        <Row N='Serial'><Cell N='Value' V='{Escape(dev?.SerialNumber ?? "")}' F='&quot;{EscapeFormula(dev?.SerialNumber)}&quot;'/><Cell N='Label' V='Serial Number' F='&quot;Serial Number&quot;'/><Cell N='Type' V='0'/></Row>");
            pageSb.AppendLine($"        <Row N='Version'><Cell N='Value' V='{Escape(dev?.SoftwareVersion ?? "")}' F='&quot;{EscapeFormula(dev?.SoftwareVersion)}&quot;'/><Cell N='Label' V='Software Version' F='&quot;Software Version&quot;'/><Cell N='Type' V='0'/></Row>");
            pageSb.AppendLine("      </Section>");

            if (insideLines.Count > 0)
            {
                if (options.CanvasCardStyle || insideLines.Count > 1)
                {
                    var runTexts = insideLines.Select((run, idx) => $"<cp IX='{idx}'/>{Escape(run.Text)}");
                    pageSb.AppendLine($"      <Text><pp IX='0'/>{string.Join("&#xA;", runTexts)}</Text>");
                }
                else
                {
                    pageSb.AppendLine($"      <Text>{Escape(insideLines[0].Text)}</Text>");
                }
            }

            if (hasPng)
            {
                pageSb.AppendLine($"      <ForeignData ForeignType='Bitmap' CompressionType='{pngCompression}'><Rel r:id='{pngRelId}'/></ForeignData>");
            }

            pageSb.AppendLine("    </Shape>");
            if (belowLines.Count == 0) continue;

            // Companion Under-Shape Label in canvas space below switch (clearing bottom pills)
            int labelShapeId = nextShapeId++;
            double nodeLabelH = Math.Max(0.22, belowLines.Count * 0.145 + 0.04);
            double nodeLabelW = Math.Max(n.W, belowLines.Max(l => l.Text.Length) * 0.072 + 0.16);
            bool hasBottomPorts = nodesWithBottomPorts.Contains(HostKey.Of(n.Id));
            double labelClearance = hasBottomPorts ? (labelW + 0.08) : 0.06;
            double labelOffsetY = (switchH * 0.5) + (nodeLabelH * 0.5) + labelClearance;
            double labelPinY = pinY - labelOffsetY;
            string fLabelPinX = $"Sheet.{shapeId}!PinX";
            string fLabelPinY = $"Sheet.{shapeId}!PinY-({Inv(labelOffsetY)})";

            pageSb.AppendLine($"    <Shape ID='{labelShapeId}' Type='Shape' LineStyle='0' FillStyle='0' TextStyle='3'>");
            pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(pinX)}' F='{fLabelPinX}'/>");
            pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(labelPinY)}' F='{fLabelPinY}'/>");
            pageSb.AppendLine($"      <Cell N='Width' V='{Inv(nodeLabelW)}'/>");
            pageSb.AppendLine($"      <Cell N='Height' V='{Inv(nodeLabelH)}'/>");
            pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(nodeLabelW * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(nodeLabelH * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine("      <Cell N='LinePattern' V='0'/>");
            pageSb.AppendLine("      <Cell N='FillPattern' V='0'/>");
            pageSb.AppendLine($"      <Cell N='LayerMember' V='{layerIdx}'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeableX' V='1'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeableY' V='1'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeablePlace' V='1'/>");
            pageSb.AppendLine("      <Cell N='VerticalAlign' V='1'/>");
            pageSb.AppendLine($"      <Cell N='TxtWidth' V='{Inv(nodeLabelW)}' F='Width*1'/>");
            pageSb.AppendLine($"      <Cell N='TxtHeight' V='{Inv(nodeLabelH)}' F='Height*1'/>");
            pageSb.AppendLine($"      <Cell N='TxtPinX' V='{Inv(nodeLabelW * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtPinY' V='{Inv(nodeLabelH * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtLocPinX' V='{Inv(nodeLabelW * 0.5)}' F='TxtWidth*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtLocPinY' V='{Inv(nodeLabelH * 0.5)}' F='TxtHeight*0.5'/>");
            pageSb.AppendLine("      <Cell N='TopMargin' V='0'/>");
            pageSb.AppendLine("      <Cell N='BottomMargin' V='0'/>");
            pageSb.AppendLine("      <Cell N='LeftMargin' V='0.02'/>");
            pageSb.AppendLine("      <Cell N='RightMargin' V='0.02'/>");
            pageSb.AppendLine("      <Section N='Paragraph'>");
            AppendParagraphRow(pageSb, "        ", 0, "1", "0.01");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Character'>");
            for (int r = 0; r < belowLines.Count; r++)
            {
                var line = belowLines[r];
                AppendCharacterRow(pageSb, "        ", r, line.FontSizeInches, line.VisioStyle, line.LightCompanionColor);
            }
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Geometry' IX='0'>");
            pageSb.AppendLine("        <Cell N='NoFill' V='1'/>");
            pageSb.AppendLine("        <Cell N='NoLine' V='1'/>");
            pageSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
            pageSb.AppendLine($"        <Row T='LineTo' IX='2'><Cell N='X' V='{Inv(nodeLabelW)}' F='Width*1'/><Cell N='Y' V='0'/></Row>");
            pageSb.AppendLine($"        <Row T='LineTo' IX='3'><Cell N='X' V='{Inv(nodeLabelW)}' F='Width*1'/><Cell N='Y' V='{Inv(nodeLabelH)}' F='Height*1'/></Row>");
            pageSb.AppendLine($"        <Row T='LineTo' IX='4'><Cell N='X' V='0'/><Cell N='Y' V='{Inv(nodeLabelH)}' F='Height*1'/></Row>");
            pageSb.AppendLine("        <Row T='LineTo' IX='5'><Cell N='X' V='0' F='Geometry1.X1'/><Cell N='Y' V='0' F='Geometry1.Y1'/></Row>");
            pageSb.AppendLine("      </Section>");
            var compRuns = belowLines.Select((line, idx) => $"<cp IX='{idx}'/>{Escape(line.Text)}");
            pageSb.AppendLine($"      <Text><pp IX='0'/>{string.Join("&#xA;", compRuns)}</Text>");
            pageSb.AppendLine("    </Shape>");
        }

        // 2. Native Editable Dynamic Connectors
        var connectorIds = new Dictionary<DiagramLink, int>();
        var connectsList = new List<(int ConnId, int SrcId, int DstId, int SrcSlot, int DstSlot)>();
        foreach (var l in activeLayout.Links)
        {
            if (l.Points.Count < 2) continue;

            int connId = nextShapeId++;
            nodeShapeMap.TryGetValue(l.A, out int srcId);
            nodeShapeMap.TryGetValue(l.B, out int dstId);
            if (srcId == 0 || dstId == 0) continue;
            var slots = linkSlots[l];
            connectorIds.Add(l, connId);
            connectsList.Add((connId, srcId, dstId, slots.A, slots.B));

            double beginX = marginX + (l.Points[0].X - minX);
            double beginY = pageHeight - (marginY + (l.Points[0].Y - minY));
            double endX = marginX + (l.Points[^1].X - minX);
            double endY = pageHeight - (marginY + (l.Points[^1].Y - minY));

            double widthVal = endX - beginX;
            double heightVal = endY - beginY;
            double pinXVal = (beginX + endX) / 2.0;
            double pinYVal = (beginY + endY) / 2.0;

            bool isPortChannel = options.BundlePortChannels &&
                (l.Kind == "PortChannel" || !string.IsNullOrEmpty(l.PortChannelId) ||
                 !string.IsNullOrEmpty(l.AChannelLabel) || !string.IsNullOrEmpty(l.BChannelLabel));
            var (lineColor, lineWeight, linePattern) = GetConnectorStyle(l.Kind, l.IsFiber, isPortChannel);
            int layerIdx = GetLinkLayerIndex(l.Kind, isPortChannel);

            string sourceGlue = SlotFormula(srcId, slots.A);
            string targetGlue = SlotFormula(dstId, slots.B);

            pageSb.AppendLine($"    <Shape ID='{connId}' NameU='Dynamic connector' Name='Dynamic connector' Type='Shape' Master='{ConnectorMasterId}' LineStyle='3' FillStyle='3' TextStyle='3'>");
            pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(pinXVal)}' F='GUARD((BeginX+EndX)/2)'/>");
            pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(pinYVal)}' F='GUARD((BeginY+EndY)/2)'/>");
            pageSb.AppendLine($"      <Cell N='Width' V='{Inv(widthVal)}' F='GUARD(EndX-BeginX)'/>");
            pageSb.AppendLine($"      <Cell N='Height' V='{Inv(heightVal)}' F='GUARD(EndY-BeginY)'/>");
            pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(widthVal * 0.5)}' F='GUARD(Width*0.5)'/>");
            pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(heightVal * 0.5)}' F='GUARD(Height*0.5)'/>");
            pageSb.AppendLine($"      <Cell N='BeginX' V='{Inv(beginX)}' F='{sourceGlue}'/>");
            pageSb.AppendLine($"      <Cell N='BeginY' V='{Inv(beginY)}' F='{sourceGlue}'/>");
            pageSb.AppendLine($"      <Cell N='EndX' V='{Inv(endX)}' F='{targetGlue}'/>");
            pageSb.AppendLine($"      <Cell N='EndY' V='{Inv(endY)}' F='{targetGlue}'/>");
            pageSb.AppendLine($"      <Cell N='BegTrigger' V='2' F='_XFTRIGGER(Sheet.{srcId}!EventXFMod)'/>");
            pageSb.AppendLine($"      <Cell N='EndTrigger' V='2' F='_XFTRIGGER(Sheet.{dstId}!EventXFMod)'/>");
            // Keep the generated orthogonal geometry and endpoint stubs across native Visio moves.
            pageSb.AppendLine("      <Cell N='ConFixedCode' V='2'/>");
            pageSb.AppendLine("      <Cell N='ConLineRouteExt' V='1'/>");
            pageSb.AppendLine("      <Cell N='ConLineJumpCode' V='1'/>");
            pageSb.AppendLine("      <Cell N='ShapeRouteStyle' V='1'/>");
            pageSb.AppendLine("      <Cell N='GlueType' V='2'/>");
            pageSb.AppendLine("      <Cell N='ObjType' V='2'/>");
            pageSb.AppendLine($"      <Cell N='LineColor' V='{lineColor}'/>");
            pageSb.AppendLine($"      <Cell N='LineWeight' V='{lineWeight}'/>");
            pageSb.AppendLine($"      <Cell N='LinePattern' V='{linePattern}'/>");
            pageSb.AppendLine($"      <Cell N='LayerMember' V='{layerIdx}'/>");

            // Geometry section representing the right-angle dogleg routing
            pageSb.AppendLine("      <Section N='Geometry' IX='0'>");
            pageSb.AppendLine("        <Cell N='NoFill' V='1'/>");
            pageSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
            var points = l.Points;
            if (points.Count == 2)
            {
                var a = points[0];
                var b = points[1];
                if (Math.Abs(a.X - b.X) < 0.0001)
                    points = [a, new(a.X, (a.Y + b.Y) / 2), new(b.X, (a.Y + b.Y) / 2), b];
                else if (Math.Abs(a.Y - b.Y) < 0.0001)
                    points = [a, new((a.X + b.X) / 2, a.Y), new((a.X + b.X) / 2, b.Y), b];
            }
            for (int pIdx = 1; pIdx < points.Count; pIdx++)
            {
                double x = marginX + points[pIdx].X - minX;
                double y = pageHeight - marginY - points[pIdx].Y + minY;
                pageSb.AppendLine($"        <Row T='LineTo' IX='{pIdx + 1}'><Cell N='X' V='{Inv(x - beginX)}' F='{RouteAxis(points, pIdx, true, x, beginX, endX)}'/><Cell N='Y' V='{Inv(y - beginY)}' F='{RouteAxis(points, pIdx, false, y, beginY, endY)}'/></Row>");
            }
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Character'>");
            AppendCharacterRow(pageSb, "        ", 0, "0.09", 1, isPortChannel ? "#5B21B6" : "#1E293B");
            pageSb.AppendLine("      </Section>");

            bundleMembers.TryGetValue(l.Id, out var members);
            bool hasConnProps = !string.IsNullOrEmpty(l.MediaType) || !string.IsNullOrEmpty(l.AChannelLabel) ||
                                !string.IsNullOrEmpty(l.BChannelLabel) || (members is { Length: > 0 });
            if (hasConnProps)
            {
                pageSb.AppendLine("      <Section N='Property'>");
                if (!string.IsNullOrEmpty(l.MediaType))
                    pageSb.AppendLine($"        <Row N='Media'><Cell N='Value' V='{Escape(l.MediaType)}' F='&quot;{EscapeFormula(l.MediaType)}&quot;'/><Cell N='Label' V='Media' F='&quot;Media&quot;'/><Cell N='Type' V='0'/></Row>");
                if (!string.IsNullOrEmpty(l.AChannelLabel))
                    pageSb.AppendLine($"        <Row N='ChannelA'><Cell N='Value' V='{Escape(l.AChannelLabel)}' F='&quot;{EscapeFormula(l.AChannelLabel)}&quot;'/><Cell N='Label' V='Source PortChannel' F='&quot;Source PortChannel&quot;'/><Cell N='Type' V='0'/></Row>");
                if (!string.IsNullOrEmpty(l.BChannelLabel))
                    pageSb.AppendLine($"        <Row N='ChannelB'><Cell N='Value' V='{Escape(l.BChannelLabel)}' F='&quot;{EscapeFormula(l.BChannelLabel)}&quot;'/><Cell N='Label' V='Destination PortChannel' F='&quot;Destination PortChannel&quot;'/><Cell N='Type' V='0'/></Row>");
                if (isPortChannel && members is { Length: > 0 })
                {
                    string membersSummary = string.Join("; ", members.Select(m =>
                        $"{PortKey.FormatShort(m.SourceInterface)} - {PortKey.FormatShort(m.DestinationInterface)}"));
                    string membersJson = JsonSerializer.Serialize(members);
                    pageSb.AppendLine($"        <Row N='Members'><Cell N='Value' V='{Escape(membersSummary)}' F='&quot;{EscapeFormula(membersSummary)}&quot;'/><Cell N='Label' V='PortChannel Members' F='&quot;PortChannel Members&quot;'/><Cell N='Type' V='0'/></Row>");
                    pageSb.AppendLine($"        <Row N='vcMembers'><Cell N='Value' V='{Escape(membersJson)}' F='&quot;{EscapeFormula(membersJson)}&quot;'/><Cell N='Label' V='vcMembers' F='&quot;vcMembers&quot;'/><Cell N='Type' V='0'/></Row>");
                }
                pageSb.AppendLine("      </Section>");
            }

            pageSb.AppendLine("    </Shape>");
        }

        // Port labels follow the connector endpoints.
        foreach (var l in activeLayout.Links)
        {
            if (!connectorIds.TryGetValue(l, out int connectorId)) continue;
            bool isPortChannel = options.BundlePortChannels &&
                (l.Kind == "PortChannel" || !string.IsNullOrEmpty(l.PortChannelId) ||
                 !string.IsNullOrEmpty(l.AChannelLabel) || !string.IsNullOrEmpty(l.BChannelLabel));
            var (tagFill, tagBorder, tagText) = GetPillStyle(l.Kind, l.IsFiber, isPortChannel);
            string aPortText = isPortChannel && !string.IsNullOrEmpty(l.AChannelLabel) ? l.AChannelLabel : l.APort;
            string bPortText = isPortChannel && !string.IsNullOrEmpty(l.BChannelLabel) ? l.BChannelLabel : l.BPort;

            if (!string.IsNullOrWhiteSpace(aPortText))
            {
                int aId = nextShapeId++;
                var endpoint = l.Points[0];
                var (offsetX, offsetY) = PortLabelOffset(l.ASide, labelW);
                double aPinX = marginX + endpoint.X - minX + offsetX;
                double aPinY = pageHeight - marginY - endpoint.Y + minY + offsetY;
                string fPinX = $" F='GUARD({FormatOffsetFormula(connectorId, "BeginX", offsetX)})'";
                string fPinY = $" F='GUARD({FormatOffsetFormula(connectorId, "BeginY", offsetY)})'";

                string aAngleCell = "";
                if (l.AIsVertical)
                {
                    if (l.ASide == "top")
                        aAngleCell = "      <Cell N='Angle' V='1.5707963267948966' F='90 deg'/>\n";
                    else
                        aAngleCell = "      <Cell N='Angle' V='-1.5707963267948966' F='-90 deg'/>\n";
                }

                pageSb.AppendLine($"    <Shape ID='{aId}' Type='Shape' LineStyle='3' FillStyle='3' TextStyle='3'>");
                pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(aPinX)}'{fPinX}/>");
                pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(aPinY)}'{fPinY}/>");
                if (!string.IsNullOrEmpty(aAngleCell))
                    pageSb.Append(aAngleCell);
                pageSb.AppendLine($"      <Cell N='Width' V='{Inv(labelW)}'/>");
                pageSb.AppendLine($"      <Cell N='Height' V='{Inv(labelH)}'/>");
                pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(labelW * 0.5)}' F='Width*0.5'/>");
                pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(labelH * 0.5)}' F='Height*0.5'/>");
                pageSb.AppendLine($"      <Cell N='LineColor' V='{tagBorder}'/>");
                pageSb.AppendLine("      <Cell N='LineWeight' V='0.01'/>");
                pageSb.AppendLine("      <Cell N='LinePattern' V='1'/>");
                pageSb.AppendLine($"      <Cell N='FillForegnd' V='{tagFill}'/>");
                pageSb.AppendLine("      <Cell N='FillPattern' V='1'/>");
                pageSb.AppendLine("      <Cell N='Rounding' V='0.03'/>");
                pageSb.AppendLine("      <Cell N='ShapePermeableX' V='1'/>");
                pageSb.AppendLine("      <Cell N='ShapePermeableY' V='1'/>");
                pageSb.AppendLine("      <Cell N='ShapePermeablePlace' V='1'/>");
                pageSb.AppendLine("      <Cell N='VerticalAlign' V='1'/>");
                pageSb.AppendLine($"      <Cell N='TxtWidth' V='{Inv(labelW)}' F='Width*1'/>");
                pageSb.AppendLine($"      <Cell N='TxtHeight' V='{Inv(labelH)}' F='Height*1'/>");
                pageSb.AppendLine($"      <Cell N='TxtPinX' V='{Inv(labelW * 0.5)}' F='Width*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtPinY' V='{Inv(labelH * 0.5)}' F='Height*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtLocPinX' V='{Inv(labelW * 0.5)}' F='TxtWidth*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtLocPinY' V='{Inv(labelH * 0.5)}' F='TxtHeight*0.5'/>");
                pageSb.AppendLine("      <Cell N='TopMargin' V='0'/>");
                pageSb.AppendLine("      <Cell N='BottomMargin' V='0'/>");
                pageSb.AppendLine("      <Cell N='LeftMargin' V='0.02'/>");
                pageSb.AppendLine("      <Cell N='RightMargin' V='0.02'/>");
                pageSb.AppendLine("      <Section N='Character'>");
                AppendCharacterRow(pageSb, "        ", 0, "0.09", 1, tagText);
                pageSb.AppendLine("      </Section>");
                pageSb.AppendLine("      <Section N='Geometry' IX='0'>");
                pageSb.AppendLine("        <Cell N='NoFill' V='0'/>");
                pageSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
                pageSb.AppendLine($"        <Row T='LineTo' IX='2'><Cell N='X' V='{Inv(labelW)}' F='Width*1'/><Cell N='Y' V='0'/></Row>");
                pageSb.AppendLine($"        <Row T='LineTo' IX='3'><Cell N='X' V='{Inv(labelW)}' F='Width*1'/><Cell N='Y' V='{Inv(labelH)}' F='Height*1'/></Row>");
                pageSb.AppendLine($"        <Row T='LineTo' IX='4'><Cell N='X' V='0'/><Cell N='Y' V='{Inv(labelH)}' F='Height*1'/></Row>");
                pageSb.AppendLine("        <Row T='LineTo' IX='5'><Cell N='X' V='0' F='Geometry1.X1'/><Cell N='Y' V='0' F='Geometry1.Y1'/></Row>");
                pageSb.AppendLine("      </Section>");
                pageSb.AppendLine("      <Section N='Paragraph'>");
                AppendParagraphRow(pageSb, "        ", 0, "1", "0");
                pageSb.AppendLine("      </Section>");
                pageSb.AppendLine($"      <Text>{Escape(aPortText)}</Text>");
                pageSb.AppendLine("    </Shape>");
            }

            if (!string.IsNullOrWhiteSpace(bPortText))
            {
                int bId = nextShapeId++;
                var endpoint = l.Points[^1];
                var (offsetX, offsetY) = PortLabelOffset(l.BSide, labelW);
                double bPinX = marginX + endpoint.X - minX + offsetX;
                double bPinY = pageHeight - marginY - endpoint.Y + minY + offsetY;
                string fPinX = $" F='GUARD({FormatOffsetFormula(connectorId, "EndX", offsetX)})'";
                string fPinY = $" F='GUARD({FormatOffsetFormula(connectorId, "EndY", offsetY)})'";

                string bAngleCell = "";
                if (l.BIsVertical)
                {
                    if (l.BSide == "top")
                        bAngleCell = "      <Cell N='Angle' V='1.5707963267948966' F='90 deg'/>\n";
                    else
                        bAngleCell = "      <Cell N='Angle' V='-1.5707963267948966' F='-90 deg'/>\n";
                }

                pageSb.AppendLine($"    <Shape ID='{bId}' Type='Shape' LineStyle='3' FillStyle='3' TextStyle='3'>");
                pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(bPinX)}'{fPinX}/>");
                pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(bPinY)}'{fPinY}/>");
                if (!string.IsNullOrEmpty(bAngleCell))
                    pageSb.Append(bAngleCell);
                pageSb.AppendLine($"      <Cell N='Width' V='{Inv(labelW)}'/>");
                pageSb.AppendLine($"      <Cell N='Height' V='{Inv(labelH)}'/>");
                pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(labelW * 0.5)}' F='Width*0.5'/>");
                pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(labelH * 0.5)}' F='Height*0.5'/>");
                pageSb.AppendLine($"      <Cell N='LineColor' V='{tagBorder}'/>");
                pageSb.AppendLine("      <Cell N='LineWeight' V='0.01'/>");
                pageSb.AppendLine("      <Cell N='LinePattern' V='1'/>");
                pageSb.AppendLine($"      <Cell N='FillForegnd' V='{tagFill}'/>");
                pageSb.AppendLine("      <Cell N='FillPattern' V='1'/>");
                pageSb.AppendLine("      <Cell N='Rounding' V='0.03'/>");
                pageSb.AppendLine("      <Cell N='ShapePermeableX' V='1'/>");
                pageSb.AppendLine("      <Cell N='ShapePermeableY' V='1'/>");
                pageSb.AppendLine("      <Cell N='ShapePermeablePlace' V='1'/>");
                pageSb.AppendLine("      <Cell N='VerticalAlign' V='1'/>");
                pageSb.AppendLine($"      <Cell N='TxtWidth' V='{Inv(labelW)}' F='Width*1'/>");
                pageSb.AppendLine($"      <Cell N='TxtHeight' V='{Inv(labelH)}' F='Height*1'/>");
                pageSb.AppendLine($"      <Cell N='TxtPinX' V='{Inv(labelW * 0.5)}' F='Width*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtPinY' V='{Inv(labelH * 0.5)}' F='Height*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtLocPinX' V='{Inv(labelW * 0.5)}' F='TxtWidth*0.5'/>");
                pageSb.AppendLine($"      <Cell N='TxtLocPinY' V='{Inv(labelH * 0.5)}' F='TxtHeight*0.5'/>");
                pageSb.AppendLine("      <Cell N='TopMargin' V='0'/>");
                pageSb.AppendLine("      <Cell N='BottomMargin' V='0'/>");
                pageSb.AppendLine("      <Cell N='LeftMargin' V='0.02'/>");
                pageSb.AppendLine("      <Cell N='RightMargin' V='0.02'/>");
                pageSb.AppendLine("      <Section N='Character'>");
                AppendCharacterRow(pageSb, "        ", 0, "0.09", 1, tagText);
                pageSb.AppendLine("      </Section>");
                pageSb.AppendLine("      <Section N='Geometry' IX='0'>");
                pageSb.AppendLine("        <Cell N='NoFill' V='0'/>");
                pageSb.AppendLine("        <Row T='MoveTo' IX='1'><Cell N='X' V='0'/><Cell N='Y' V='0'/></Row>");
                pageSb.AppendLine($"        <Row T='LineTo' IX='2'><Cell N='X' V='{Inv(labelW)}' F='Width*1'/><Cell N='Y' V='0'/></Row>");
                pageSb.AppendLine($"        <Row T='LineTo' IX='3'><Cell N='X' V='{Inv(labelW)}' F='Width*1'/><Cell N='Y' V='{Inv(labelH)}' F='Height*1'/></Row>");
                pageSb.AppendLine($"        <Row T='LineTo' IX='4'><Cell N='X' V='0'/><Cell N='Y' V='{Inv(labelH)}' F='Height*1'/></Row>");
                pageSb.AppendLine("        <Row T='LineTo' IX='5'><Cell N='X' V='0' F='Geometry1.X1'/><Cell N='Y' V='0' F='Geometry1.Y1'/></Row>");
                pageSb.AppendLine("      </Section>");
                pageSb.AppendLine("      <Section N='Paragraph'>");
                AppendParagraphRow(pageSb, "        ", 0, "1", "0");
                pageSb.AppendLine("      </Section>");
                pageSb.AppendLine($"      <Text>{Escape(bPortText)}</Text>");
                pageSb.AppendLine("    </Shape>");
            }
        }

        // 4. Port-Channel Highlights (Perfect Oval Ring overlapping member ports)
        foreach (var h in activeLayout.Highlights)
        {
            int hlId = nextShapeId++;
            double hlPinX = marginX + h.X - minX + h.W * 0.5;
            double hlPinY = pageHeight - marginY - (h.Y - minY) - h.H * 0.5;

            pageSb.AppendLine($"    <Shape ID='{hlId}' Name='PortChannelHighlight' NameU='PortChannelHighlight' Type='Shape' LineStyle='3' FillStyle='3' TextStyle='3'>");
            pageSb.AppendLine($"      <Cell N='PinX' V='{Inv(hlPinX)}'/>");
            pageSb.AppendLine($"      <Cell N='PinY' V='{Inv(hlPinY)}'/>");
            pageSb.AppendLine($"      <Cell N='Width' V='{Inv(h.W)}'/>");
            pageSb.AppendLine($"      <Cell N='Height' V='{Inv(h.H)}'/>");
            pageSb.AppendLine($"      <Cell N='LocPinX' V='{Inv(h.W * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"      <Cell N='LocPinY' V='{Inv(h.H * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine("      <Cell N='LineColor' V='#8B5CF6'/>");
            pageSb.AppendLine("      <Cell N='LineWeight' V='0.018'/>");
            pageSb.AppendLine("      <Cell N='LinePattern' V='1'/>");
            pageSb.AppendLine("      <Cell N='FillForegnd' V='#8B5CF6'/>");
            pageSb.AppendLine("      <Cell N='FillPattern' V='1'/>");
            pageSb.AppendLine("      <Cell N='FillForegndTrans' V='0.85'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeableX' V='1'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeableY' V='1'/>");
            pageSb.AppendLine("      <Cell N='ShapePermeablePlace' V='1'/>");
            pageSb.AppendLine("      <Cell N='VerticalAlign' V='1'/>");
            pageSb.AppendLine($"      <Cell N='TxtWidth' V='{Inv(h.W)}' F='Width*1'/>");
            pageSb.AppendLine($"      <Cell N='TxtHeight' V='{Inv(h.H)}' F='Height*1'/>");
            pageSb.AppendLine($"      <Cell N='TxtPinX' V='{Inv(h.W * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtPinY' V='{Inv(h.H * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtLocPinX' V='{Inv(h.W * 0.5)}' F='TxtWidth*0.5'/>");
            pageSb.AppendLine($"      <Cell N='TxtLocPinY' V='{Inv(h.H * 0.5)}' F='TxtHeight*0.5'/>");
            pageSb.AppendLine("      <Cell N='TopMargin' V='0'/>");
            pageSb.AppendLine("      <Cell N='BottomMargin' V='0'/>");
            pageSb.AppendLine("      <Cell N='LeftMargin' V='0.02'/>");
            pageSb.AppendLine("      <Cell N='RightMargin' V='0.02'/>");
            pageSb.AppendLine("      <Section N='Character'>");
            AppendCharacterRow(pageSb, "        ", 0, "0.08", 1, "#7C3AED");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Geometry' IX='0'>");
            pageSb.AppendLine("        <Cell N='NoFill' V='0'/>");
            pageSb.AppendLine("        <Row T='Ellipse' IX='1'>");
            pageSb.AppendLine($"          <Cell N='X' V='{Inv(h.W * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"          <Cell N='Y' V='{Inv(h.H * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine($"          <Cell N='A' V='{Inv(h.W)}' F='Width*1'/>");
            pageSb.AppendLine($"          <Cell N='B' V='{Inv(h.H * 0.5)}' F='Height*0.5'/>");
            pageSb.AppendLine($"          <Cell N='C' V='{Inv(h.W * 0.5)}' F='Width*0.5'/>");
            pageSb.AppendLine($"          <Cell N='D' V='{Inv(h.H)}' F='Height*1'/>");
            pageSb.AppendLine("        </Row>");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine("      <Section N='Paragraph'>");
            AppendParagraphRow(pageSb, "        ", 0, "1", "0");
            pageSb.AppendLine("      </Section>");
            pageSb.AppendLine($"      <Text>{Escape(h.Text)}</Text>");
            pageSb.AppendLine("    </Shape>");
        }

        pageSb.AppendLine("  </Shapes>");

        // 5. Glued Connects Table for interactive Visio dragging
        if (connectsList.Any())
        {
            pageSb.AppendLine("  <Connects>");
            foreach (var conn in connectsList)
            {
                int srcToPart = 100 + nodeConnBaseCount.GetValueOrDefault(conn.SrcId) + conn.SrcSlot;
                int dstToPart = 100 + nodeConnBaseCount.GetValueOrDefault(conn.DstId) + conn.DstSlot;
                pageSb.AppendLine($"    <Connect FromSheet='{conn.ConnId}' FromCell='BeginX' FromPart='9' ToSheet='{conn.SrcId}' ToCell='Connections.VC_Port_{conn.SrcSlot + 1}.X' ToPart='{srcToPart}'/>");
                pageSb.AppendLine($"    <Connect FromSheet='{conn.ConnId}' FromCell='EndX' FromPart='12' ToSheet='{conn.DstId}' ToCell='Connections.VC_Port_{conn.DstSlot + 1}.X' ToPart='{dstToPart}'/>");
            }
            pageSb.AppendLine("  </Connects>");
        }

        pageSb.AppendLine("</PageContents>");
        AddZipEntry(archive, "visio/pages/page1.xml", pageSb.ToString());
        return pngPathToRel.Count > 0;
    }

    private static DiagramLayout PrepareDiagramLayout(DiagramLayout layout, VisioExportOptions options, out Dictionary<string, Link[]> bundleMembers)
    {
        bundleMembers = new Dictionary<string, Link[]>(StringComparer.Ordinal);
        if (layout.Links.Count == 0) return layout;

        var rawBundles = new Dictionary<int, List<DiagramLink>>();
        foreach (var l in layout.Links)
        {
            if (l.BundleIndex.HasValue)
            {
                if (!rawBundles.TryGetValue(l.BundleIndex.Value, out var list))
                    rawBundles[l.BundleIndex.Value] = list = new List<DiagramLink>();
                list.Add(l);
            }
        }

        static Link OrientMember(DiagramLink target, DiagramLink member)
        {
            if (member.SourceWire is not null)
            {
                return HostKey.Same(member.SourceWire.Source, target.A)
                    ? member.SourceWire
                    : member.SourceWire with
                    {
                        Source = member.SourceWire.Destination,
                        Destination = member.SourceWire.Source,
                        SourceInterface = member.SourceWire.DestinationInterface,
                        DestinationInterface = member.SourceWire.SourceInterface
                    };
            }
            var lt = Enum.TryParse<LinkType>(member.Kind, true, out var parsed) ? parsed : LinkType.Uplink;
            return new Link
            {
                Source = target.A,
                Destination = target.B,
                SourceInterface = member.APort,
                DestinationInterface = member.BPort,
                IsFiber = member.IsFiber,
                MediaType = member.MediaType,
                LinkType = lt
            };
        }

        if (!options.BundlePortChannels)
        {
            foreach (var l in layout.Links)
            {
                bundleMembers[l.Id] = [OrientMember(l, l)];
            }
            return layout;
        }

        var outputLinks = new List<DiagramLink>();
        var emittedBundles = new HashSet<int>();
        bool collapsedAny = false;

        foreach (var l in layout.Links)
        {
            if (!l.BundleIndex.HasValue)
            {
                outputLinks.Add(l);
                bundleMembers[l.Id] = [OrientMember(l, l)];
                continue;
            }

            int bIdx = l.BundleIndex.Value;
            if (!emittedBundles.Add(bIdx)) continue;

            var group = rawBundles[bIdx];
            var first = group[0];
            var wires = group.Select(m => OrientMember(first, m)).ToArray();

            if (group.Count == 1)
            {
                outputLinks.Add(first);
                bundleMembers[first.Id] = wires;
            }
            else
            {
                collapsedAny = true;
                string aLabel = !string.IsNullOrEmpty(first.AChannelLabel)
                    ? first.AChannelLabel
                    : BundlePortLabel(first.PortChannelId, group.Select(g => g.APort));
                string bLabel = !string.IsNullOrEmpty(first.BChannelLabel)
                    ? first.BChannelLabel
                    : BundlePortLabel(first.PortChannelId, group.Select(g => g.BPort));

                var bundled = new DiagramLink(
                    first.Id,
                    first.A,
                    first.B,
                    aLabel,
                    bLabel,
                    first.Kind,
                    first.PortChannelId,
                    isFiber: group.Any(g => g.IsFiber),
                    mediaType: first.MediaType ?? group.Select(g => g.MediaType).FirstOrDefault(m => !string.IsNullOrEmpty(m)))
                {
                    BundleIndex = bIdx,
                    SourceWire = first.SourceWire,
                    AChannelLabel = first.AChannelLabel,
                    BChannelLabel = first.BChannelLabel
                };
                outputLinks.Add(bundled);
                bundleMembers[bundled.Id] = wires;
            }
        }

        if (!collapsedAny) return layout;

        var rerouted = layout.CreateSnapshot(outputLinks);
        DiagramLayoutEngine.Reroute(rerouted, new DiagramOptions { LabelW = layout.LabelWidth, LabelH = layout.LabelHeight });
        return rerouted;
    }

    private static string BundlePortLabel(string? channelId, IEnumerable<string> ports)
    {
        if (!string.IsNullOrWhiteSpace(channelId)) return PortKey.FormatChannel(channelId);
        var distinct = ports.Select(PortKey.FormatShort).Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return distinct.Length > 1 ? $"{distinct.Length} ports" : distinct.FirstOrDefault() ?? "";
    }

    private static (double X, double Y) PortLabelOffset(string side, double width)
    {
        double gap = width / 2 + 0.04;
        return side switch
        {
            "top" => (0, gap), "bottom" => (0, -gap), "left" => (-gap, 0), _ => (gap, 0)
        };
    }

    private static (int DirX, int DirY) InwardConnectionDirection(string? side, double x, double y, double width, double height) =>
        side?.ToLowerInvariant() switch
        {
            "bottom" => (0, 1),
            "top" => (0, -1),
            "left" => (1, 0),
            "right" => (-1, 0),
            _ => NearestEdgeInwardDirection(x, y, width, height)
        };

    private static (int DirX, int DirY) NearestEdgeInwardDirection(double x, double y, double width, double height)
    {
        double distLeft = x;
        double distRight = width - x;
        double distBottom = y;
        double distTop = height - y;
        double minHoriz = Math.Min(distLeft, distRight);
        double minVert = Math.Min(distBottom, distTop);
        if (minHoriz < minVert)
            return distLeft <= distRight ? (1, 0) : (-1, 0);
        return distBottom <= distTop ? (0, 1) : (0, -1);
    }

    private static string SlotFormula(int id, int slot)
    {
        string shape = $"Sheet.{id}!";
        return $"PAR(PNT({shape}Connections.VC_Port_{slot + 1}.X,{shape}Connections.VC_Port_{slot + 1}.Y))";
    }

    private static string RouteAxis(IReadOnlyList<RoutePoint> points, int index, bool horizontal, double pageCoordinate, double beginPageCoord, double endPageCoord)
    {
        double Axis(RoutePoint point) => horizontal ? point.X : point.Y;
        string extent = horizontal ? "Width" : "Height";
        if (index == points.Count - 1) return extent;
        int first = index, last = index;
        while (first > 0 && Math.Abs(Axis(points[first - 1]) - Axis(points[index])) < 0.0001) first--;
        while (last < points.Count - 1 && Math.Abs(Axis(points[last + 1]) - Axis(points[index])) < 0.0001) last++;
        if (first == 0 && last == points.Count - 1) return index <= (points.Count - 1) / 2 ? "0" : extent;
        if (first == 0) return "0";
        if (last == points.Count - 1) return extent;

        double span = endPageCoord - beginPageCoord;
        double rel = pageCoordinate - beginPageCoord;
        if (Math.Abs(span) > 0.001)
        {
            double t = rel / span;
            if (t >= -0.001 && t <= 1.001)
                return $"{extent}*{Math.Clamp(t, 0.0, 1.0).ToString("F4", CultureInfo.InvariantCulture)}";
        }

        double maxEnd = Math.Max(beginPageCoord, endPageCoord);
        if (pageCoordinate > maxEnd + 0.0001)
            return $"MAX(0,{extent})+{Inv(pageCoordinate - maxEnd)} in";

        double minEnd = Math.Min(beginPageCoord, endPageCoord);
        if (pageCoordinate < minEnd - 0.0001)
            return $"MIN(0,{extent})-{Inv(minEnd - pageCoordinate)} in";

        return "0";
    }

    private static string CanvasRoleColor(string role) => role switch
    {
        "Core" or "Core Switch" => "#0284C7",
        "Distribution" or "Distribution Switch" => "#3730A3",
        "AP" or "Campus AP" => "#10B981",
        "Phone" or "IP Phone" or "IP Phones" => "#F59E0B",
        "WLC" or "WLC Controller" or "Wireless Controller" or "Wireless Controller (WLC)" => "#0D9488",
        "Router" or "Firewall" => "#DC2626",
        _ => "#546E7A"
    };

    /// <summary>
    /// Ensures a string contains only characters permitted by W3C XML 1.0 specifications:
    /// 0x09 (Tab), 0x0A (LF), 0x0D (CR), 0x20-0xD7FF, 0xE000-0xFFFD, 0x10000-0x10FFFF.
    /// Control characters (e.g. 0x08 backspace, 0x07 bell, 0x00 null) are eliminated.
    /// </summary>
    private static string SanitizeXml(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        // Quick check: if all characters are valid, return unchanged without allocating
        bool hasInvalid = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int code = (int)c;
            if (code < 0x20 && code != 0x9 && code != 0xA && code != 0xD)
            {
                hasInvalid = true;
                break;
            }
            if (code == 0x7F || (code >= 0xD800 && code <= 0xDFFF && !char.IsSurrogatePair(text, i)))
            {
                hasInvalid = true;
                break;
            }
            if (char.IsSurrogatePair(text, i))
            {
                i++; // skip high surrogate pair trail
            }
        }

        if (!hasInvalid) return text;

        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int code = (int)c;

            if (code == 0x9 || code == 0xA || code == 0xD ||
                (code >= 0x20 && code <= 0xD7FF) ||
                (code >= 0xE000 && code <= 0xFFFD))
            {
                sb.Append(c);
            }
            else if (char.IsSurrogatePair(text, i))
            {
                int utf32 = char.ConvertToUtf32(text, i);
                if (utf32 >= 0x10000 && utf32 <= 0x10FFFF)
                {
                    sb.Append(c);
                    sb.Append(text[i + 1]);
                }
                i++;
            }
        }

        return sb.ToString();
    }
}
