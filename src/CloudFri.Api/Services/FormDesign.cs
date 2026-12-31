using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CloudFri.Api.Services;

/// <summary>
/// 在线设计流程模板：设计结构 JSON 的字段提取/校验、按设计生成填充 .docx、Word 模板转设计结构。
/// 设计结构：{title,subtitle,titleSize,subtitleSize,fontSize,cellPadding,colWidths:[百分比],remark,
/// rows:[{height,cells:[{kind:label|field|blank|sign,text,field,colspan,rowspan,hidden,align,bold,fontSize,bg}]}]}
/// hidden 为被合并覆盖的单元格（渲染跳过、docx 生成 vMerge continue）。
/// </summary>
public static class FormDesign
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly Regex Placeholder = new(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);

    public static JsonElement? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
        catch { return null; }
    }

    private static string Str(JsonElement e, string key, string def = "") =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? def : def;
    private static double Num(JsonElement e, string key, double def) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble() : def;
    private static bool Bool(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
    private static int Int(JsonElement e, string key, int def) => (int)Math.Round(Num(e, key, def));

    /// <summary>从设计结构提取字段名（去重、按出现顺序）；结构不合法返回 null。</summary>
    public static List<string>? ExtractFields(string? designJson)
    {
        var root = Parse(designJson);
        if (root is not { } d || d.ValueKind != JsonValueKind.Object) return null;
        if (!d.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() == 0)
            return null;
        var fields = new List<string>();
        foreach (var row in rows.EnumerateArray())
        {
            if (!row.TryGetProperty("cells", out var cells) || cells.ValueKind != JsonValueKind.Array) continue;
            foreach (var cell in cells.EnumerateArray())
            {
                if (Bool(cell, "hidden")) continue;
                var kind = Str(cell, "kind", "label");
                if (kind == "field")
                {
                    var name = Str(cell, "field").Trim();
                    if (name.Length > 0 && !fields.Contains(name)) fields.Add(name);
                }
                foreach (Match m in Placeholder.Matches(Str(cell, "text")))
                {
                    var name = m.Groups[1].Value.Trim();
                    if (name.Length > 0 && !fields.Contains(name)) fields.Add(name);
                }
            }
        }
        return fields;
    }

    // ---------- 按设计生成填充 docx ----------
    public static byte[] GenerateDocx(string designJson, IReadOnlyDictionary<string, string> values)
    {
        var d = Parse(designJson) ?? throw new InvalidDataException("设计结构不合法");
        var fontSize = Num(d, "fontSize", 14);
        var padding = Num(d, "cellPadding", 9);
        var widths = new List<double>();
        if (d.TryGetProperty("colWidths", out var cw) && cw.ValueKind == JsonValueKind.Array)
            widths = cw.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number)
                .Select(x => Math.Max(1, x.GetDouble())).ToList();
        if (widths.Count == 0) widths = new List<double> { 25, 75 };
        var totalW = widths.Sum();
        const int tableTwips = 9638; // A4 宽 11906 - 左右页边距各 1134
        var gridTwips = widths.Select(w => (int)Math.Round(w / totalW * tableTwips)).ToList();

        XElement Run(string text, double sizePt, bool bold, string? color = null)
        {
            var rPr = new XElement(W + "rPr",
                new XElement(W + "rFonts",
                    new XAttribute(W + "ascii", "Microsoft YaHei"), new XAttribute(W + "eastAsia", "Microsoft YaHei"),
                    new XAttribute(W + "hAnsi", "Microsoft YaHei")),
                new XElement(W + "sz", new XAttribute(W + "val", ((int)Math.Round(sizePt * 2)).ToString())),
                new XElement(W + "szCs", new XAttribute(W + "val", ((int)Math.Round(sizePt * 2)).ToString())));
            if (bold) rPr.Add(new XElement(W + "b"));
            if (color != null) rPr.Add(new XElement(W + "color", new XAttribute(W + "val", color)));
            var run = new XElement(W + "r", rPr);
            var lines = (text ?? "").Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) run.Add(new XElement(W + "br"));
                run.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), lines[i]));
            }
            return run;
        }
        XElement Para(string text, double sizePt, bool bold, string align, int after = 0, string? color = null)
        {
            var pPr = new XElement(W + "pPr",
                new XElement(W + "jc", new XAttribute(W + "val", align)),
                new XElement(W + "spacing", new XAttribute(W + "after", after.ToString()),
                    new XAttribute(W + "line", "360"), new XAttribute(W + "lineRule", "auto")));
            return new XElement(W + "p", pPr, Run(text, sizePt, bold, color));
        }
        string FillText(string text) => Placeholder.Replace(text ?? "",
            m => values.TryGetValue(m.Groups[1].Value.Trim(), out var v) ? v : "");

        var body = new XElement(W + "body");
        var title = Str(d, "title");
        var subtitle = Str(d, "subtitle");
        if (title.Length > 0) body.Add(Para(title, Num(d, "titleSize", 18), true, "center", 60));
        if (subtitle.Length > 0) body.Add(Para(subtitle, Num(d, "subtitleSize", 16), true, "center", 240));

        var tblPr = new XElement(W + "tblPr",
            new XElement(W + "tblW", new XAttribute(W + "w", tableTwips.ToString()), new XAttribute(W + "type", "dxa")),
            new XElement(W + "tblLayout", new XAttribute(W + "type", "fixed")),
            new XElement(W + "tblBorders",
                new[] { "top", "left", "bottom", "right", "insideH", "insideV" }.Select(b =>
                    new XElement(W + b, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", "6"),
                        new XAttribute(W + "space", "0"), new XAttribute(W + "color", "666666")))),
            new XElement(W + "tblCellMar",
                new XElement(W + "top", new XAttribute(W + "w", ((int)(padding * 15)).ToString()), new XAttribute(W + "type", "dxa")),
                new XElement(W + "bottom", new XAttribute(W + "w", ((int)(padding * 15)).ToString()), new XAttribute(W + "type", "dxa")),
                new XElement(W + "left", new XAttribute(W + "w", "170"), new XAttribute(W + "type", "dxa")),
                new XElement(W + "right", new XAttribute(W + "w", "170"), new XAttribute(W + "type", "dxa"))));
        var tbl = new XElement(W + "tbl", tblPr,
            new XElement(W + "tblGrid", gridTwips.Select(w =>
                new XElement(W + "gridCol", new XAttribute(W + "w", w.ToString())))));

        if (d.TryGetProperty("rows", out var rows) && rows.ValueKind == JsonValueKind.Array)
        {
            var vCover = new Dictionary<int, int>(); // 列 -> 纵向合并覆盖到的最后一行
            var rowIdx = -1;
            foreach (var row in rows.EnumerateArray())
            {
                rowIdx++;
                var tr = new XElement(W + "tr");
                var height = Num(row, "height", 0);
                if (height > 0)
                    tr.Add(new XElement(W + "trPr", new XElement(W + "trHeight",
                        new XAttribute(W + "val", ((int)(height * 15)).ToString()),
                        new XAttribute(W + "hRule", "atLeast"))));
                if (!row.TryGetProperty("cells", out var cells) || cells.ValueKind != JsonValueKind.Array)
                { tbl.Add(tr); continue; }
                var col = 0;
                var skipUntil = 0; // 横向合并覆盖到的列（被覆盖格不输出，gridSpan 已占位）
                foreach (var cell in cells.EnumerateArray())
                {
                    var colspan = Math.Max(1, Int(cell, "colspan", 1));
                    var rowspan = Math.Max(1, Int(cell, "rowspan", 1));
                    if (col < skipUntil) { col++; continue; }
                    var isVCovered = Bool(cell, "hidden") && vCover.TryGetValue(col, out var until) && until >= rowIdx;
                    var cellTwips = gridTwips.Skip(col).Take(colspan).Sum();
                    var tcPr = new XElement(W + "tcPr",
                        new XElement(W + "tcW", new XAttribute(W + "w", cellTwips.ToString()), new XAttribute(W + "type", "dxa")));
                    if (colspan > 1) tcPr.Add(new XElement(W + "gridSpan", new XAttribute(W + "val", colspan.ToString())));
                    if (isVCovered)
                        tcPr.Add(new XElement(W + "vMerge"));
                    else if (!Bool(cell, "hidden") && rowspan > 1)
                    {
                        tcPr.Add(new XElement(W + "vMerge", new XAttribute(W + "val", "restart")));
                        for (var cc = col; cc < col + colspan; cc++) vCover[cc] = rowIdx + rowspan - 1;
                    }
                    var bg = Str(cell, "bg").TrimStart('#');
                    if (bg.Length == 6)
                        tcPr.Add(new XElement(W + "shd", new XAttribute(W + "val", "clear"),
                            new XAttribute(W + "color", "auto"), new XAttribute(W + "fill", bg.ToUpperInvariant())));
                    tcPr.Add(new XElement(W + "vAlign", new XAttribute(W + "val", "top")));
                    var tc = new XElement(W + "tc", tcPr);
                    if (!Bool(cell, "hidden"))
                    {
                        var kind = Str(cell, "kind", "label");
                        var align = Str(cell, "align", "left") switch { "center" => "center", "right" => "right", _ => "left" };
                        var size = Num(cell, "fontSize", 0) > 0 ? Num(cell, "fontSize", fontSize) : fontSize;
                        var bold = Bool(cell, "bold");
                        string text;
                        if (kind == "field")
                        {
                            var tpl = Str(cell, "text");
                            text = tpl.Length > 0 ? FillText(tpl)
                                : values.TryGetValue(Str(cell, "field").Trim(), out var v) ? v : "";
                        }
                        else text = FillText(Str(cell, "text"));
                        tc.Add(Para(text, size, bold, align));
                        if (kind == "sign")
                        {
                            tc.Add(Para("", size, false, "left"));
                            tc.Add(Para("签字：　　　　　　日期：　　　　　", Math.Max(9, size - 2), false, "right", 0, "999999"));
                        }
                    }
                    else tc.Add(new XElement(W + "p"));
                    tr.Add(tc);
                    if (!Bool(cell, "hidden") && colspan > 1) skipUntil = col + colspan;
                    col++;
                }
                tbl.Add(tr);
            }
        }
        body.Add(tbl);
        var remark = Str(d, "remark");
        if (remark.Length > 0) body.Add(Para(remark, Math.Max(10, fontSize - 1), false, "left", 0));
        body.Add(new XElement(W + "sectPr",
            new XElement(W + "pgSz", new XAttribute(W + "w", "11906"), new XAttribute(W + "h", "16838")),
            new XElement(W + "pgMar", new XAttribute(W + "top", "1134"), new XAttribute(W + "right", "1134"),
                new XAttribute(W + "bottom", "1134"), new XAttribute(W + "left", "1134"))));

        var document = new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(W + "document",
                new XAttribute(XNamespace.Xmlns + "w", W.NamespaceName), body));
        var contentTypes = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(XName.Get("Types", "http://schemas.openxmlformats.org/package/2006/content-types"),
                new XElement(XName.Get("Default", "http://schemas.openxmlformats.org/package/2006/content-types"),
                    new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(XName.Get("Default", "http://schemas.openxmlformats.org/package/2006/content-types"),
                    new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                new XElement(XName.Get("Override", "http://schemas.openxmlformats.org/package/2006/content-types"),
                    new XAttribute("PartName", "/word/document.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"))));
        var rels = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(XName.Get("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships"),
                new XElement(XName.Get("Relationship", "http://schemas.openxmlformats.org/package/2006/relationships"),
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                    new XAttribute("Target", "word/document.xml"))));

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, XDocument doc)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                using var s = entry.Open();
                using var w = new StreamWriter(s, new UTF8Encoding(false));
                doc.Save(w);
            }
            Add("[Content_Types].xml", contentTypes);
            Add("_rels/.rels", rels);
            Add("word/document.xml", document);
        }
        return ms.ToArray();
    }

    // ---------- Word 模板转设计结构 ----------
    /// <summary>把 docx 模板的标题段落+表格转成设计结构 JSON（占位符单元格转字段，合并/列宽/对齐/加粗/底纹尽量保留）。</summary>
    public static string FromDocx(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("不是有效的 docx 文件");
        XDocument doc;
        using (var s = entry.Open()) doc = XDocument.Load(s);
        var body = doc.Root?.Element(W + "body") ?? throw new InvalidDataException("不是有效的 docx 文件");
        string ParaText(XElement p) => string.Concat(p.Descendants(W + "t").Select(t => t.Value)).Trim();

        var parasBefore = new List<string>();
        var parasAfter = new List<string>();
        var tables = new List<XElement>();
        var seenTable = false;
        foreach (var el in body.Elements())
        {
            if (el.Name == W + "tbl") { tables.Add(el); seenTable = true; }
            else if (el.Name == W + "p")
            {
                var t = ParaText(el);
                if (t.Length == 0) continue;
                (seenTable ? parasAfter : parasBefore).Add(t);
            }
        }

        var rowsOut = new List<object>();
        List<double> colWidths = new();
        foreach (var tbl in tables)
        {
            var grid = tbl.Element(W + "tblGrid")?.Elements(W + "gridCol")
                .Select(g => int.TryParse(g.Attribute(W + "w")?.Value, out var w) ? w : 0).ToList() ?? new List<int>();
            if (colWidths.Count == 0 && grid.Sum() > 0)
                colWidths = grid.Select(w => Math.Round(w * 100.0 / grid.Sum(), 1)).ToList();
            var trs = tbl.Elements(W + "tr").ToList();
            // 预计算 rowspan：vMerge restart 向下数 continue
            for (var ri = 0; ri < trs.Count; ri++)
            {
                var cellsOut = new List<object>();
                var col = 0;
                foreach (var tc in trs[ri].Elements(W + "tc"))
                {
                    var tcPr = tc.Element(W + "tcPr");
                    var gridSpan = int.TryParse(tcPr?.Element(W + "gridSpan")?.Attribute(W + "val")?.Value, out var gs) ? gs : 1;
                    var vMerge = tcPr?.Element(W + "vMerge");
                    var isContinue = vMerge != null && vMerge.Attribute(W + "val")?.Value != "restart";
                    if (isContinue)
                    {
                        cellsOut.Add(new Dictionary<string, object?>
                        { ["kind"] = "blank", ["text"] = "", ["colspan"] = gridSpan, ["rowspan"] = 1, ["hidden"] = true });
                        col += gridSpan;
                        continue;
                    }
                    var rowspan = 1;
                    if (vMerge != null)
                        for (var rj = ri + 1; rj < trs.Count; rj++)
                        {
                            var c2 = 0; var found = false;
                            foreach (var tc2 in trs[rj].Elements(W + "tc"))
                            {
                                var gs2 = int.TryParse(tc2.Element(W + "tcPr")?.Element(W + "gridSpan")?.Attribute(W + "val")?.Value, out var g2) ? g2 : 1;
                                if (c2 == col)
                                {
                                    var vm2 = tc2.Element(W + "tcPr")?.Element(W + "vMerge");
                                    found = vm2 != null && vm2.Attribute(W + "val")?.Value != "restart";
                                    break;
                                }
                                c2 += gs2;
                            }
                            if (!found) break;
                            rowspan++;
                        }
                    var text = string.Join("\n", tc.Elements(W + "p").Select(ParaText).Where(t => t.Length > 0));
                    var fields = Placeholder.Matches(text).Select(m => m.Groups[1].Value.Trim()).ToList();
                    var firstPara = tc.Elements(W + "p").FirstOrDefault();
                    var jc = firstPara?.Element(W + "pPr")?.Element(W + "jc")?.Attribute(W + "val")?.Value;
                    var rPr = tc.Descendants(W + "rPr").FirstOrDefault();
                    var bold = rPr?.Element(W + "b") != null;
                    var fill = tcPr?.Element(W + "shd")?.Attribute(W + "fill")?.Value;
                    var cell = new Dictionary<string, object?>
                    {
                        ["kind"] = fields.Count > 0 ? "field" : (text.Length > 0 ? "label" : "blank"),
                        ["text"] = fields.Count == 1 && Placeholder.Replace(text, "").Trim().Length == 0 ? "" : text,
                        ["colspan"] = gridSpan, ["rowspan"] = rowspan, ["hidden"] = false,
                        ["align"] = jc switch { "center" => "center", "right" => "right", _ => "left" },
                        ["bold"] = bold
                    };
                    if (fields.Count > 0) cell["field"] = fields[0];
                    if (!string.IsNullOrEmpty(fill) && fill != "auto") cell["bg"] = "#" + fill;
                    cellsOut.Add(cell);
                    col += gridSpan;
                }
                rowsOut.Add(new Dictionary<string, object?> { ["height"] = 0, ["cells"] = cellsOut });
            }
        }
        if (colWidths.Count == 0) colWidths = new List<double> { 25, 75 };
        var design = new Dictionary<string, object?>
        {
            ["title"] = parasBefore.ElementAtOrDefault(0) ?? "",
            ["subtitle"] = parasBefore.ElementAtOrDefault(1) ?? "",
            ["titleSize"] = 18, ["subtitleSize"] = 16, ["fontSize"] = 14, ["cellPadding"] = 9,
            ["colWidths"] = colWidths, ["rows"] = rowsOut,
            ["remark"] = string.Join(" ", parasAfter.Concat(parasBefore.Skip(2)))
        };
        return JsonSerializer.Serialize(design,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }
}
