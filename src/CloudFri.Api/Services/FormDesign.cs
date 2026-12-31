using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CloudFri.Api.Services;

/// <summary>
/// 在线设计流程模板：设计结构 JSON 的字段提取/校验、按设计生成填充 .docx、Word 模板转设计结构。
/// 设计结构（区块模型）：{version:2,fontSize,blocks:[区块...]}，区块类型：
/// heading 标题 / text 自由文本段落 / table 表格 / sign 签名栏，各带 font/fontSize/bold/align 等。
/// 旧版纯表格结构 {title,subtitle,rows,remark,colWidths} 自动转区块兼容。
/// 表格单元格 hidden 为被合并覆盖的格（渲染跳过、docx 生成 vMerge continue）。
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
    private static bool Bool(JsonElement e, string key, bool def = false) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v)
            ? v.ValueKind == JsonValueKind.True : def;
    private static int Int(JsonElement e, string key, int def) => (int)Math.Round(Num(e, key, def));
    private static bool Has(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out _);

    /// <summary>取区块列表；旧版结构合成 heading+table+text 区块（JsonElement 借道序列化）。</summary>
    private static List<JsonElement> Blocks(JsonElement d)
    {
        if (d.TryGetProperty("blocks", out var blocks) && blocks.ValueKind == JsonValueKind.Array
            && blocks.GetArrayLength() > 0)
            return blocks.EnumerateArray().ToList();
        var synth = new List<Dictionary<string, object?>>();
        var title = Str(d, "title");
        var subtitle = Str(d, "subtitle");
        if (title.Length > 0) synth.Add(new() { ["type"] = "heading", ["text"] = title,
            ["fontSize"] = Num(d, "titleSize", 18), ["bold"] = true, ["align"] = "center", ["marginBottom"] = 2 });
        if (subtitle.Length > 0) synth.Add(new() { ["type"] = "heading", ["text"] = subtitle,
            ["fontSize"] = Num(d, "subtitleSize", 16), ["bold"] = true, ["align"] = "center", ["marginBottom"] = 14 });
        var table = new Dictionary<string, object?> { ["type"] = "table",
            ["cellPadding"] = Num(d, "cellPadding", 9) };
        if (d.TryGetProperty("colWidths", out var cw)) table["colWidths"] = cw.Clone();
        if (d.TryGetProperty("rows", out var rows)) table["rows"] = rows.Clone();
        synth.Add(table);
        var remark = Str(d, "remark");
        if (remark.Length > 0) synth.Add(new() { ["type"] = "text", ["text"] = remark,
            ["fontSize"] = Math.Max(11, Num(d, "fontSize", 14) - 1), ["marginTop"] = 8 });
        var json = JsonSerializer.Serialize(synth);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }

    /// <summary>从设计结构提取字段名（去重、按出现顺序）；结构不合法返回 null。</summary>
    public static List<string>? ExtractFields(string? designJson)
    {
        var root = Parse(designJson);
        if (root is not { } d || d.ValueKind != JsonValueKind.Object) return null;
        var blocks = Blocks(d);
        if (blocks.Count == 0) return null;
        var fields = new List<string>();
        void Add(string n) { n = n.Trim(); if (n.Length > 0 && !fields.Contains(n)) fields.Add(n); }
        void Scan(string text) { foreach (Match m in Placeholder.Matches(text)) Add(m.Groups[1].Value); }
        foreach (var b in blocks)
        {
            if (Str(b, "type") == "table")
            {
                if (!b.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) continue;
                foreach (var row in rows.EnumerateArray())
                {
                    if (!row.TryGetProperty("cells", out var cells) || cells.ValueKind != JsonValueKind.Array) continue;
                    foreach (var cell in cells.EnumerateArray())
                    {
                        if (Bool(cell, "hidden")) continue;
                        if (Str(cell, "kind", "label") == "field") Add(Str(cell, "field"));
                        Scan(Str(cell, "text"));
                    }
                }
            }
            else Scan(Str(b, "text"));
        }
        return fields;
    }

    // ---------- 按设计生成填充 docx ----------
    public static byte[] GenerateDocx(string designJson, IReadOnlyDictionary<string, string> values)
    {
        var d = Parse(designJson) ?? throw new InvalidDataException("设计结构不合法");
        var fontSize = Num(d, "fontSize", 14);
        var landscape = Str(d, "orientation") == "landscape";
        var tableTwips = (landscape ? 16838 : 11906) - 2268; // A4 宽 - 左右页边距各 1134

        XElement Run(string text, double sizePt, bool bold, string? font = null, bool italic = false, string? color = null)
        {
            var fontName = string.IsNullOrWhiteSpace(font) ? "Microsoft YaHei" : font!;
            var rPr = new XElement(W + "rPr",
                new XElement(W + "rFonts",
                    new XAttribute(W + "ascii", fontName), new XAttribute(W + "eastAsia", fontName),
                    new XAttribute(W + "hAnsi", fontName), new XAttribute(W + "cs", fontName)),
                new XElement(W + "sz", new XAttribute(W + "val", ((int)Math.Round(sizePt * 2)).ToString())),
                new XElement(W + "szCs", new XAttribute(W + "val", ((int)Math.Round(sizePt * 2)).ToString())));
            if (bold) rPr.Add(new XElement(W + "b"));
            if (italic) rPr.Add(new XElement(W + "i"));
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
        XElement Para(string text, double sizePt, bool bold, string align, int after = 0,
            string? font = null, bool italic = false, string? color = null, int before = 0)
        {
            var pPr = new XElement(W + "pPr",
                new XElement(W + "jc", new XAttribute(W + "val", align)),
                new XElement(W + "spacing", new XAttribute(W + "before", before.ToString()),
                    new XAttribute(W + "after", after.ToString()),
                    new XAttribute(W + "line", "360"), new XAttribute(W + "lineRule", "auto")));
            return new XElement(W + "p", pPr, Run(text, sizePt, bold, font, italic, color));
        }
        string FillText(string text) => Placeholder.Replace(text ?? "",
            m => values.TryGetValue(m.Groups[1].Value.Trim(), out var v) ? v : "");
        string AlignOf(JsonElement e) => Str(e, "align", "left") switch
        { "center" => "center", "right" => "right", _ => "left" };

        XElement TableEl(List<double> widths, double padding, bool bordered = true, double paddingX = 12)
        {
            var totalW = widths.Sum();
            var gridTwips = widths.Select(w => (int)Math.Round(w / totalW * tableTwips)).ToList();
            var borders = new[] { "top", "left", "bottom", "right", "insideH", "insideV" }.Select(bn =>
                new XElement(W + bn, new XAttribute(W + "val", bordered ? "single" : "none"),
                    new XAttribute(W + "sz", "6"), new XAttribute(W + "space", "0"),
                    new XAttribute(W + "color", "666666")));
            var tblPr = new XElement(W + "tblPr",
                new XElement(W + "tblW", new XAttribute(W + "w", tableTwips.ToString()), new XAttribute(W + "type", "dxa")),
                new XElement(W + "tblLayout", new XAttribute(W + "type", "fixed")),
                new XElement(W + "tblBorders", borders),
                new XElement(W + "tblCellMar",
                    new XElement(W + "top", new XAttribute(W + "w", ((int)(padding * 15)).ToString()), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "bottom", new XAttribute(W + "w", ((int)(padding * 15)).ToString()), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "left", new XAttribute(W + "w", ((int)(paddingX * 15)).ToString()), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "right", new XAttribute(W + "w", ((int)(paddingX * 15)).ToString()), new XAttribute(W + "type", "dxa"))));
            return new XElement(W + "tbl", tblPr,
                new XElement(W + "tblGrid", gridTwips.Select(w =>
                    new XElement(W + "gridCol", new XAttribute(W + "w", w.ToString())))));
        }

        XElement BuildTable(JsonElement b)
        {
            var padding = Num(b, "cellPadding", 9);
            var widths = new List<double>();
            if (b.TryGetProperty("colWidths", out var cw) && cw.ValueKind == JsonValueKind.Array)
                widths = cw.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number)
                    .Select(x => Math.Max(1, x.GetDouble())).ToList();
            if (widths.Count == 0) widths = new List<double> { 25, 75 };
            var totalW = widths.Sum();
            var gridTwips = widths.Select(w => (int)Math.Round(w / totalW * tableTwips)).ToList();
            var tbl = TableEl(widths, padding, true, Num(b, "cellPaddingX", 12));
            if (!b.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) return tbl;
            var vCover = new Dictionary<int, int>();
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
                var skipUntil = 0;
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
                    // Excel 转设计带入的逐边边框（CSS 串如 "0.5pt solid #000"/"none"）-> tcBorders
                    if (cell.TryGetProperty("borders", out var bd) && bd.ValueKind == JsonValueKind.Object)
                    {
                        XElement BorderSide(string side)
                        {
                            var css = Str(bd, side, "none");
                            if (css == "none" || css.Length == 0)
                                return new XElement(W + side, new XAttribute(W + "val", "none"),
                                    new XAttribute(W + "sz", "0"), new XAttribute(W + "space", "0"),
                                    new XAttribute(W + "color", "auto"));
                            var m = Regex.Match(css, @"([\d.]+)pt\s+(\w+)\s+#([0-9a-fA-F]{6})");
                            var pt = m.Success && double.TryParse(m.Groups[1].Value,
                                System.Globalization.NumberStyles.Any,
                                System.Globalization.CultureInfo.InvariantCulture, out var pv) ? pv : 0.5;
                            var kind = m.Success ? m.Groups[2].Value : "solid";
                            return new XElement(W + side,
                                new XAttribute(W + "val", kind switch
                                { "dashed" => "dashed", "dotted" => "dotted", "double" => "double", _ => "single" }),
                                new XAttribute(W + "sz", Math.Max(2, (int)Math.Round(pt * 8)).ToString()),
                                new XAttribute(W + "space", "0"),
                                new XAttribute(W + "color", m.Success ? m.Groups[3].Value.ToUpperInvariant() : "666666"));
                        }
                        tcPr.Add(new XElement(W + "tcBorders",
                            BorderSide("top"), BorderSide("left"), BorderSide("bottom"), BorderSide("right")));
                    }
                    var bg = Str(cell, "bg").TrimStart('#');
                    if (bg.Length == 6)
                        tcPr.Add(new XElement(W + "shd", new XAttribute(W + "val", "clear"),
                            new XAttribute(W + "color", "auto"), new XAttribute(W + "fill", bg.ToUpperInvariant())));
                    tcPr.Add(new XElement(W + "vAlign", new XAttribute(W + "val",
                        Str(cell, "valign", "top") switch { "center" => "center", "bottom" => "bottom", _ => "top" })));
                    var tc = new XElement(W + "tc", tcPr);
                    if (!Bool(cell, "hidden"))
                    {
                        var kind = Str(cell, "kind", "label");
                        var size = Num(cell, "fontSize", 0) > 0 ? Num(cell, "fontSize", fontSize) : fontSize;
                        var bold = Bool(cell, "bold");
                        var font = Str(cell, "font");
                        string text;
                        if (kind == "field")
                        {
                            var tpl = Str(cell, "text");
                            text = tpl.Length > 0 ? FillText(tpl)
                                : values.TryGetValue(Str(cell, "field").Trim(), out var v) ? v : "";
                        }
                        else if (cell.TryGetProperty("sumFields", out var sf) && sf.ValueKind == JsonValueKind.Array)
                        {
                            // Excel SUM 小计格：按填写值实时求和
                            var sum = sf.EnumerateArray()
                                .Select(x => x.GetString() ?? "")
                                .Sum(n => values.TryGetValue(n, out var sv)
                                    && double.TryParse(sv.Replace(",", ""),
                                        System.Globalization.NumberStyles.Any,
                                        System.Globalization.CultureInfo.InvariantCulture, out var nv) ? nv : 0);
                            text = sum.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);
                        }
                        else text = FillText(Str(cell, "text"));
                        tc.Add(Para(text, size, bold, AlignOf(cell), 0, font, Bool(cell, "italic")));
                        if (kind == "sign")
                        {
                            tc.Add(Para("", size, false, "left"));
                            tc.Add(Para("签字：　　　　　　日期：　　　　　", Math.Max(9, size - 2), false, "right", 0, font, false, "999999"));
                        }
                    }
                    else tc.Add(new XElement(W + "p"));
                    tr.Add(tc);
                    if (!Bool(cell, "hidden") && colspan > 1) skipUntil = col + colspan;
                    col++;
                }
                tbl.Add(tr);
            }
            return tbl;
        }

        XElement BuildSign(JsonElement b)
        {
            var labels = new List<string>();
            if (b.TryGetProperty("cols", out var cols) && cols.ValueKind == JsonValueKind.Array)
                foreach (var c in cols.EnumerateArray())
                    labels.Add(c.ValueKind == JsonValueKind.String ? c.GetString() ?? "" : Str(c, "label"));
            if (labels.Count == 0) labels.Add("签字：");
            var height = Num(b, "height", 110);
            var size = Num(b, "fontSize", 0) > 0 ? Num(b, "fontSize", fontSize) : fontSize;
            var font = Str(b, "font");
            var tbl = TableEl(labels.Select(_ => 100.0 / labels.Count).ToList(), 9, Bool(b, "bordered", true));
            var tr = new XElement(W + "tr",
                new XElement(W + "trPr", new XElement(W + "trHeight",
                    new XAttribute(W + "val", ((int)(height * 15)).ToString()),
                    new XAttribute(W + "hRule", "atLeast"))));
            foreach (var label in labels)
            {
                var tc = new XElement(W + "tc",
                    new XElement(W + "tcPr",
                        new XElement(W + "tcW", new XAttribute(W + "w", (tableTwips / labels.Count).ToString()), new XAttribute(W + "type", "dxa")),
                        new XElement(W + "vAlign", new XAttribute(W + "val", "top"))),
                    Para(FillText(label), size, Bool(b, "bold"), "left", 0, font));
                if (Bool(b, "showDate", true))
                {
                    tc.Add(Para("", size, false, "left"));
                    tc.Add(Para("签字：　　　　　　日期：　　　　　", Math.Max(9, size - 2), false, "right", 0, font, false, "999999"));
                }
                tr.Add(tc);
            }
            tbl.Add(tr);
            return tbl;
        }

        var body = new XElement(W + "body");
        foreach (var b in Blocks(d))
        {
            switch (Str(b, "type"))
            {
                case "heading":
                case "text":
                {
                    var size = Num(b, "fontSize", 0) > 0 ? Num(b, "fontSize", fontSize) : fontSize;
                    body.Add(Para(FillText(Str(b, "text")), size, Bool(b, "bold"), AlignOf(b),
                        (int)(Num(b, "marginBottom", 0) * 15), Str(b, "font"), Bool(b, "italic"),
                        null, (int)(Num(b, "marginTop", 0) * 15)));
                    break;
                }
                case "table": body.Add(BuildTable(b)); break;
                case "sign": body.Add(BuildSign(b)); break;
            }
        }
        var pgSz = new XElement(W + "pgSz",
            new XAttribute(W + "w", landscape ? "16838" : "11906"),
            new XAttribute(W + "h", landscape ? "11906" : "16838"));
        if (landscape) pgSz.Add(new XAttribute(W + "orient", "landscape"));
        body.Add(new XElement(W + "sectPr", pgSz,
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
    /// <summary>把 docx 模板转成区块设计结构：表格外段落→标题/自由文本（带原字体字号加粗对齐），
    /// 表格→表格区块（占位符单元格转字段，合并/列宽/对齐/加粗/底纹/单元格字体字号尽量保留）。</summary>
    public static string FromDocx(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("不是有效的 docx 文件");
        XDocument doc;
        using (var s = entry.Open()) doc = XDocument.Load(s);
        var body = doc.Root?.Element(W + "body") ?? throw new InvalidDataException("不是有效的 docx 文件");
        string ParaText(XElement p) => string.Concat(p.Descendants(W + "t").Select(t => t.Value)).Trim();

        // 段落首个 run 的字体/字号/加粗/斜体/对齐
        (string Font, double Size, bool Bold, bool Italic, string Align) ParaStyle(XElement p)
        {
            var jc = p.Element(W + "pPr")?.Element(W + "jc")?.Attribute(W + "val")?.Value;
            var align = jc switch { "center" => "center", "right" => "right", _ => "left" };
            var rPr = p.Elements(W + "r").Select(r => r.Element(W + "rPr")).FirstOrDefault(x => x != null);
            var fonts = rPr?.Element(W + "rFonts");
            var font = fonts?.Attribute(W + "eastAsia")?.Value
                       ?? fonts?.Attribute(W + "ascii")?.Value
                       ?? fonts?.Attribute(W + "hAnsi")?.Value ?? "";
            var sz = rPr?.Element(W + "sz")?.Attribute(W + "val")?.Value;
            var size = int.TryParse(sz, out var hp) && hp > 0 ? hp / 2.0 : 0;
            var bold = rPr?.Element(W + "b") != null;
            var italic = rPr?.Element(W + "i") != null;
            return (font, size, bold, italic, align);
        }

        double ParaSpacingPx(XElement p, string side, double def)
        {
            var v = p.Element(W + "pPr")?.Element(W + "spacing")?.Attribute(W + side)?.Value;
            return int.TryParse(v, out var tw) ? Math.Round(tw / 15.0) : def;
        }

        Dictionary<string, object?> TableBlock(XElement tbl)
        {
            var grid = tbl.Element(W + "tblGrid")?.Elements(W + "gridCol")
                .Select(g => int.TryParse(g.Attribute(W + "w")?.Value, out var w) ? w : 0).ToList() ?? new List<int>();
            var colWidths = grid.Sum() > 0
                ? grid.Select(w => Math.Round(w * 100.0 / grid.Sum(), 1)).ToList()
                : new List<double> { 25, 75 };
            var rowsOut = new List<object>();
            var trs = tbl.Elements(W + "tr").ToList();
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
                    var paras = tc.Elements(W + "p").ToList();
                    var text = string.Join("\n", paras.Select(ParaText).Where(t => t.Length > 0));
                    var fields = Placeholder.Matches(text).Select(m => m.Groups[1].Value.Trim()).ToList();
                    var st = paras.Count > 0 ? ParaStyle(paras[0]) : ("", 0, false, false, "left");
                    var fill = tcPr?.Element(W + "shd")?.Attribute(W + "fill")?.Value;
                    var vAlign = tcPr?.Element(W + "vAlign")?.Attribute(W + "val")?.Value;
                    var cell = new Dictionary<string, object?>
                    {
                        ["kind"] = fields.Count > 0 ? "field" : (text.Length > 0 ? "label" : "blank"),
                        ["text"] = fields.Count == 1 && Placeholder.Replace(text, "").Trim().Length == 0 ? "" : text,
                        ["colspan"] = gridSpan, ["rowspan"] = rowspan, ["hidden"] = false,
                        ["align"] = st.Align, ["valign"] = vAlign is "center" or "bottom" ? vAlign : "top",
                        ["bold"] = st.Bold, ["italic"] = st.Italic,
                        ["font"] = st.Font, ["fontSize"] = st.Size
                    };
                    if (fields.Count > 0) cell["field"] = fields[0];
                    if (!string.IsNullOrEmpty(fill) && fill != "auto") cell["bg"] = "#" + fill;
                    cellsOut.Add(cell);
                    col += gridSpan;
                }
                // 行高：签名区多行高度靠 trHeight atLeast，不带过去复制版同样塌成一行
                var trH = trs[ri].Element(W + "trPr")?.Element(W + "trHeight");
                var trHVal = int.TryParse(trH?.Attribute(W + "val")?.Value, out var thv) ? thv : 0;
                var rowHeight = trHVal > 0 && trH?.Attribute(W + "hRule")?.Value != "auto"
                    ? Math.Round(trHVal / 15.0) : 0;
                rowsOut.Add(new Dictionary<string, object?> { ["height"] = rowHeight, ["cells"] = cellsOut });
            }
            return new Dictionary<string, object?>
            { ["type"] = "table", ["colWidths"] = colWidths, ["cellPadding"] = 9, ["rows"] = rowsOut };
        }

        var blocks = new List<object>();
        var seenTable = false;
        foreach (var el in body.Elements())
        {
            if (el.Name == W + "tbl") { blocks.Add(TableBlock(el)); seenTable = true; }
            else if (el.Name == W + "p")
            {
                var t = ParaText(el);
                if (t.Length == 0) continue;
                var st = ParaStyle(el);
                // 表格前居中大字当标题，其余（含表后备注）当自由文本，字体字号照原样带入
                var isHeading = !seenTable && st.Align == "center" && st.Size >= 15;
                blocks.Add(new Dictionary<string, object?>
                {
                    ["type"] = isHeading ? "heading" : "text", ["text"] = t,
                    ["font"] = st.Font, ["fontSize"] = st.Size > 0 ? st.Size : 14,
                    ["bold"] = st.Bold || isHeading, ["italic"] = st.Italic, ["align"] = st.Align,
                    ["marginTop"] = ParaSpacingPx(el, "before", seenTable ? 8 : 0),
                    ["marginBottom"] = ParaSpacingPx(el, "after", isHeading ? 6 : 4)
                });
            }
        }
        if (blocks.Count == 0) blocks.Add(TableBlock(new XElement(W + "tbl")));
        var design = new Dictionary<string, object?>
        { ["version"] = 2, ["fontSize"] = 14, ["blocks"] = blocks };
        return JsonSerializer.Serialize(design,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }
}
