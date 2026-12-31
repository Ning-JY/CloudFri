using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CloudFri.Api.Services;

/// <summary>
/// Excel（.xlsx）流程模板处理：占位符 {{字段名}} 提取、预览 HTML 生成、填充导出。
/// 直接操作 zip 内的 workbook/sharedStrings/styles/sheet XML，不引第三方包。
/// 多 sheet 时取第一个有内容（有非空单元格）的 sheet 为模板页，其余忽略并给出提示。
/// 预览还原：合并单元格、列宽、行高、字体字号加粗斜体颜色、边框、底色、对齐换行、
/// 数字格式、打印方向/纸张/页边距；公式单元格预览显示缓存值，SUM(区域) 生成可随填写实时求和的占位。
/// 填充导出只替换占位符单元格（数字字段写数值、日期字段写日期序列值），
/// 其余单元格/公式/打印设置原样保留，格式不丢。
/// </summary>
public static class XlsxTemplate
{
    private static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly Regex Placeholder = new(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);

    /// <summary>预览 HTML 版本标记：存量旧预览缺此标记时按原文件自动重生成。</summary>
    public const string PreviewMarker = "data-xpv=\"1\"";

    public record Parsed(List<string> Fields, string PreviewHtml, string? Note, string SheetName, bool Landscape);

    // ---------- 工作簿读取 ----------
    private sealed class Book
    {
        public Dictionary<string, XDocument> Parts = new();
        public List<string> SharedStrings = new();
        public List<(string Name, string Part, int SheetId)> Sheets = new();
        public string? PrintArea; // 如 Sheet1!$B$1:$R$19（模板页的）
        public Styles Styles = new();
    }

    private sealed class Styles
    {
        public List<XElement> Fonts = new();
        public List<XElement> Fills = new();
        public List<XElement> Borders = new();
        public List<XElement> CellXfs = new();
        public Dictionary<int, string> NumFmts = new();
    }

    private static Book Load(byte[] xlsx)
    {
        var book = new Book();
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        foreach (var e in zip.Entries)
        {
            if (!e.FullName.EndsWith(".xml") && !e.FullName.EndsWith(".rels")) continue;
            using var s = e.Open();
            try { book.Parts[e.FullName] = XDocument.Load(s); } catch { /* 非 XML 部件跳过 */ }
        }
        if (!book.Parts.TryGetValue("xl/workbook.xml", out var wb))
            throw new InvalidDataException("不是有效的 .xlsx 文件");
        // sharedStrings
        if (book.Parts.TryGetValue("xl/sharedStrings.xml", out var ss))
            foreach (var si in ss.Root!.Elements(M + "si"))
                book.SharedStrings.Add(string.Concat(si.Descendants(M + "t").Select(t => t.Value)));
        // sheet 名 -> 部件路径
        var rels = new Dictionary<string, string>();
        if (book.Parts.TryGetValue("xl/_rels/workbook.xml.rels", out var relDoc))
            foreach (var rel in relDoc.Root!.Elements())
            {
                var id = rel.Attribute("Id")?.Value;
                var target = rel.Attribute("Target")?.Value;
                if (id != null && target != null)
                    rels[id] = target.StartsWith("/") ? target[1..]
                        : target.StartsWith("xl/") ? target : "xl/" + target.TrimStart('.', '/');
            }
        foreach (var sh in wb.Root!.Descendants(M + "sheet"))
        {
            var name = sh.Attribute("name")?.Value ?? "";
            var rid = sh.Attribute(R + "id")?.Value;
            var sid = int.TryParse(sh.Attribute("sheetId")?.Value, out var v) ? v : 0;
            if (rid != null && rels.TryGetValue(rid, out var part))
                book.Sheets.Add((name, part, sid));
        }
        if (book.Sheets.Count == 0) throw new InvalidDataException("工作簿里没有工作表");
        // 打印区域（definedNames，localSheetId 为 sheet 下标）
        foreach (var dn in wb.Root.Descendants(M + "definedName"))
        {
            if (dn.Attribute("name")?.Value == "_xlnm.Print_Area")
                book.PrintArea = dn.Value;
        }
        // styles
        if (book.Parts.TryGetValue("xl/styles.xml", out var st) && st.Root != null)
        {
            var root = st.Root;
            book.Styles.Fonts = root.Element(M + "fonts")?.Elements(M + "font").ToList() ?? new();
            book.Styles.Fills = root.Element(M + "fills")?.Elements(M + "fill").ToList() ?? new();
            book.Styles.Borders = root.Element(M + "borders")?.Elements(M + "border").ToList() ?? new();
            book.Styles.CellXfs = root.Element(M + "cellXfs")?.Elements(M + "xf").ToList() ?? new();
            foreach (var nf in root.Element(M + "numFmts")?.Elements(M + "numFmt") ?? Enumerable.Empty<XElement>())
                if (int.TryParse(nf.Attribute("numFmtId")?.Value, out var id))
                    book.Styles.NumFmts[id] = nf.Attribute("formatCode")?.Value ?? "";
        }
        return book;
    }

