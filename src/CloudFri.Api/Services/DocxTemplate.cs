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

    private static string ParaHtml(XElement p, bool inCell = false)
    {
        var text = ParaText(p);
        var jc = p.Element(W + "pPr")?.Element(W + "jc")?.Attribute(W + "val")?.Value;
        var align = jc switch { "center" => "center", "right" => "right", "both" => "justify", _ => null };
        // 取首个带格式 run 的字号/加粗作整段近似
        var rPr = p.Elements(W + "r").Select(r => r.Element(W + "rPr")).FirstOrDefault(x => x != null);
        var sz = rPr?.Element(W + "sz")?.Attribute(W + "val")?.Value;
        var bold = rPr?.Element(W + "b") != null;
        var styles = new List<string>();
        if (align != null) styles.Add($"text-align:{align}");
        if (int.TryParse(sz, out var halfPt) && halfPt > 0) styles.Add($"font-size:{halfPt / 2.0:0.#}pt");
        if (bold) styles.Add("font-weight:700");
        var style = styles.Count > 0 ? $" style=\"{string.Join(";", styles)}\"" : "";
        var content = text.Length == 0 ? "&nbsp;" : TextWithPlaceholders(text);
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
