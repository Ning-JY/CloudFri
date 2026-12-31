using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CloudFri.Api.Services;

/// <summary>
/// Word（.docx）流程模板处理：占位符 {{字段名}} 提取、预览 HTML 生成、填充导出。
/// 直接操作 zip 内的 document.xml（及页眉页脚）：占位符可能被 Word 拆到多个 run，
/// 一律先按段落合并文本再匹配；填充时把整段新文本写回第一个 run、清空其余 run，保留原格式。
/// </summary>
public static class DocxTemplate
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly Regex Placeholder = new(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);

    private static bool IsContentPart(string name) =>
        name == "word/document.xml" ||
        (name.StartsWith("word/header") && name.EndsWith(".xml")) ||
        (name.StartsWith("word/footer") && name.EndsWith(".xml"));

    private static string ParaText(XElement p) =>
        string.Concat(p.Descendants(W + "t").Select(t => t.Value));

    /// <summary>提取全部占位字段名（去重、按出现顺序）。</summary>
    public static List<string> ExtractFields(byte[] docx)
    {
        var fields = new List<string>();
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        foreach (var entry in zip.Entries.Where(e => IsContentPart(e.FullName)).OrderBy(e => e.FullName != "word/document.xml"))
        {
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            foreach (var p in doc.Descendants(W + "p"))
                foreach (Match m in Placeholder.Matches(ParaText(p)))
                {
                    var name = m.Groups[1].Value.Trim();
                    if (name.Length > 0 && !fields.Contains(name)) fields.Add(name);
                }
        }
        return fields;
    }

    /// <summary>把占位符替换为填写值，返回新 docx 字节。未填字段替换为空串。</summary>
    public static byte[] Fill(byte[] docx, IReadOnlyDictionary<string, string> values)
    {
        using var input = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        using var ms = new MemoryStream();
        using (var output = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                var newEntry = output.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                using var src = entry.Open();
                using var dst = newEntry.Open();
                if (!IsContentPart(entry.FullName)) { src.CopyTo(dst); continue; }
                var doc = XDocument.Load(src);
                foreach (var p in doc.Descendants(W + "p"))
                {
                    var text = ParaText(p);
                    if (!Placeholder.IsMatch(text)) continue;
                    var replaced = Placeholder.Replace(text, m =>
                        values.TryGetValue(m.Groups[1].Value.Trim(), out var v) ? v : "");
                    var runs = p.Descendants(W + "t").ToList();
                    if (runs.Count == 0) continue;
                    // 多行值用换行符，Word 里以 w:br 呈现：拆段写入第一个 run
                    var first = runs[0];
                    var parent = first.Parent!;
                    var lines = replaced.Split('\n');
                    first.Value = lines[0];
                    var anchor = first;
                    foreach (var line in lines.Skip(1))
                    {
                        var br = new XElement(W + "br");
                        var t = new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), line);
                        anchor.AddAfterSelf(br, t);
                        anchor = t;
                    }
                    foreach (var t in runs.Skip(1)) t.Value = "";
                    _ = parent;
                }
                doc.Save(dst);
            }
        }
        return ms.ToArray();
    }

    /// <summary>
    /// 把 docx 正文解析成近似正式版式的 HTML（段落 + 表格，含合并单元格、列宽、对齐、字号加粗），
    /// 占位符输出为 &lt;span class="ff" data-f="字段名"&gt;，前端实时替换为填写值。所见即所得为近似版式，
    /// 精确版式以下载的填充 docx 为准。
    /// </summary>
    public static string PreviewHtml(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("不是有效的 docx 文件");
        using var s = entry.Open();
        var doc = XDocument.Load(s);
        var body = doc.Root?.Element(W + "body") ?? throw new InvalidDataException("不是有效的 docx 文件");
        var sb = new StringBuilder();
        foreach (var el in body.Elements())
        {
            if (el.Name == W + "p") sb.Append(ParaHtml(el));
            else if (el.Name == W + "tbl") sb.Append(TableHtml(el));
        }
        return sb.ToString();
    }

    private static string Esc(string s) => WebUtility.HtmlEncode(s);

    private static string TextWithPlaceholders(string text)
    {
        var sb = new StringBuilder();
        var last = 0;
        foreach (Match m in Placeholder.Matches(text))
        {
            sb.Append(Esc(text[last..m.Index]));
            var name = m.Groups[1].Value.Trim();
            sb.Append($"<span class=\"ff\" data-f=\"{Esc(name)}\">{{{{{Esc(name)}}}}}</span>");
            last = m.Index + m.Length;
        }
        sb.Append(Esc(text[last..]));
        return sb.ToString();
    }

    /// <summary>run 级字体样式：rFonts（eastAsia 优先，其次 ascii/hAnsi）、字号、加粗、斜体、下划线、颜色。
    /// 旧版只取首个 run 字号/加粗且完全没读字体，导致备注黑体等原格式在预览/打印全丢。</summary>
    private static string RunStyle(XElement? rPr)
    {
        if (rPr == null) return "";
        var styles = new List<string>();
        var fonts = rPr.Element(W + "rFonts");
        var font = fonts?.Attribute(W + "eastAsia")?.Value
                   ?? fonts?.Attribute(W + "ascii")?.Value
                   ?? fonts?.Attribute(W + "hAnsi")?.Value;
        if (!string.IsNullOrWhiteSpace(font))
            styles.Add($"font-family:{FontCss(font)}");
        var sz = rPr.Element(W + "sz")?.Attribute(W + "val")?.Value;
        if (int.TryParse(sz, out var halfPt) && halfPt > 0)
            styles.Add($"font-size:{halfPt / 2.0:0.#}pt");
        var b = rPr.Element(W + "b");
        if (b != null && b.Attribute(W + "val")?.Value is not ("0" or "false" or "off"))
            styles.Add("font-weight:700");
        var i = rPr.Element(W + "i");
        if (i != null && i.Attribute(W + "val")?.Value is not ("0" or "false" or "off"))
            styles.Add("font-style:italic");
        var u = rPr.Element(W + "u")?.Attribute(W + "val")?.Value;
        if (!string.IsNullOrEmpty(u) && u != "none")
            styles.Add("text-decoration:underline");
        var color = rPr.Element(W + "color")?.Attribute(W + "val")?.Value;
        if (!string.IsNullOrEmpty(color) && color != "auto" && color.Length == 6)
            styles.Add($"color:#{color}");
        return string.Join(";", styles);
    }

    private static string FontCss(string font) => font switch
    {
        "黑体" or "SimHei" => "&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif",
        "宋体" or "SimSun" => "&quot;SimSun&quot;,&quot;宋体&quot;,serif",
        "仿宋" or "FangSong" => "&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif",
        "楷体" or "KaiTi" => "&quot;KaiTi&quot;,&quot;楷体&quot;,&quot;STKaiti&quot;,serif",
        "微软雅黑" or "Microsoft YaHei" => "&quot;Microsoft YaHei&quot;,&quot;微软雅黑&quot;,sans-serif",
        _ => $"&quot;{Esc(font)}&quot;,sans-serif"
    };

    private static string ParaHtml(XElement p, bool inCell = false)
    {
        var jc = p.Element(W + "pPr")?.Element(W + "jc")?.Attribute(W + "val")?.Value;
        var align = jc switch { "center" => "center", "right" => "right", "both" => "justify", _ => null };
        var style = align != null ? $" style=\"text-align:{align}\"" : "";
        // 逐 run 输出带各自字体样式的 span；占位符可能跨 run，先合并文本定位占位符区间，
        // 区间内文字归到起始 run 的样式，区间外按原 run 切分，保证每段字体不丢。
        var runs = p.Elements(W + "r")
            .Select(r => (Text: string.Concat(r.Descendants(W + "t").Select(t => t.Value)),
                          Style: RunStyle(r.Element(W + "rPr"))))
            .Where(r => r.Text.Length > 0).ToList();
        if (runs.Count == 0)
            return inCell ? $"<div{style}>&nbsp;</div>" : $"<p{style}>&nbsp;</p>";
        var full = string.Concat(runs.Select(r => r.Text));
        var placeholders = Placeholder.Matches(full)
            .Select(m => (Start: m.Index, End: m.Index + m.Length, Name: m.Groups[1].Value.Trim())).ToList();
        var sb = new StringBuilder();
        var pos = 0;
        foreach (var run in runs)
        {
            var runStart = pos;
            var runEnd = pos + run.Text.Length;
            pos = runEnd;
            var cur = runStart;
            while (cur < runEnd)
            {
                var ph = placeholders.FirstOrDefault(x => cur >= x.Start && cur < x.End);
                if (ph.Name != null)
                {
                    if (cur == ph.Start)
                    {
                        var st = run.Style.Length > 0 ? $" style=\"{run.Style}\"" : "";
                        sb.Append($"<span class=\"ff\" data-f=\"{Esc(ph.Name)}\"{st}>{{{{{Esc(ph.Name)}}}}}</span>");
                    }
                    cur = Math.Min(ph.End, runEnd);
                }
                else
                {
                    var nextPh = placeholders.Where(x => x.Start > cur).Select(x => x.Start).DefaultIfEmpty(runEnd).Min();
                    var segEnd = Math.Min(nextPh, runEnd);
                    var seg = full[cur..segEnd];
                    if (seg.Length > 0)
                        sb.Append(run.Style.Length > 0
                            ? $"<span style=\"{run.Style}\">{Esc(seg)}</span>"
                            : Esc(seg));
                    cur = segEnd;
                }
            }
        }
        var content = sb.Length == 0 ? "&nbsp;" : sb.ToString();
        return inCell ? $"<div{style}>{content}</div>" : $"<p{style}>{content}</p>";
    }

    private static string TableHtml(XElement tbl)
    {
        // 列宽：tblGrid 的 gridCol（twips，1440=1英寸）换算百分比
        var grid = tbl.Element(W + "tblGrid")?.Elements(W + "gridCol")
            .Select(g => int.TryParse(g.Attribute(W + "w")?.Value, out var w) ? w : 0).ToList() ?? new List<int>();
        var total = grid.Sum();
        var sb = new StringBuilder("<table class=\"dtab\">");
        if (total > 0)
        {
            sb.Append("<colgroup>");
            foreach (var w in grid) sb.Append($"<col style=\"width:{w * 100.0 / total:0.#}%\">");
            sb.Append("</colgroup>");
        }
        // 纵向合并：记录每列剩余 rowspan，vMerge continue 的单元格跳过
        var rows = tbl.Elements(W + "tr").ToList();
        var spanLeft = new Dictionary<int, int>();
        for (var ri = 0; ri < rows.Count; ri++)
        {
            sb.Append("<tr>");
            var col = 0;
            foreach (var tc in rows[ri].Elements(W + "tc"))
            {
                var tcPr = tc.Element(W + "tcPr");
                var gridSpan = int.TryParse(tcPr?.Element(W + "gridSpan")?.Attribute(W + "val")?.Value, out var gs) ? gs : 1;
                var vMerge = tcPr?.Element(W + "vMerge");
                var isContinue = vMerge != null && vMerge.Attribute(W + "val")?.Value != "restart";
                if (isContinue) { col += gridSpan; continue; }
                var rowspan = 1;
                if (vMerge != null) // restart：向下数 continue 行
                {
                    for (var rj = ri + 1; rj < rows.Count; rj++)
                    {
                        var cells = rows[rj].Elements(W + "tc").ToList();
                        var c2 = 0; var found = false;
                        foreach (var tc2 in cells)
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
                }
                var attrs = "";
                if (gridSpan > 1) attrs += $" colspan=\"{gridSpan}\"";
                if (rowspan > 1) attrs += $" rowspan=\"{rowspan}\"";
                sb.Append($"<td{attrs}>");
                foreach (var el in tc.Elements())
                {
                    if (el.Name == W + "p") sb.Append(ParaHtml(el, inCell: true));
                    else if (el.Name == W + "tbl") sb.Append(TableHtml(el));
                }
                sb.Append("</td>");
                col += gridSpan;
            }
            sb.Append("</tr>");
        }
        sb.Append("</table>");
        return sb.ToString();
    }
}