    /// <summary>选模板页：第一个有非空单元格的 sheet；返回 (sheet, 提示)。</summary>
    private static ((string Name, string Part, int SheetId) Sheet, string? Note) PickSheet(Book book)
    {
        foreach (var sh in book.Sheets)
        {
            if (!book.Parts.TryGetValue(sh.Part, out var doc)) continue;
            var has = doc.Root!.Descendants(M + "c").Any(c => CellText(book, c).Trim().Length > 0
                || c.Element(M + "f") != null);
            if (!has) continue;
            var others = book.Sheets.Where(s => s.Part != sh.Part).Select(s => s.Name).ToList();
            var note = others.Count > 0
                ? $"工作簿有 {book.Sheets.Count} 个工作表，已取第一个有内容的「{sh.Name}」为模板页，其余（{string.Join("、", others)}）忽略"
                : null;
            return (sh, note);
        }
        return (book.Sheets[0], null);
    }

    private static string CellText(Book book, XElement c)
    {
        var t = c.Attribute("t")?.Value;
        if (t == "inlineStr")
            return string.Concat(c.Descendants(M + "t").Select(x => x.Value));
        var v = c.Element(M + "v")?.Value ?? "";
        if (t == "s" && int.TryParse(v, out var idx) && idx >= 0 && idx < book.SharedStrings.Count)
            return book.SharedStrings[idx];
        return v;
    }

    private static (int Col, int Row) ParseRef(string r)
    {
        var i = 0;
        var col = 0;
        while (i < r.Length && char.IsLetter(r[i])) { col = col * 26 + (char.ToUpperInvariant(r[i]) - 'A' + 1); i++; }
        int.TryParse(r.AsSpan(i), out var row);
        return (col, row);
    }

    private static string ColName(int col)
    {
        var s = "";
        while (col > 0) { var m = (col - 1) % 26; s = (char)('A' + m) + s; col = (col - 1) / 26; }
        return s;
    }

    /// <summary>解析模板：字段清单 + 预览 HTML + 多 sheet 提示。</summary>
    public static Parsed Parse(byte[] xlsx)
    {
        var book = Load(xlsx);
        var (sheet, note) = PickSheet(book);
        var doc = book.Parts[sheet.Part];
        var fields = new List<string>();
        foreach (var c in doc.Root!.Descendants(M + "c"))
            foreach (Match m in Placeholder.Matches(CellText(book, c)))
            {
                var name = m.Groups[1].Value.Trim();
                if (name.Length > 0 && !fields.Contains(name)) fields.Add(name);
            }
        var (html, landscape) = Preview(book, sheet, doc);
        return new Parsed(fields, html, note, sheet.Name, landscape);
    }

    public static List<string> ExtractFields(byte[] xlsx) => Parse(xlsx).Fields;
    public static string PreviewHtml(byte[] xlsx) => Parse(xlsx).PreviewHtml;

    // ---------- 预览 HTML ----------
    private static string Esc(string s) => WebUtility.HtmlEncode(s);
    private static string Pt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FontFamily(string? name) => name switch
    {
        null or "" => "",
        "黑体" or "SimHei" => "&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif",
        "宋体" or "SimSun" => "&quot;SimSun&quot;,&quot;宋体&quot;,serif",
        "仿宋" or "FangSong" or "仿宋_GB2312" => "&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif",
        "楷体" or "KaiTi" or "楷体_GB2312" => "&quot;KaiTi&quot;,&quot;楷体&quot;,&quot;STKaiti&quot;,serif",
        "微软雅黑" or "Microsoft YaHei" => "&quot;Microsoft YaHei&quot;,&quot;微软雅黑&quot;,sans-serif",
        // 方正小标宋简体为商业字体不随系统分发：本机装了按原字体显示，没装回退宋体
        "方正小标宋简体" or "方正小标宋" or "FZXiaoBiaoSong-B05S" =>
            "&quot;方正小标宋简体&quot;,&quot;FZXiaoBiaoSong-B05S&quot;,SimSun,serif",
        _ => $"&quot;{name}&quot;,&quot;SimSun&quot;,&quot;宋体&quot;,serif"
    };

    private static string? ColorOf(XElement? color)
    {
        if (color == null) return null;
        var rgb = color.Attribute("rgb")?.Value;
        if (!string.IsNullOrEmpty(rgb) && rgb.Length >= 6)
            return "#" + rgb[^6..].ToLowerInvariant();
        return null; // theme/indexed 颜色不还原（财务表多为黑字）
    }

    private static string BorderCss(XElement? side)
    {
        var style = side?.Attribute("style")?.Value;
        if (string.IsNullOrEmpty(style) || style == "none") return "none";
        var color = ColorOf(side!.Element(M + "color")) ?? "#000";
        var (w, kind) = style switch
        {
            "thin" or "hair" => ("0.5pt", "solid"),
            "medium" => ("1.5pt", "solid"),
            "thick" => ("2.25pt", "solid"),
            "dashed" or "mediumDashed" => ("0.75pt", "dashed"),
            "dotted" => ("0.75pt", "dotted"),
            "double" => ("1.5pt", "double"),
            _ => ("0.5pt", "solid")
        };
        return $"{w} {kind} {color}";
    }

