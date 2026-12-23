using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

// Small, single-sheet XLSX exchange format for the translations. No Excel installation required.
internal static class TranslationSheet
{
    static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";
    const string Mime = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

    static XElement Link(int id, string type, string target) => new(Package + "Relationship",
        new XAttribute("Id", "rId" + id), new XAttribute("Type", Rel.NamespaceName + "/" + type), new XAttribute("Target", target));

    static XElement Part(string path, string type) => new(Types + "Override",
        new XAttribute("PartName", path), new XAttribute("ContentType", Mime + type + "+xml"));

    internal static void Write(string path, List<string[]> rows)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            WritePackage(zip, rows);
        File.WriteAllBytes(path, buffer.ToArray());
    }

    static void WritePackage(ZipArchive zip, List<string[]> rows)
    {
        void Add(string name, XElement element)
        {
            using var stream = zip.CreateEntry(name).Open();
            new XDocument(element).Save(stream, SaveOptions.DisableFormatting);
        }
        Add("[Content_Types].xml", new XElement(Types + "Types",
            new XElement(Types + "Default", new XAttribute("Extension", "rels"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(Types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            Part("/xl/workbook.xml", "sheet.main"), Part("/xl/styles.xml", "styles"), Part("/xl/worksheets/sheet1.xml", "worksheet")));
        Add("_rels/.rels", new XElement(Package + "Relationships", Link(1, "officeDocument", "xl/workbook.xml")));
        Add("xl/_rels/workbook.xml.rels", new XElement(Package + "Relationships",
            Link(1, "worksheet", "worksheets/sheet1.xml"), Link(2, "styles", "styles.xml")));
        Add("xl/workbook.xml", new XElement(Ns + "workbook", new XAttribute(XNamespace.Xmlns + "r", Rel),
            new XElement(Ns + "sheets", new XElement(Ns + "sheet", new XAttribute("name", "Translations"),
                new XAttribute("sheetId", 1), new XAttribute(Rel + "id", "rId1")))));
        Add("xl/styles.xml", XElement.Parse($@"<styleSheet xmlns='{Ns}'>
            <fonts count='2'><font><sz val='11'/></font><font><b/><color rgb='FFFFFFFF'/><sz val='11'/></font></fonts>
            <fills count='4'>
                <fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill>
                <fill><patternFill patternType='solid'><fgColor rgb='FF254759'/></patternFill></fill>
                <fill><patternFill patternType='solid'><fgColor rgb='FFE0F6F2'/></patternFill></fill>
            </fills>
            <borders count='1'><border/></borders>
            <cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs>
            <cellXfs count='3'>
                <xf xfId='0' numFmtId='49' fontId='0' fillId='0' borderId='0' applyAlignment='1'><alignment wrapText='1' vertical='center'/></xf>
                <xf xfId='0' numFmtId='49' fontId='1' fillId='2' borderId='0' applyFill='1' applyFont='1'/>
                <xf xfId='0' numFmtId='49' fontId='0' fillId='3' borderId='0' applyFill='1' applyAlignment='1'><alignment wrapText='1' vertical='center'/></xf>
            </cellXfs>
            <cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles>
        </styleSheet>"));
        var widths = new[] { 16, 35, 46, 46, 58, 46, 37 };
        var columns = widths.Select((w, i) => new XElement(Ns + "col", new XAttribute("min", i + 1),
            new XAttribute("max", i + 1), new XAttribute("width", w), new XAttribute("customWidth", 1)));
        var data = rows.Select((row, r) => new XElement(Ns + "row", new XAttribute("r", r + 1),
            row.Select((value, c) => new XElement(Ns + "c", new XAttribute("r", ((char)('A' + c)).ToString() + (r + 1)),
                new XAttribute("t", "inlineStr"), new XAttribute("s", r == 0 ? 1 : c == 3 || c == 4 ? 2 : 0),
                new XElement(Ns + "is", new XElement(Ns + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), value))))));
        Add("xl/worksheets/sheet1.xml", new XElement(Ns + "worksheet",
            new XElement(Ns + "sheetViews", new XElement(Ns + "sheetView", new XAttribute("workbookViewId", 0),
                new XElement(Ns + "pane", new XAttribute("xSplit", 2), new XAttribute("ySplit", 1),
                    new XAttribute("topLeftCell", "C2"), new XAttribute("activePane", "bottomRight"), new XAttribute("state", "frozen")))),
            new XElement(Ns + "cols", columns), new XElement(Ns + "sheetData", data),
            new XElement(Ns + "autoFilter", new XAttribute("ref", "A1:G" + rows.Count))));
    }

    static XElement Load(ZipArchiveEntry part)
    {
        if (part == null) throw new InvalidDataException("工作簿缺少翻译工作表。");
        const int limit = 16 * 1024 * 1024;
        if (part.Length > limit) throw new InvalidDataException("工作表过大。");
        using var stream = part.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit });
        return XElement.Load(reader, LoadOptions.PreserveWhitespace);
    }

    static string Content(XElement element) => string.Concat(element.Descendants(Ns + "t").Select(t => t.Value));

    internal static List<string[]> Read(string path, int columns)
    {
        using var zip = ZipFile.OpenRead(path);
        var strings = zip.GetEntry("xl/sharedStrings.xml");
        string[] shared = strings == null ? Array.Empty<string>() : Load(strings).Elements(Ns + "si").Select(Content).ToArray();
        var sheet = Load(zip.GetEntry("xl/worksheets/sheet1.xml"));
        var result = new List<string[]>();
        foreach (var row in sheet.Descendants(Ns + "row"))
        {
            var fields = new string[columns];
            foreach (var cell in row.Elements(Ns + "c"))
            {
                string address = (string)cell.Attribute("r");
                if (cell.Element(Ns + "f") != null) throw new InvalidDataException(address + " 含公式，请粘贴为纯文本。");
                string value = (string)cell.Element(Ns + "v") ?? "";
                string type = (string)cell.Attribute("t");
                if (type == "inlineStr") value = Content(cell);
                else if (type == "s") value = shared[int.Parse(value)];
                if (string.IsNullOrEmpty(value)) continue;
                int c = address[0] - 'A';
                if (c < 0 || c >= columns || !char.IsDigit(address[1]) || fields[c] != null)
                    throw new InvalidDataException("无效的单元格  " + address);
                fields[c] = value;
            }
            if (fields.Any(s => s != null)) result.Add(fields.Select(s => s ?? "").ToArray());
        }
        return result;
    }
}