    /// <summary>单元格样式 -> CSS（字体/底色/边框/对齐）。</summary>
    private static string CellCss(Book book, XElement c)
    {
        var sb = new StringBuilder();
        sb.Append("word-break:break-all;overflow-wrap:anywhere;white-space:normal;");
        var sIdx = int.TryParse(c.Attribute("s")?.Value, out var si) ? si : -1;
        var xf = sIdx >= 0 && sIdx < book.Styles.CellXfs.Count ? book.Styles.CellXfs[sIdx] : null;
        if (xf != null)
        {
            // 字体
            var fontId = int.TryParse(xf.Attribute("fontId")?.Value, out var fi) ? fi : 0;
            if (fontId >= 0 && fontId < book.Styles.Fonts.Count)
            {
                var f = book.Styles.Fonts[fontId];
                var name = f.Element(M + "name")?.Attribute("val")?.Value;
                var fam = FontFamily(name);
                if (fam.Length > 0) sb.Append($"font-family:{fam};");
                var sz = f.Element(M + "sz")?.Attribute("val")?.Value;
                if (double.TryParse(sz, NumberStyles.Any, CultureInfo.InvariantCulture, out var szv))
                    sb.Append($"font-size:{Pt(szv)}pt;");
                if (f.Element(M + "b") != null && f.Element(M + "b")!.Attribute("val")?.Value != "0")
                    sb.Append("font-weight:bold;");
                if (f.Element(M + "i") != null) sb.Append("font-style:italic;");
                if (f.Element(M + "u") != null) sb.Append("text-decoration:underline;");
                var fc = ColorOf(f.Element(M + "color"));
                if (fc != null && fc != "#000000") sb.Append($"color:{fc};");
            }
            // 底色
            var fillId = int.TryParse(xf.Attribute("fillId")?.Value, out var fl) ? fl : 0;
            if (fillId > 1 && fillId < book.Styles.Fills.Count)
            {
                var pf = book.Styles.Fills[fillId].Element(M + "patternFill");
                var bg = ColorOf(pf?.Element(M + "fgColor")) ?? ColorOf(pf?.Element(M + "bgColor"));
                if (bg != null && bg != "#ffffff") sb.Append($"background:{bg};");
            }
            // 边框
            var borderId = int.TryParse(xf.Attribute("borderId")?.Value, out var bi) ? bi : 0;
            if (borderId >= 0 && borderId < book.Styles.Borders.Count)
            {
                var b = book.Styles.Borders[borderId];
                sb.Append($"border-top:{BorderCss(b.Element(M + "top"))};");
                sb.Append($"border-bottom:{BorderCss(b.Element(M + "bottom"))};");
                sb.Append($"border-left:{BorderCss(b.Element(M + "left"))};");
                sb.Append($"border-right:{BorderCss(b.Element(M + "right"))};");
            }
            // 对齐
            var al = xf.Element(M + "alignment");
            var h = al?.Attribute("horizontal")?.Value;
            sb.Append($"text-align:{h switch { "center" => "center", "right" => "right", "justify" => "justify", _ => "left" }};");
            var v = al?.Attribute("vertical")?.Value;
            sb.Append($"vertical-align:{v switch { "center" => "middle", "bottom" => "bottom", _ => "top" }};");
            if (al?.Attribute("wrapText")?.Value is "1" or "true") sb.Append("white-space:pre-wrap;");
        }
        sb.Append("padding:1pt 3pt;");
        return sb.ToString();
    }

    private static int NumFmtId(Book book, XElement c)
    {
        var sIdx = int.TryParse(c.Attribute("s")?.Value, out var si) ? si : -1;
        if (sIdx < 0 || sIdx >= book.Styles.CellXfs.Count) return 0;
        return int.TryParse(book.Styles.CellXfs[sIdx].Attribute("numFmtId")?.Value, out var id) ? id : 0;
    }

    /// <summary>静态数值按数字格式显示（金额千分位/百分比/日期等常见格式）。</summary>
    private static string FormatNumber(Book book, XElement c, double v)
    {
        var id = NumFmtId(book, c);
        var fmt = book.Styles.NumFmts.TryGetValue(id, out var f) ? f : null;
        var isDate = id is >= 14 and <= 22 or >= 27 and <= 36 or 45 or 46 or 47
            || (fmt != null && Regex.IsMatch(fmt, @"[ymdhs]", RegexOptions.IgnoreCase)
                && !fmt.Contains('#') && !fmt.Contains('0'));
        if (isDate && v > 0)
        {
            try { return DateTime.FromOADate(v).ToString("yyyy-MM-dd"); } catch { /* 落到数值 */ }
        }
        if (id is 9 or 10 || (fmt?.Contains('%') ?? false))
            return (v * 100).ToString(id == 10 ? "0.00" : "0", CultureInfo.InvariantCulture) + "%";
        if (fmt != null && fmt.Contains("#,##0"))
        {
            var dec = fmt.Contains(".00") ? 2 : 0;
            var prefix = fmt.Contains('￥') || fmt.Contains('¥') ? "￥" : "";
            return prefix + v.ToString("#,##0" + (dec > 0 ? ".00" : ""), CultureInfo.InvariantCulture);
        }
        return v.ToString("0.########", CultureInfo.InvariantCulture);
    }

    /// <summary>单元格文本 -> HTML：占位符变 span.ff（前端替换填写值），其余转义、换行保留。</summary>
    private static string TextHtml(string text)
    {
        var sb = new StringBuilder();
        var pos = 0;
        foreach (Match m in Placeholder.Matches(text))
        {
            sb.Append(Esc(text[pos..m.Index]).Replace("\n", "<br>"));
            var name = m.Groups[1].Value.Trim();
            sb.Append($"<span class=\"ff\" data-f=\"{Esc(name)}\">{{{{{Esc(name)}}}}}</span>");
            pos = m.Index + m.Length;
        }
        sb.Append(Esc(text[pos..]).Replace("\n", "<br>"));
        return sb.ToString();
    }

    private static (string Html, bool Landscape) Preview(Book book,
        (string Name, string Part, int SheetId) sheet, XDocument doc)
    {
        var root = doc.Root!;
        var sheetData = root.Element(M + "sheetData");
        var cells = new Dictionary<(int, int), XElement>();
        var minCol = int.MaxValue; var maxCol = 0; var minRow = int.MaxValue; var maxRow = 0;
        foreach (var c in root.Descendants(M + "c"))
        {
            var r = c.Attribute("r")?.Value;
            if (r == null) continue;
            var (col, row) = ParseRef(r);
            if (col == 0 || row == 0) continue;
            cells[(col, row)] = c;
            minCol = Math.Min(minCol, col); maxCol = Math.Max(maxCol, col);
            minRow = Math.Min(minRow, row); maxRow = Math.Max(maxRow, row);
        }
        // 合并区域
        var merges = new Dictionary<(int, int), (int ColSpan, int RowSpan)>();
        var covered = new HashSet<(int, int)>();
        foreach (var mc in root.Descendants(M + "mergeCell"))
        {
            var refv = mc.Attribute("ref")?.Value ?? "";
            var parts = refv.Split(':');
            if (parts.Length != 2) continue;
            var (c1, r1) = ParseRef(parts[0]);
            var (c2, r2) = ParseRef(parts[1]);
            merges[(c1, r1)] = (c2 - c1 + 1, r2 - r1 + 1);
            for (var cc = c1; cc <= c2; cc++)
                for (var rr = r1; rr <= r2; rr++)
                    if (cc != c1 || rr != r1) covered.Add((cc, rr));
            minCol = Math.Min(minCol, c1); maxCol = Math.Max(maxCol, c2);
            minRow = Math.Min(minRow, r1); maxRow = Math.Max(maxRow, r2);
        }
        if (maxCol == 0) { minCol = 1; maxCol = 1; minRow = 1; maxRow = 1; }
        // 打印区域优先（裁掉区域外空白边）
        if (book.PrintArea != null)
        {
            var m = Regex.Match(book.PrintArea, @"\$?([A-Z]+)\$?(\d+):\$?([A-Z]+)\$?(\d+)");
            if (m.Success)
            {
                var (pc1, pr1) = ParseRef(m.Groups[1].Value + m.Groups[2].Value);
                var (pc2, pr2) = ParseRef(m.Groups[3].Value + m.Groups[4].Value);
                minCol = pc1; maxCol = pc2; minRow = pr1; maxRow = pr2;
            }
        }
        // 列宽（Excel 宽度单位 -> 比例）；默认宽取 sheetFormatPr
        var defaultW = 8.43;
        var fmtPr = root.Element(M + "sheetFormatPr");
        if (double.TryParse(fmtPr?.Attribute("defaultColWidth")?.Value, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var dw) && dw > 0) defaultW = dw;
        var colW = new Dictionary<int, double>();
        foreach (var col in root.Descendants(M + "col"))
        {
            var min = int.TryParse(col.Attribute("min")?.Value, out var a) ? a : 0;
            var max = int.TryParse(col.Attribute("max")?.Value, out var b) ? b : min;
            var w = double.TryParse(col.Attribute("width")?.Value, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var wv) ? wv : defaultW;
            var hidden = col.Attribute("hidden")?.Value is "1" or "true";
            for (var i = min; i <= max; i++) colW[i] = hidden ? 0 : w;
        }
        double WidthOf(int c) => colW.TryGetValue(c, out var w) ? w : defaultW;
        var totalW = Enumerable.Range(minCol, maxCol - minCol + 1).Sum(WidthOf);
        if (totalW <= 0) totalW = 1;
        // 行高
        var rowH = new Dictionary<int, double>();
        var defaultRowH = 15.0;
        if (double.TryParse(fmtPr?.Attribute("defaultRowHeight")?.Value, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var drh) && drh > 0) defaultRowH = drh;
        foreach (var row in sheetData?.Elements(M + "row") ?? Enumerable.Empty<XElement>())
        {
            var rn = int.TryParse(row.Attribute("r")?.Value, out var rv) ? rv : 0;
            if (rn > 0 && double.TryParse(row.Attribute("ht")?.Value, NumberStyles.Any,
                    CultureInfo.InvariantCulture, out var ht))
                rowH[rn] = ht;
        }
        // 页面设置：方向/纸张/页边距
        var pageSetup = root.Element(M + "pageSetup");
        var landscape = pageSetup?.Attribute("orientation")?.Value == "landscape";
        var margins = root.Element(M + "pageMargins");
        double Margin(string n, double dflt) =>
            double.TryParse(margins?.Attribute(n)?.Value, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var mv) ? mv * 72 : dflt; // 英寸 -> pt
        var padT = Margin("top", 36); var padB = Margin("bottom", 36);
        var padL = Margin("left", 36); var padR = Margin("right", 36);
        var pageW = landscape ? 841.9 : 595.3;
        var pageH = landscape ? 595.3 : 841.9;

        // SUM 公式 -> 区域内占位字段清单（前端随填写实时求和）
        string? SumFields(string formula)
        {
            var m = Regex.Match(formula, @"^SUM\(\s*\$?([A-Z]+)\$?(\d+)\s*:\s*\$?([A-Z]+)\$?(\d+)\s*\)$",
                RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            var (c1, r1) = ParseRef(m.Groups[1].Value + m.Groups[2].Value);
            var (c2, r2) = ParseRef(m.Groups[3].Value + m.Groups[4].Value);
            var names = new List<string>();
            for (var cc = Math.Min(c1, c2); cc <= Math.Max(c1, c2); cc++)
                for (var rr = Math.Min(r1, r2); rr <= Math.Max(r1, r2); rr++)
                    if (cells.TryGetValue((cc, rr), out var cell))
                        foreach (Match pm in Placeholder.Matches(CellText(book, cell)))
                            names.Add(pm.Groups[1].Value.Trim());
            return names.Count > 0 ? string.Join(",", names) : null;
        }

        var sb = new StringBuilder();
        sb.Append($"<div class=\"dpage xpage\" {PreviewMarker} data-orient=\"{(landscape ? "landscape" : "portrait")}\" " +
                  $"data-pw=\"{Pt(pageW)}\" data-ph=\"{Pt(pageH)}\" " +
                  $"style=\"padding:{Pt(padT)}pt {Pt(padR)}pt {Pt(padB)}pt {Pt(padL)}pt;box-sizing:border-box\">");
        sb.Append("<table class=\"dtab xtab\" style=\"border-collapse:collapse;table-layout:fixed;width:100%\">");
        sb.Append("<colgroup>");
        for (var c = minCol; c <= maxCol; c++)
            sb.Append($"<col style=\"width:{Pt(WidthOf(c) / totalW * 100)}%\">");
        sb.Append("</colgroup>");
        for (var r = minRow; r <= maxRow; r++)
        {
            var h = rowH.TryGetValue(r, out var hv) ? hv : defaultRowH;
            sb.Append($"<tr style=\"height:{Pt(h)}pt\">");
            for (var c = minCol; c <= maxCol; c++)
            {
                if (covered.Contains((c, r))) continue;
                cells.TryGetValue((c, r), out var cell);
                var (cs, rs) = merges.TryGetValue((c, r), out var mg) ? mg : (1, 1);
                var span = (cs > 1 ? $" colspan=\"{cs}\"" : "") + (rs > 1 ? $" rowspan=\"{rs}\"" : "");
                var css = cell != null ? CellCss(book, cell) : "padding:1pt 3pt;";
                string inner;
                if (cell == null) inner = "&nbsp;";
                else
                {
                    var formula = cell.Element(M + "f")?.Value;
                    var text = CellText(book, cell);
                    var sumFields = formula != null ? SumFields(formula) : null;
                    if (sumFields != null)
                        inner = $"<span class=\"ffsum\" data-fields=\"{Esc(sumFields)}\">0.00</span>";
                    else if (Placeholder.IsMatch(text))
                        inner = TextHtml(text);
                    else if (formula != null)
                        inner = Esc(double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var fv)
                            ? FormatNumber(book, cell, fv) : text).Replace("\n", "<br>");
                    else if (cell.Attribute("t")?.Value is null or "n"
                             && double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var nv)
                             && text.Trim().Length > 0)
                        inner = Esc(FormatNumber(book, cell, nv));
                    else
                        inner = text.Trim().Length == 0 ? "&nbsp;" : TextHtml(text);
                }
                sb.Append($"<td{span} style=\"{css}\">{inner}</td>");
            }
            sb.Append("</tr>");
        }
        sb.Append("</table></div>");
        return (sb.ToString(), landscape);
    }

    // ---------- Excel 转在线设计结构 ----------
    /// <summary>
    /// 把 xlsx 模板页转成在线设计区块结构（整表一个 table 区块，标题行也在表内）：
    /// 合并/列宽比例/行高、单元格文字与占位符字段、字体字号加粗斜体对齐底色边框尽量带入；
    /// SUM 公式格转 sumFields（设计预览随填写实时求和）；横向表 orientation=landscape。
    /// 字段配置（含计算字段）由调用方沿用原模板，本方法只产版式结构。
    /// </summary>
    public static string ToDesignJson(byte[] xlsx)
    {
        var book = Load(xlsx);
        var (sheet, _) = PickSheet(book);
        var root = book.Parts[sheet.Part].Root!;
        var sheetData = root.Element(M + "sheetData");
        var cells = new Dictionary<(int, int), XElement>();
        var minCol = int.MaxValue; var maxCol = 0; var minRow = int.MaxValue; var maxRow = 0;
        foreach (var c in root.Descendants(M + "c"))
        {
            var r = c.Attribute("r")?.Value;
            if (r == null) continue;
            var (col, row) = ParseRef(r);
            if (col == 0 || row == 0) continue;
            cells[(col, row)] = c;
            minCol = Math.Min(minCol, col); maxCol = Math.Max(maxCol, col);
            minRow = Math.Min(minRow, row); maxRow = Math.Max(maxRow, row);
        }
        var merges = new Dictionary<(int, int), (int ColSpan, int RowSpan)>();
        var covered = new HashSet<(int, int)>();
        foreach (var mc in root.Descendants(M + "mergeCell"))
        {
            var parts = (mc.Attribute("ref")?.Value ?? "").Split(':');
            if (parts.Length != 2) continue;
            var (c1, r1) = ParseRef(parts[0]);
            var (c2, r2) = ParseRef(parts[1]);
            merges[(c1, r1)] = (c2 - c1 + 1, r2 - r1 + 1);
            for (var cc = c1; cc <= c2; cc++)
                for (var rr = r1; rr <= r2; rr++)
                    if (cc != c1 || rr != r1) covered.Add((cc, rr));
            minCol = Math.Min(minCol, c1); maxCol = Math.Max(maxCol, c2);
            minRow = Math.Min(minRow, r1); maxRow = Math.Max(maxRow, r2);
        }
        if (maxCol == 0) { minCol = 1; maxCol = 1; minRow = 1; maxRow = 1; }
        if (book.PrintArea != null)
        {
            var m = Regex.Match(book.PrintArea, @"\$?([A-Z]+)\$?(\d+):\$?([A-Z]+)\$?(\d+)");
            if (m.Success)
            {
                var (pc1, pr1) = ParseRef(m.Groups[1].Value + m.Groups[2].Value);
                var (pc2, pr2) = ParseRef(m.Groups[3].Value + m.Groups[4].Value);
                minCol = pc1; maxCol = pc2; minRow = pr1; maxRow = pr2;
            }
        }
        var defaultW = 8.43;
        var fmtPr = root.Element(M + "sheetFormatPr");
        if (double.TryParse(fmtPr?.Attribute("defaultColWidth")?.Value, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var dw) && dw > 0) defaultW = dw;
        var colW = new Dictionary<int, double>();
        foreach (var col in root.Descendants(M + "col"))
        {
            var min = int.TryParse(col.Attribute("min")?.Value, out var a) ? a : 0;
            var max = int.TryParse(col.Attribute("max")?.Value, out var b) ? b : min;
            var w = double.TryParse(col.Attribute("width")?.Value, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var wv) ? wv : defaultW;
            var hidden = col.Attribute("hidden")?.Value is "1" or "true";
            for (var i = min; i <= max; i++) colW[i] = hidden ? 0 : w;
        }
        double WidthOf(int c) => colW.TryGetValue(c, out var w) ? w : defaultW;
        var totalW = Enumerable.Range(minCol, maxCol - minCol + 1).Sum(WidthOf);
        if (totalW <= 0) totalW = 1;
        var colWidths = Enumerable.Range(minCol, maxCol - minCol + 1)
            .Select(c => Math.Round(Math.Max(WidthOf(c), 0.5) / totalW * 100, 2)).ToList();
        var rowH = new Dictionary<int, double>();
        var defaultRowH = 15.0;
        if (double.TryParse(fmtPr?.Attribute("defaultRowHeight")?.Value, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var drh) && drh > 0) defaultRowH = drh;
        foreach (var row in sheetData?.Elements(M + "row") ?? Enumerable.Empty<XElement>())
        {
            var rn = int.TryParse(row.Attribute("r")?.Value, out var rv) ? rv : 0;
            if (rn > 0 && double.TryParse(row.Attribute("ht")?.Value, NumberStyles.Any,
                    CultureInfo.InvariantCulture, out var ht))
                rowH[rn] = ht;
        }
        var landscape = root.Element(M + "pageSetup")?.Attribute("orientation")?.Value == "landscape";

        List<string>? SumFields(string formula)
        {
            var m = Regex.Match(formula, @"^SUM\(\s*\$?([A-Z]+)\$?(\d+)\s*:\s*\$?([A-Z]+)\$?(\d+)\s*\)$",
                RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            var (c1, r1) = ParseRef(m.Groups[1].Value + m.Groups[2].Value);
            var (c2, r2) = ParseRef(m.Groups[3].Value + m.Groups[4].Value);
            var names = new List<string>();
            for (var cc = Math.Min(c1, c2); cc <= Math.Max(c1, c2); cc++)
                for (var rr = Math.Min(r1, r2); rr <= Math.Max(r1, r2); rr++)
                    if (cells.TryGetValue((cc, rr), out var cell))
                        foreach (Match pm in Placeholder.Matches(CellText(book, cell)))
                            names.Add(pm.Groups[1].Value.Trim());
            return names.Count > 0 ? names : null;
        }

        var rowsOut = new List<object>();
        for (var r = minRow; r <= maxRow; r++)
        {
            var cellsOut = new List<object>();
            for (var c = minCol; c <= maxCol; c++)
            {
                if (covered.Contains((c, r)))
                {
                    cellsOut.Add(new Dictionary<string, object?>
                    { ["kind"] = "blank", ["text"] = "", ["colspan"] = 1, ["rowspan"] = 1, ["hidden"] = true });
                    continue;
                }
                var (cs, rs) = merges.TryGetValue((c, r), out var mg) ? mg : (1, 1);
                cells.TryGetValue((c, r), out var cell);
                var d = new Dictionary<string, object?>
                {
                    ["kind"] = "blank", ["text"] = "", ["colspan"] = cs, ["rowspan"] = rs,
                    ["hidden"] = false, ["align"] = "left", ["valign"] = "top",
                    ["bold"] = false, ["italic"] = false, ["font"] = "", ["fontSize"] = 0, ["bg"] = "",
                    // 无样式的空格四边无边框，避免设计渲染给原表没有的格子加网格线
                    ["borders"] = new Dictionary<string, object?>
                    { ["top"] = "none", ["right"] = "none", ["bottom"] = "none", ["left"] = "none" }
                };
                if (cell != null)
                {
                    ApplyCellStyle(book, cell, d);
                    var formula = cell.Element(M + "f")?.Value;
                    var text = CellText(book, cell);
                    var sumFields = formula != null ? SumFields(formula) : null;
                    var fields = Placeholder.Matches(text).Select(m => m.Groups[1].Value.Trim()).ToList();
                    if (sumFields != null)
                    {
                        d["kind"] = "label";
                        d["sumFields"] = sumFields;
                    }
                    else if (fields.Count > 0)
                    {
                        d["kind"] = "field";
                        d["field"] = fields[0];
                        d["text"] = fields.Count == 1 && Placeholder.Replace(text, "").Trim().Length == 0 ? "" : text;
                    }
                    else if (formula != null)
                    {
                        d["kind"] = "label";
                        d["text"] = double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var fv)
                            ? FormatNumber(book, cell, fv) : text;
                    }
                    else if (cell.Attribute("t")?.Value is null or "n"
                             && double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var nv)
                             && text.Trim().Length > 0)
                    {
                        d["kind"] = "label";
                        d["text"] = FormatNumber(book, cell, nv);
                    }
                    else if (text.Length > 0)
                    {
                        d["kind"] = "label";
                        d["text"] = text;
                    }
                }
                cellsOut.Add(d);
            }
            var hPt = rowH.TryGetValue(r, out var hv) ? hv : defaultRowH;
            rowsOut.Add(new Dictionary<string, object?>
            { ["height"] = Math.Round(hPt * 4.0 / 3.0), ["cells"] = cellsOut }); // pt -> px
        }
        var design = new Dictionary<string, object?>
        {
            ["version"] = 2, ["fontSize"] = 14,
            ["orientation"] = landscape ? "landscape" : "portrait",
            ["blocks"] = new List<object>
            {
                new Dictionary<string, object?>
                {
                    ["type"] = "table", ["colWidths"] = colWidths,
                    ["cellPadding"] = 2, ["cellPaddingX"] = 4, ["rows"] = rowsOut
                }
            }
        };
        return System.Text.Json.JsonSerializer.Serialize(design);
    }

    /// <summary>把单元格样式（字体/底色/边框/对齐）写进设计单元格字典；字号 pt 转 px。</summary>
    private static void ApplyCellStyle(Book book, XElement c, Dictionary<string, object?> d)
    {
        var sIdx = int.TryParse(c.Attribute("s")?.Value, out var si) ? si : -1;
        var xf = sIdx >= 0 && sIdx < book.Styles.CellXfs.Count ? book.Styles.CellXfs[sIdx] : null;
        if (xf == null) return;
        var fontId = int.TryParse(xf.Attribute("fontId")?.Value, out var fi) ? fi : 0;
        if (fontId >= 0 && fontId < book.Styles.Fonts.Count)
        {
            var f = book.Styles.Fonts[fontId];
            // 字体名归一到设计器下拉的中文名（方正小标宋简体原样保留）
            d["font"] = (f.Element(M + "name")?.Attribute("val")?.Value ?? "") switch
            {
                "SimSun" or "NSimSun" or "新宋体" => "宋体",
                "SimHei" => "黑体",
                "FangSong" or "仿宋_GB2312" => "仿宋",
                "KaiTi" or "楷体_GB2312" => "楷体",
                "Microsoft YaHei" => "微软雅黑",
                var other => other
            };
            var sz = f.Element(M + "sz")?.Attribute("val")?.Value;
            if (double.TryParse(sz, NumberStyles.Any, CultureInfo.InvariantCulture, out var szv) && szv > 0)
                d["fontSize"] = Math.Round(szv * 4.0 / 3.0, 1);
            d["bold"] = f.Element(M + "b") != null && f.Element(M + "b")!.Attribute("val")?.Value != "0";
            d["italic"] = f.Element(M + "i") != null;
        }
        var fillId = int.TryParse(xf.Attribute("fillId")?.Value, out var fl) ? fl : 0;
        if (fillId > 1 && fillId < book.Styles.Fills.Count)
        {
            var pf = book.Styles.Fills[fillId].Element(M + "patternFill");
            var bg = ColorOf(pf?.Element(M + "fgColor")) ?? ColorOf(pf?.Element(M + "bgColor"));
            if (bg != null && bg != "#ffffff") d["bg"] = bg;
        }
        var borderId = int.TryParse(xf.Attribute("borderId")?.Value, out var bi) ? bi : 0;
        if (borderId >= 0 && borderId < book.Styles.Borders.Count)
        {
            var b = book.Styles.Borders[borderId];
            d["borders"] = new Dictionary<string, object?>
            {
                ["top"] = BorderCss(b.Element(M + "top")),
                ["right"] = BorderCss(b.Element(M + "right")),
                ["bottom"] = BorderCss(b.Element(M + "bottom")),
                ["left"] = BorderCss(b.Element(M + "left"))
            };
        }
        var al = xf.Element(M + "alignment");
        d["align"] = al?.Attribute("horizontal")?.Value switch
        { "center" => "center", "right" => "right", _ => "left" };
        d["valign"] = al?.Attribute("vertical")?.Value switch
        { "center" => "center", "bottom" => "bottom", _ => "top" };
    }

    // ---------- 填充导出 ----------
    /// <summary>
    /// 把占位符替换为填写值，返回新 xlsx 字节。只动模板页占位符单元格：
    /// 整格占位且字段为 number/calc 求和 -> 写数值；date -> 写日期序列值并套 yyyy-mm-dd 格式；
    /// 其余写文本。公式/样式/打印设置/其他 sheet 原样保留。
    /// </summary>
    public static byte[] Fill(byte[] xlsx, IReadOnlyDictionary<string, string> values,
        IReadOnlyDictionary<string, string>? fieldTypes = null)
    {
        var book = Load(xlsx);
        var (sheet, _) = PickSheet(book);
        // 日期整格占位需要 yyyy-mm-dd 格式：预先登记要克隆的 xf（原下标 -> 新下标），
        // 写 styles.xml 时同步追加 numFmt 与 xf 克隆，保证下标对得上。
        var dateXfMap = new Dictionary<int, int>();
        if (fieldTypes != null && book.Parts.TryGetValue(sheet.Part, out var sheetDoc))
        {
            foreach (var c in sheetDoc.Root!.Descendants(M + "c"))
            {
                if (c.Element(M + "f") != null) continue;
                var text = CellText(book, c);
                var m = Placeholder.Match(text);
                if (!m.Success || m.Value.Trim() != text.Trim()) continue;
                var name = m.Groups[1].Value.Trim();
                if (!fieldTypes.TryGetValue(name, out var ft) || ft != "date") continue;
                if (!values.TryGetValue(name, out var v) || !DateTime.TryParse(v, out _)) continue;
                var sIdx = int.TryParse(c.Attribute("s")?.Value, out var si) ? si : 0;
                if (!dateXfMap.ContainsKey(sIdx))
                    dateXfMap[sIdx] = book.Styles.CellXfs.Count + dateXfMap.Count;
            }
        }
        using var input = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        using var ms = new MemoryStream();
        using (var output = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                var newEntry = output.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                using var src = entry.Open();
                using var dst = newEntry.Open();
                if (entry.FullName == sheet.Part)
                {
                    var doc = XDocument.Load(src);
                    FillSheet(book, doc, values, fieldTypes, dateXfMap);
                    doc.Save(dst);
                }
                else if (entry.FullName == "xl/styles.xml" && dateXfMap.Count > 0)
                {
                    var doc = XDocument.Load(src);
                    EnsureDateStyle(doc, book, dateXfMap);
                    doc.Save(dst);
                }
                else src.CopyTo(dst);
            }
        }
        return ms.ToArray();
    }

    /// <summary>确保 styles 里有 yyyy-mm-dd 自定义格式与对应 xf（返回其下标，FillSheet 用同一逻辑定位）。</summary>
    private const int DateNumFmtId = 300;
    private static void EnsureDateStyle(XDocument stylesDoc, Book book, Dictionary<int, int> dateXfMap)
    {
        var root = stylesDoc.Root!;
        var numFmts = root.Element(M + "numFmts");
        if (numFmts == null)
        {
            numFmts = new XElement(M + "numFmts", new XAttribute("count", 0));
            root.AddFirst(numFmts);
        }
        if (!numFmts.Elements(M + "numFmt").Any(x => x.Attribute("numFmtId")?.Value == DateNumFmtId.ToString()))
        {
            numFmts.Add(new XElement(M + "numFmt",
                new XAttribute("numFmtId", DateNumFmtId), new XAttribute("formatCode", "yyyy-mm-dd")));
            numFmts.SetAttributeValue("count", numFmts.Elements(M + "numFmt").Count());
        }
        var cellXfs = root.Element(M + "cellXfs");
        if (cellXfs == null) return;
        foreach (var (origIdx, _) in dateXfMap.OrderBy(kv => kv.Value))
        {
            var orig = origIdx >= 0 && origIdx < book.Styles.CellXfs.Count
                ? new XElement(book.Styles.CellXfs[origIdx]) : new XElement(M + "xf");
            orig.SetAttributeValue("numFmtId", DateNumFmtId);
            orig.SetAttributeValue("applyNumberFormat", "1");
            cellXfs.Add(orig);
        }
        cellXfs.SetAttributeValue("count", cellXfs.Elements(M + "xf").Count());
    }

    private static void FillSheet(Book book, XDocument doc,
        IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string>? fieldTypes,
        Dictionary<int, int> dateXfMap)
    {
        foreach (var c in doc.Root!.Descendants(M + "c").ToList())
        {
            if (c.Element(M + "f") != null) continue; // 公式单元格不动（小计等由 Excel 计算）
            var text = CellText(book, c);
            if (!Placeholder.IsMatch(text)) continue;
            var exact = Placeholder.Match(text);
            var isExact = exact.Success && exact.Value.Trim() == text.Trim();
            var name = isExact ? exact.Groups[1].Value.Trim() : null;
            var type = name != null && fieldTypes != null && fieldTypes.TryGetValue(name, out var ft) ? ft : "text";
            var value = name != null ? values.GetValueOrDefault(name, "") : "";
            // 清掉旧值节点
            c.Element(M + "v")?.Remove();
            c.Element(M + "is")?.Remove();
            if (isExact && (type == "number" || type == "calc")
                && double.TryParse(value.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var num))
            {
                c.SetAttributeValue("t", null);
                c.Add(new XElement(M + "v", num.ToString(CultureInfo.InvariantCulture)));
            }
            else if (isExact && type == "date" && DateTime.TryParse(value, out var dt))
            {
                c.SetAttributeValue("t", null);
                c.Add(new XElement(M + "v", dt.ToOADate().ToString(CultureInfo.InvariantCulture)));
                var sIdx = int.TryParse(c.Attribute("s")?.Value, out var si) ? si : 0;
                if (dateXfMap.TryGetValue(sIdx, out var ds)) c.SetAttributeValue("s", ds);
            }
            else
            {
                var replaced = Placeholder.Replace(text,
                    m => values.GetValueOrDefault(m.Groups[1].Value.Trim(), ""));
                c.SetAttributeValue("t", "inlineStr");
                c.Add(new XElement(M + "is",
                    new XElement(M + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), replaced)));
            }
        }
    }

}
