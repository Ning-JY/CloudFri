using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CloudFri.Api.Services;

/// <summary>
/// Word（.docx）流程模板处理：占位符 {{字段名}} 提取、预览 HTML 生成、填充导出。
/// 直接操作 zip 内的 document.xml（及页眉页脚）：占位符可能被 Word 拆到多个 run，
/// 一律先按段落合并文本再匹配；填充时只替换占位符区间、其余 run 原样保留，格式不丢。
///
/// 预览解析（v4）系统性还原 Word 版式，避免复杂模板上传后格式丢失：
/// 样式继承链（docDefaults → 默认样式 → 段落/字符/表格样式 basedOn 链 → 直接格式）、
/// 行高 trHeight、段落间距/行距/缩进/边框底纹、单元格垂直对齐/边距/底纹/边框（含表格级继承与
/// insideH/insideV）、列宽、页面 sectPr 纸张与页边距、run 级字体字号加粗斜体下划线颜色上下标等。
/// 典型根因：签名区多行高度靠 trHeight atLeast（单元格只有一个空段），旧版没读 trHeight 就塌成一行。
/// </summary>
public static class DocxTemplate
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly Regex Placeholder = new(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);

    /// <summary>预览 HTML 版本标记：存量旧预览缺此标记时按原文件自动重生成。</summary>
    public const string PreviewMarker = "data-pv=\"4\"";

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

    /// <summary>
    /// 把占位符替换为填写值，返回新 docx 字节。未填字段替换为空串。
    /// 只动占位符区间：值写入占位符起始 run（沿用其字体），区间外文字与格式原样保留；
    /// 旧版把整段文本塞回第一个 run，同段混排（粗标签+占位符）会把标签格式一起改掉。
    /// </summary>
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
                foreach (var p in doc.Descendants(W + "p")) FillPara(p, values);
                doc.Save(dst);
            }
        }
        return ms.ToArray();
    }

    private static void FillPara(XElement p, IReadOnlyDictionary<string, string> values)
    {
        var ts = p.Descendants(W + "t").ToList();
        if (ts.Count == 0) return;
        var full = string.Concat(ts.Select(t => t.Value));
        var matches = Placeholder.Matches(full);
        if (matches.Count == 0) return;
        // 每个 w:t 在合并文本中的区间
        var spans = new List<(XElement T, int Start, int End)>();
        var pos = 0;
        foreach (var t in ts) { spans.Add((t, pos, pos + t.Value.Length)); pos += t.Value.Length; }
        // 从后往前替换，避免区间偏移
        for (var mi = matches.Count - 1; mi >= 0; mi--)
        {
            var m = matches[mi];
            var value = values.TryGetValue(m.Groups[1].Value.Trim(), out var v) ? v ?? "" : "";
            var startT = spans.First(s => m.Index >= s.Start && m.Index < s.End || (m.Index == s.Start && s.Start == s.End)).T;
            foreach (var s in spans)
            {
                if (s.End <= m.Index || s.Start >= m.Index + m.Length) continue;
                var localStart = Math.Max(0, m.Index - s.Start);
                var localEnd = Math.Min(s.T.Value.Length, m.Index + m.Length - s.Start);
                var before = s.T.Value[..localStart];
                var after = s.T.Value[localEnd..];
                if (ReferenceEquals(s.T, startT))
                {
                    // 值多行用 w:br 呈现；后半段文字另起 w:t 保持在原 run 内
                    var lines = value.Replace("\r\n", "\n").Split('\n');
                    s.T.Value = before + lines[0];
                    s.T.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                    var anchor = s.T;
                    foreach (var line in lines.Skip(1))
                    {
                        var br = new XElement(W + "br");
                        var t = new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), line);
                        anchor.AddAfterSelf(br, t);
                        anchor = t;
                    }
                    if (after.Length > 0)
                        anchor.AddAfterSelf(new XElement(W + "t",
                            new XAttribute(XNamespace.Xml + "space", "preserve"), after));
                }
                else
                {
                    s.T.Value = before + after;
                    if (s.T.Value.Length > 0)
                        s.T.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                }
            }
        }
    }

    // ================= 预览 HTML =================

    /// <summary>
    /// 把 docx 正文解析成还原版式的 HTML：外层 div.dpage 带页面边距（sectPr），
    /// 段落/表格逐项带内联样式，占位符输出为 &lt;span class="ff" data-f="字段名"&gt; 供前端实时替换。
    /// </summary>
    public static string PreviewHtml(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("不是有效的 docx 文件");
        XDocument doc;
        using (var s = entry.Open()) doc = XDocument.Load(s);
        var body = doc.Root?.Element(W + "body") ?? throw new InvalidDataException("不是有效的 docx 文件");
        var ctx = new StyleCtx(zip);

        // 页面：最后一个 sectPr（body 直属或段落 pPr 内）
        var sectPr = body.Elements(W + "sectPr").LastOrDefault()
                     ?? body.Descendants(W + "sectPr").LastOrDefault();
        var pgSz = sectPr?.Element(W + "pgSz");
        var pageW = AttrInt(pgSz, "w") ?? 11906;
        var pageH = AttrInt(pgSz, "h") ?? 16838;
        var mar = sectPr?.Element(W + "pgMar");
        var mTop = AttrInt(mar, "top") ?? 1440;
        var mRight = AttrInt(mar, "right") ?? 1440;
        var mBottom = AttrInt(mar, "bottom") ?? 1440;
        var mLeft = (AttrInt(mar, "left") ?? 1440) + (AttrInt(mar, "gutter") ?? 0);
        var contentW = Math.Max(1000, pageW - mLeft - mRight);

        var sb = new StringBuilder();
        sb.Append($"<div class=\"dpage\" {PreviewMarker} data-pw=\"{Pt(pageW)}\" data-ph=\"{Pt(pageH)}\" " +
                  $"style=\"padding:{Pt(mTop)}pt {Pt(mRight)}pt {Pt(mBottom)}pt {Pt(mLeft)}pt;box-sizing:border-box\">");
        var elements = body.Elements().ToList();
        for (var i = 0; i < elements.Count; i++)
        {
            var el = elements[i];
            if (el.Name == W + "p") sb.Append(ParaHtml(el, ctx, null, inCell: false));
            else if (el.Name == W + "tbl")
            {
                // 浮动定位表（tblpPr）：Word/WPS 里表格被 tblpY 下移，表后的段落先排在
                // 表格上方空隙里（如出差表「申请时间」在文档顺序里在表后、视觉在表上）。
                // 按 tblpY 估算能塞进空隙的后续段落，移到表前渲染，还原视觉顺序。
                var tblpPr = el.Element(W + "tblPr")?.Element(W + "tblpPr");
                var tblpY = AttrInt(tblpPr, "tblpY");
                var vertAnchor = tblpPr?.Attribute(W + "vertAnchor")?.Value;
                if (tblpY is > 0 && vertAnchor is "text" or "margin" or null)
                {
                    var gapPt = tblpY.Value / 20.0;
                    var usedPt = 0.0;
                    var j = i + 1;
                    while (j < elements.Count && elements[j].Name == W + "p"
                           && elements[j].Element(W + "pPr")?.Element(W + "sectPr") == null)
                    {
                        var h = ParaHeightPt(elements[j], ctx, contentW);
                        if (usedPt + h > gapPt + 2) break; // 2pt 容差
                        sb.Append(ParaHtml(elements[j], ctx, null, inCell: false));
                        usedPt += h;
                        j++;
                    }
                    sb.Append(TableHtml(el, ctx, contentW, mLeft, pageW));
                    i = j - 1;
                }
                else sb.Append(TableHtml(el, ctx, contentW, mLeft, pageW));
            }
        }
        sb.Append("</div>");
        return sb.ToString();
    }

    private static string Esc(string s) => WebUtility.HtmlEncode(s);
    private static int? AttrInt(XElement? el, string name) =>
        el != null && int.TryParse(el.Attribute(W + name)?.Value, out var v) ? v : null;
    /// <summary>twips → pt 数值字符串（20 twips = 1pt）。</summary>
    private static string Pt(double twips) =>
        (twips / 20.0).ToString("0.##", CultureInfo.InvariantCulture);
    private static bool OnOff(XElement? el) =>
        el != null && el.Attribute(W + "val")?.Value is not ("0" or "false" or "off");

    // ---------- 样式继承 ----------
    private sealed class StyleCtx
    {
        public XElement? DocDefPPr, DocDefRPr;
        public string? DefaultParaStyle, DefaultTableStyle;
        public readonly Dictionary<string, XElement> Styles = new();
        public string? ThemeMajorEa, ThemeMinorEa, ThemeMajorLatin, ThemeMinorLatin;

        public StyleCtx(ZipArchive zip)
        {
            var stEntry = zip.GetEntry("word/styles.xml");
            if (stEntry != null)
            {
                using var s = stEntry.Open();
                var root = XDocument.Load(s).Root;
                var dd = root?.Element(W + "docDefaults");
                DocDefRPr = dd?.Element(W + "rPrDefault")?.Element(W + "rPr");
                DocDefPPr = dd?.Element(W + "pPrDefault")?.Element(W + "pPr");
                foreach (var st in root?.Elements(W + "style") ?? Enumerable.Empty<XElement>())
                {
                    var id = st.Attribute(W + "styleId")?.Value;
                    if (id == null) continue;
                    Styles[id] = st;
                    if (st.Attribute(W + "default")?.Value is "1" or "true" or "on")
                    {
                        if (st.Attribute(W + "type")?.Value == "paragraph") DefaultParaStyle = id;
                        if (st.Attribute(W + "type")?.Value == "table") DefaultTableStyle = id;
                    }
                }
            }
            var thEntry = zip.Entries.FirstOrDefault(e =>
                e.FullName.StartsWith("word/theme/") && e.FullName.EndsWith(".xml"));
            if (thEntry != null)
            {
                try
                {
                    using var s = thEntry.Open();
                    var scheme = XDocument.Load(s).Descendants(A + "fontScheme").FirstOrDefault();
                    ThemeMajorLatin = scheme?.Element(A + "majorFont")?.Element(A + "latin")?.Attribute("typeface")?.Value;
                    ThemeMinorLatin = scheme?.Element(A + "minorFont")?.Element(A + "latin")?.Attribute("typeface")?.Value;
                    ThemeMajorEa = scheme?.Element(A + "majorFont")?.Elements(A + "font")
                        .FirstOrDefault(f => f.Attribute("script")?.Value is "Hans" or "Hant")?.Attribute("typeface")?.Value;
                    ThemeMinorEa = scheme?.Element(A + "minorFont")?.Elements(A + "font")
                        .FirstOrDefault(f => f.Attribute("script")?.Value is "Hans" or "Hant")?.Attribute("typeface")?.Value;
                }
                catch { /* 主题解析失败不影响预览 */ }
            }
        }

        /// <summary>样式链：basedOn 祖先在前、自身在后。</summary>
        public List<XElement> Chain(string? styleId)
        {
            var list = new List<XElement>();
            var seen = new HashSet<string>();
            var cur = styleId;
            while (cur != null && seen.Add(cur) && Styles.TryGetValue(cur, out var st))
            {
                list.Add(st);
                cur = st.Element(W + "basedOn")?.Attribute(W + "val")?.Value;
            }
            list.Reverse();
            return list;
        }
    }

    /// <summary>合并属性元素：overlay 子元素覆盖同名，rFonts/spacing/ind 等按属性合并。</summary>
    private static XElement? MergePr(params XElement?[] parts)
    {
        XElement? result = null;
        foreach (var part in parts)
        {
            if (part == null) continue;
            result ??= new XElement(part.Name);
            foreach (var child in part.Elements())
            {
                var existing = result.Element(child.Name);
                if (existing == null) { result.Add(new XElement(child)); continue; }
                if (child.HasElements || child.Name == W + "rFonts" || child.Name == W + "spacing"
                    || child.Name == W + "ind" || child.Name == W + "tcMar" || child.Name == W + "tblCellMar"
                    || child.Name == W + "tcBorders" || child.Name == W + "tblBorders" || child.Name == W + "pBdr")
                {
                    foreach (var attr in child.Attributes()) existing.SetAttributeValue(attr.Name, attr.Value);
                    foreach (var sub in child.Elements())
                    {
                        var exSub = existing.Element(sub.Name);
                        if (exSub == null) existing.Add(new XElement(sub));
                        else
                        {
                            foreach (var attr in sub.Attributes()) exSub.SetAttributeValue(attr.Name, attr.Value);
                            foreach (var sub2 in sub.Elements())
                            {
                                var ex2 = exSub.Element(sub2.Name);
                                if (ex2 == null) exSub.Add(new XElement(sub2));
                                else foreach (var attr in sub2.Attributes()) ex2.SetAttributeValue(attr.Name, attr.Value);
                            }
                        }
                    }
                }
                else existing.ReplaceWith(new XElement(child));
            }
        }
        return result;
    }

    private static XElement? EffectivePPr(XElement p, StyleCtx ctx, string? tableStyleId)
    {
        var parts = new List<XElement?> { ctx.DocDefPPr };
        if (tableStyleId != null)
            parts.AddRange(ctx.Chain(tableStyleId).Select(s => s.Element(W + "pPr")));
        parts.AddRange(ctx.Chain(ctx.DefaultParaStyle).Select(s => s.Element(W + "pPr")));
        var pStyle = p.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val")?.Value;
        if (pStyle != null && pStyle != ctx.DefaultParaStyle)
            parts.AddRange(ctx.Chain(pStyle).Select(s => s.Element(W + "pPr")));
        parts.Add(p.Element(W + "pPr"));
        return MergePr(parts.ToArray());
    }

    private static XElement? EffectiveRPr(XElement p, XElement? run, StyleCtx ctx, string? tableStyleId)
    {
        var parts = new List<XElement?> { ctx.DocDefRPr };
        if (tableStyleId != null)
            parts.AddRange(ctx.Chain(tableStyleId).Select(s => s.Element(W + "rPr")));
        parts.AddRange(ctx.Chain(ctx.DefaultParaStyle).Select(s => s.Element(W + "rPr")));
        var pStyle = p.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val")?.Value;
        if (pStyle != null && pStyle != ctx.DefaultParaStyle)
            parts.AddRange(ctx.Chain(pStyle).Select(s => s.Element(W + "rPr")));
        var rStyle = run?.Element(W + "rPr")?.Element(W + "rStyle")?.Attribute(W + "val")?.Value;
        if (rStyle != null)
            parts.AddRange(ctx.Chain(rStyle).Select(s => s.Element(W + "rPr")));
        parts.Add(run?.Element(W + "rPr"));
        return MergePr(parts.ToArray());
    }

    // ---------- run 样式 ----------
    private static string FontCss(string font) => font switch
    {
        "黑体" or "SimHei" => "&quot;SimHei&quot;,&quot;黑体&quot;,&quot;Microsoft YaHei&quot;,sans-serif",
        "宋体" or "SimSun" or "NSimSun" or "新宋体" => "&quot;SimSun&quot;,&quot;宋体&quot;,serif",
        "仿宋" or "FangSong" or "仿宋_GB2312" => "&quot;FangSong&quot;,&quot;仿宋&quot;,&quot;STFangsong&quot;,serif",
        "楷体" or "KaiTi" or "楷体_GB2312" => "&quot;KaiTi&quot;,&quot;楷体&quot;,&quot;STKaiti&quot;,serif",
        "微软雅黑" or "Microsoft YaHei" => "&quot;Microsoft YaHei&quot;,&quot;微软雅黑&quot;,sans-serif",
        "等线" or "DengXian" => "&quot;DengXian&quot;,&quot;等线&quot;,&quot;Microsoft YaHei&quot;,sans-serif",
        "华文仿宋" or "STFangsong" => "&quot;STFangsong&quot;,&quot;华文仿宋&quot;,&quot;FangSong&quot;,serif",
        "华文楷体" or "STKaiti" => "&quot;STKaiti&quot;,&quot;华文楷体&quot;,&quot;KaiTi&quot;,serif",
        // 方正小标宋简体为商业字体不随系统分发：本机装了按原字体显示，没装回退宋体
        "方正小标宋简体" or "方正小标宋" or "FZXiaoBiaoSong-B05S" =>
            "&quot;方正小标宋简体&quot;,&quot;FZXiaoBiaoSong-B05S&quot;,SimSun,serif",
        _ => $"&quot;{Esc(font)}&quot;,sans-serif"
    };

    private static string? RunFont(XElement? rPr, StyleCtx ctx)
    {
        var fonts = rPr?.Element(W + "rFonts");
        if (fonts == null) return null;
        var font = fonts.Attribute(W + "eastAsia")?.Value
                   ?? fonts.Attribute(W + "ascii")?.Value
                   ?? fonts.Attribute(W + "hAnsi")?.Value
                   ?? fonts.Attribute(W + "cs")?.Value;
        if (!string.IsNullOrWhiteSpace(font)) return font;
        var theme = fonts.Attribute(W + "eastAsiaTheme")?.Value
                    ?? fonts.Attribute(W + "asciiTheme")?.Value
                    ?? fonts.Attribute(W + "hAnsiTheme")?.Value;
        return theme switch
        {
            "majorEastAsia" => ctx.ThemeMajorEa ?? ctx.ThemeMajorLatin,
            "minorEastAsia" => ctx.ThemeMinorEa ?? ctx.ThemeMinorLatin,
            "majorHAnsi" or "majorAscii" or "majorBidi" => ctx.ThemeMajorLatin,
            "minorHAnsi" or "minorAscii" or "minorBidi" => ctx.ThemeMinorLatin,
            _ => null
        };
    }

    private static double? RunSizePt(XElement? rPr)
    {
        var sz = AttrInt(rPr?.Element(W + "sz"), "val");
        return sz is > 0 ? sz.Value / 2.0 : null;
    }

    private static string RunStyle(XElement? rPr, StyleCtx ctx)
    {
        if (rPr == null) return "";
        var styles = new List<string>();
        var font = RunFont(rPr, ctx);
        if (!string.IsNullOrWhiteSpace(font)) styles.Add($"font-family:{FontCss(font)}");
        if (RunSizePt(rPr) is { } size)
            styles.Add($"font-size:{size.ToString("0.#", CultureInfo.InvariantCulture)}pt");
        if (OnOff(rPr.Element(W + "b"))) styles.Add("font-weight:700");
        if (OnOff(rPr.Element(W + "i"))) styles.Add("font-style:italic");
        var deco = new List<string>();
        var u = rPr.Element(W + "u")?.Attribute(W + "val")?.Value;
        if (!string.IsNullOrEmpty(u) && u != "none") deco.Add("underline");
        if (OnOff(rPr.Element(W + "strike")) || OnOff(rPr.Element(W + "dstrike"))) deco.Add("line-through");
        if (deco.Count > 0) styles.Add($"text-decoration:{string.Join(" ", deco)}");
        var color = rPr.Element(W + "color")?.Attribute(W + "val")?.Value;
        if (!string.IsNullOrEmpty(color) && color != "auto" && color.Length == 6)
            styles.Add($"color:#{color}");
        var highlight = rPr.Element(W + "highlight")?.Attribute(W + "val")?.Value;
        var hlColor = highlight switch
        {
            "yellow" => "#ffff00", "green" => "#00ff00", "cyan" => "#00ffff", "magenta" => "#ff00ff",
            "blue" => "#0000ff", "red" => "#ff0000", "darkBlue" => "#000080", "darkCyan" => "#008080",
            "darkGray" => "#808080", "darkGreen" => "#008000", "darkMagenta" => "#800080",
            "darkRed" => "#800000", "darkYellow" => "#808000", "lightGray" => "#c0c0c0", "black" => "#000000",
            _ => null
        };
        var shdFill = rPr.Element(W + "shd")?.Attribute(W + "fill")?.Value;
        if (hlColor != null) styles.Add($"background-color:{hlColor}");
        else if (!string.IsNullOrEmpty(shdFill) && shdFill != "auto" && shdFill.Length == 6)
            styles.Add($"background-color:#{shdFill}");
        var vert = rPr.Element(W + "vertAlign")?.Attribute(W + "val")?.Value;
        if (vert == "superscript") styles.Add("vertical-align:super;font-size:smaller");
        else if (vert == "subscript") styles.Add("vertical-align:sub;font-size:smaller");
        var spacing = AttrInt(rPr.Element(W + "spacing"), "val");
        if (spacing is not null and not 0)
            styles.Add($"letter-spacing:{Pt(spacing.Value)}pt");
        var position = AttrInt(rPr.Element(W + "position"), "val");
        if (position is not null and not 0)
            styles.Add($"position:relative;top:{Pt(-position.Value)}pt");
        if (OnOff(rPr.Element(W + "caps"))) styles.Add("text-transform:uppercase");
        if (OnOff(rPr.Element(W + "smallCaps"))) styles.Add("font-variant:small-caps");
        return string.Join(";", styles);
    }

    // ---------- 边框 / 底纹 ----------
    private static string BorderCss(XElement? border)
    {
        if (border == null) return "none";
        var val = border.Attribute(W + "val")?.Value;
        if (string.IsNullOrEmpty(val) || val is "none" or "nil" or "hidden") return "none";
        var style = val switch
        {
            "single" or "thick" => "solid",
            "double" => "double",
            "dotted" or "dotDash" or "dotDotDash" => "dotted",
            "dashed" or "dashSmallGap" or "dashLargeGap" => "dashed",
            _ => "solid"
        };
        var sz = AttrInt(border, "sz") ?? 4; // 1/8 pt
        var widthPt = Math.Max(0.5, sz / 8.0);
        var color = border.Attribute(W + "color")?.Value;
        var colorCss = !string.IsNullOrEmpty(color) && color != "auto" && color.Length == 6 ? $"#{color}" : "#000";
        return $"{widthPt.ToString("0.##", CultureInfo.InvariantCulture)}pt {style} {colorCss}";
    }

    private static string? ShdCss(XElement? shd)
    {
        var fill = shd?.Attribute(W + "fill")?.Value;
        return !string.IsNullOrEmpty(fill) && fill != "auto" && fill.Length == 6 ? $"#{fill}" : null;
    }

    // ---------- 段落 ----------
    private static string ParaStyleCss(XElement? pPr)
    {
        var styles = new List<string>();
        var jc = pPr?.Element(W + "jc")?.Attribute(W + "val")?.Value;
        var align = jc switch
        {
            "center" => "center", "right" or "end" => "right",
            "both" or "distribute" => "justify", _ => "left"
        };
        styles.Add($"text-align:{align}");
        var spacing = pPr?.Element(W + "spacing");
        var before = AttrInt(spacing, "before");
        var after = AttrInt(spacing, "after");
        var beforeLines = AttrInt(spacing, "beforeLines");
        var afterLines = AttrInt(spacing, "afterLines");
        styles.Add(before != null ? $"margin-top:{Pt(before.Value)}pt"
            : beforeLines != null ? $"margin-top:{(beforeLines.Value / 100.0).ToString("0.##", CultureInfo.InvariantCulture)}em"
            : "margin-top:0");
        styles.Add(after != null ? $"margin-bottom:{Pt(after.Value)}pt"
            : afterLines != null ? $"margin-bottom:{(afterLines.Value / 100.0).ToString("0.##", CultureInfo.InvariantCulture)}em"
            : "margin-bottom:0");
        var line = AttrInt(spacing, "line");
        var lineRule = spacing?.Attribute(W + "lineRule")?.Value;
        if (line is > 0)
        {
            styles.Add(lineRule is "exact" or "atLeast"
                ? $"line-height:{Pt(line.Value)}pt"
                : $"line-height:{(line.Value / 240.0).ToString("0.###", CultureInfo.InvariantCulture)}");
        }
        else styles.Add("line-height:1.2");
        var ind = pPr?.Element(W + "ind");
        if (ind != null)
        {
            var left = AttrInt(ind, "left") ?? AttrInt(ind, "start");
            var right = AttrInt(ind, "right") ?? AttrInt(ind, "end");
            var leftChars = AttrInt(ind, "leftChars") ?? AttrInt(ind, "startChars");
            var rightChars = AttrInt(ind, "rightChars") ?? AttrInt(ind, "endChars");
            if (left != null) styles.Add($"padding-left:{Pt(left.Value)}pt");
            else if (leftChars != null) styles.Add($"padding-left:{(leftChars.Value / 100.0).ToString("0.##", CultureInfo.InvariantCulture)}em");
            if (right != null) styles.Add($"padding-right:{Pt(right.Value)}pt");
            else if (rightChars != null) styles.Add($"padding-right:{(rightChars.Value / 100.0).ToString("0.##", CultureInfo.InvariantCulture)}em");
            var firstLine = AttrInt(ind, "firstLine");
            var hanging = AttrInt(ind, "hanging");
            var firstChars = AttrInt(ind, "firstLineChars");
            var hangingChars = AttrInt(ind, "hangingChars");
            if (firstLine != null) styles.Add($"text-indent:{Pt(firstLine.Value)}pt");
            else if (hanging != null) styles.Add($"text-indent:-{Pt(hanging.Value)}pt");
            else if (firstChars != null) styles.Add($"text-indent:{(firstChars.Value / 100.0).ToString("0.##", CultureInfo.InvariantCulture)}em");
            else if (hangingChars != null) styles.Add($"text-indent:-{(hangingChars.Value / 100.0).ToString("0.##", CultureInfo.InvariantCulture)}em");
        }
        var shd = ShdCss(pPr?.Element(W + "shd"));
        if (shd != null) styles.Add($"background-color:{shd}");
        var pBdr = pPr?.Element(W + "pBdr");
        if (pBdr != null)
            foreach (var side in new[] { "top", "left", "bottom", "right" })
            {
                var b = pBdr.Element(W + side) ?? (side == "left" ? pBdr.Element(W + "start")
                    : side == "right" ? pBdr.Element(W + "end") : null);
                if (b != null) styles.Add($"border-{side}:{BorderCss(b)}");
            }
        if (OnOff(pPr?.Element(W + "bidi"))) styles.Add("direction:rtl");
        return string.Join(";", styles);
    }

    /// <summary>run 的可见文本：w:t + 换行 w:br/w:cr + 制表 w:tab。</summary>
    private static string RunText(XElement r)
    {
        var sb = new StringBuilder();
        foreach (var n in r.Descendants())
        {
            if (n.Name == W + "t") sb.Append(n.Value);
            else if (n.Name == W + "br" || n.Name == W + "cr") sb.Append('\n');
            else if (n.Name == W + "tab") sb.Append('\t');
        }
        return sb.ToString();
    }

    private static string ParaHtml(XElement p, StyleCtx ctx, string? tableStyleId, bool inCell)
    {
        var pPr = EffectivePPr(p, ctx, tableStyleId);
        var style = ParaStyleCss(pPr);
        // 逐 run 输出带各自字体样式的 span；占位符可能跨 run，先合并文本定位占位符区间，
        // 区间内文字归到起始 run 的样式，区间外按原 run 切分，保证每段字体不丢。
        var runs = p.Descendants(W + "r")
            .Where(r => r.Ancestors(W + "p").FirstOrDefault() == p)
            .Select(r =>
            {
                var rPr = EffectiveRPr(p, r, ctx, tableStyleId);
                return (Text: OnOff(rPr?.Element(W + "vanish")) ? "" : RunText(r),
                        Style: RunStyle(rPr, ctx), Size: RunSizePt(rPr));
            })
            .Where(r => r.Text.Length > 0).ToList();
        var tag = inCell ? "div" : "p";
        if (runs.Count == 0)
        {
            // 空段按段落标记字号占行（签名区空段、段间空行高度不塌）
            var markRPr = MergePr(EffectiveRPr(p, null, ctx, tableStyleId),
                p.Element(W + "pPr")?.Element(W + "rPr"));
            var markStyle = RunStyle(markRPr, ctx);
            var st = markStyle.Length > 0 ? $"{style};{markStyle}" : style;
            return $"<{tag} style=\"{st}\">&nbsp;</{tag}>";
        }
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
                    {
                        var html = Esc(seg).Replace("\n", "<br>").Replace("\t", "&emsp;");
                        sb.Append(run.Style.Length > 0 ? $"<span style=\"{run.Style}\">{html}</span>" : html);
                    }
                    cur = segEnd;
                }
            }
        }
        var content = sb.Length == 0 ? "&nbsp;" : sb.ToString();
        return $"<{tag} style=\"{style}\">{content}</{tag}>";
    }


    /// <summary>估算段落高度（pt）：字号×行距×折行数+段前段后距，供浮动表空隙判断。</summary>
    private static double ParaHeightPt(XElement p, StyleCtx ctx, int contentW)
    {
        var pPr = EffectivePPr(p, ctx, null);
        var sizes = p.Descendants(W + "r")
            .Select(r => RunSizePt(EffectiveRPr(p, r, ctx, null)) ?? 0).ToList();
        var markSize = RunSizePt(MergePr(EffectiveRPr(p, null, ctx, null),
            p.Element(W + "pPr")?.Element(W + "rPr"))) ?? 0;
        var fontPt = Math.Max(sizes.DefaultIfEmpty(0).Max(), markSize);
        if (fontPt <= 0) fontPt = 10.5;
        var spacing = pPr?.Element(W + "spacing");
        var line = AttrInt(spacing, "line");
        var lineRule = spacing?.Attribute(W + "lineRule")?.Value;
        var linePt = line is > 0
            ? lineRule is "exact" or "atLeast" ? line.Value / 20.0 : fontPt * line.Value / 240.0
            : fontPt * 1.2;
        var text = ParaText(p);
        var textPt = text.Sum(c => c < 128 ? fontPt * 0.55 : fontPt);
        var lines = Math.Max(1, (int)Math.Ceiling(textPt / Math.Max(50, contentW / 20.0)));
        var before = (AttrInt(spacing, "before") ?? 0) / 20.0;
        var after = (AttrInt(spacing, "after") ?? 0) / 20.0;
        return lines * linePt + before + after;
    }

    // ---------- 表格 ----------
    private static string TableHtml(XElement tbl, StyleCtx ctx, int contentW, int mLeft = 1440, int pageW = 11906)
    {
        var tblStyleId = tbl.Element(W + "tblPr")?.Element(W + "tblStyle")?.Attribute(W + "val")?.Value
                         ?? ctx.DefaultTableStyle;
        var tblPr = MergePr(
            ctx.Chain(tblStyleId).Select(s => s.Element(W + "tblPr")).ToArray()
                .Concat(new[] { tbl.Element(W + "tblPr") }).ToArray());
        var tblBorders = tblPr?.Element(W + "tblBorders");
        // 表格默认单元格边距：tblCellMar，未设时 Word 默认上下 0、左右 108 twips
        var cellMar = tblPr?.Element(W + "tblCellMar");
        int MarVal(XElement? mar, string side, int def)
        {
            var el = mar?.Element(W + side)
                     ?? (side == "left" ? mar?.Element(W + "start")
                         : side == "right" ? mar?.Element(W + "end") : null);
            if (el == null) return def;
            var w = AttrInt(el, "w");
            if (w == null) return def;
            return el.Attribute(W + "type")?.Value == "pct" ? (int)(w.Value / 50.0 / 100 * contentW) : w.Value;
        }

        var grid = tbl.Element(W + "tblGrid")?.Elements(W + "gridCol")
            .Select(g => AttrInt(g, "w") ?? 0).ToList() ?? new List<int>();
        var rows = tbl.Elements(W + "tr").ToList();
        if (grid.Count == 0 && rows.Count > 0)
            grid = rows[0].Elements(W + "tc")
                .Select(tc => AttrInt(tc.Element(W + "tcPr")?.Element(W + "tcW"), "w") ?? 0).ToList();
        var gridTotal = grid.Sum();

        var tblStyles = new List<string> { "border-collapse:collapse", "table-layout:fixed" };
        var tblW = tblPr?.Element(W + "tblW");
        var tblWVal = AttrInt(tblW, "w");
        var tblWType = tblW?.Attribute(W + "type")?.Value;
        if (tblWType == "pct" && tblWVal is > 0)
            tblStyles.Add($"width:{(tblWVal.Value / 50.0).ToString("0.##", CultureInfo.InvariantCulture)}%");
        // 浮动表 tblpPr 横向定位：tblpX 按锚点换算成相对正文区左缘的偏移（可为负，溢入页边距）。
        var tblpPr = tblPr?.Element(W + "tblpPr");
        var tblpX = AttrInt(tblpPr, "tblpX");
        var horzAnchor = tblpPr?.Attribute(W + "horzAnchor")?.Value;
        int? floatLeft = tblpX == null ? null
            : horzAnchor == "page" ? tblpX.Value - mLeft : tblpX.Value;
        if (tblWType == "pct" && tblWVal is > 0) { /* 上面已加 */ }
        else if (tblWType == "dxa" && tblWVal is > 0)
        {
            // 表宽超过正文区时按原宽溢入页边距（上限到纸边），列宽与字号比例不被压缩；
            // 旧版封顶 100% 把列压窄、文字被裁。
            var avail = pageW - mLeft - (floatLeft ?? 0);
            var wTwips = Math.Min(tblWVal.Value, Math.Max(contentW, avail));
            tblStyles.Add($"width:{(wTwips * 100.0 / contentW).ToString("0.##", CultureInfo.InvariantCulture)}%");
        }
        else if (tblWType != "pct") tblStyles.Add("width:100%");
        var tblJc = tblPr?.Element(W + "jc")?.Attribute(W + "val")?.Value;
        var tblInd = AttrInt(tblPr?.Element(W + "tblInd"), "w");
        if (floatLeft != null)
            tblStyles.Add($"margin-left:{(floatLeft.Value * 100.0 / contentW).ToString("0.##", CultureInfo.InvariantCulture)}%");
        else if (tblJc == "center") tblStyles.Add("margin-left:auto;margin-right:auto");
        else if (tblJc is "right" or "end") tblStyles.Add("margin-left:auto");
        else if (tblInd is > 0) tblStyles.Add($"margin-left:{Pt(tblInd.Value)}pt");
        var tblShd = ShdCss(tblPr?.Element(W + "shd"));
        if (tblShd != null) tblStyles.Add($"background-color:{tblShd}");

        var sb = new StringBuilder();
        sb.Append($"<table class=\"dtab\" style=\"{string.Join(";", tblStyles)}\">");
        if (gridTotal > 0)
        {
            sb.Append("<colgroup>");
            foreach (var w in grid)
                sb.Append($"<col style=\"width:{(w * 100.0 / gridTotal).ToString("0.##", CultureInfo.InvariantCulture)}%\">");
            sb.Append("</colgroup>");
        }
        var colCount = Math.Max(grid.Count, 1);
        for (var ri = 0; ri < rows.Count; ri++)
        {
            var trPr = rows[ri].Element(W + "trPr");
            var trHeight = trPr?.Element(W + "trHeight");
            var hVal = AttrInt(trHeight, "val");
            var hRule = trHeight?.Attribute(W + "hRule")?.Value;
            // trHeight：atLeast/exact 都是行高下限（CSS tr height 即最小高度），auto 不设。
            // 签名区多行高度全靠它，旧版没读导致空签名行塌成一行。
            var rowH = hVal is > 0 && hRule != "auto" ? Pt(hVal.Value) : null;
            sb.Append(rowH != null ? $"<tr style=\"height:{rowH}pt\">" : "<tr>");
            var col = 0;
            foreach (var tc in rows[ri].Elements(W + "tc"))
            {
                var tcPr = MergePr(
                    ctx.Chain(tblStyleId).Select(s => s.Element(W + "tcPr")).ToArray()
                        .Concat(new[] { tc.Element(W + "tcPr") }).ToArray());
                var gridSpan = AttrInt(tcPr?.Element(W + "gridSpan"), "val") ?? 1;
                var vMerge = tcPr?.Element(W + "vMerge");
                var isContinue = vMerge != null && vMerge.Attribute(W + "val")?.Value != "restart";
                if (isContinue) { col += gridSpan; continue; }
                var rowspan = 1;
                if (vMerge != null) // restart：向下数 continue 行
                {
                    for (var rj = ri + 1; rj < rows.Count; rj++)
                    {
                        var c2 = 0; var found = false;
                        foreach (var tc2 in rows[rj].Elements(W + "tc"))
                        {
                            var gs2 = AttrInt(tc2.Element(W + "tcPr")?.Element(W + "gridSpan"), "val") ?? 1;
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

                var cellStyles = new List<string>();
                // 边框：单元格 tcBorders 优先，缺边继承表格 tblBorders（外边 top/left/bottom/right，内边 insideH/insideV）
                var tcBorders = tcPr?.Element(W + "tcBorders");
                XElement? BorderFor(string side, string tblSide) =>
                    tcBorders?.Element(W + side)
                    ?? (side == "left" ? tcBorders?.Element(W + "start")
                        : side == "right" ? tcBorders?.Element(W + "end") : null)
                    ?? tblBorders?.Element(W + tblSide)
                    ?? (tblSide == "left" ? tblBorders?.Element(W + "start")
                        : tblSide == "right" ? tblBorders?.Element(W + "end") : null);
                cellStyles.Add($"border-top:{BorderCss(BorderFor("top", ri == 0 ? "top" : "insideH"))}");
                cellStyles.Add($"border-bottom:{BorderCss(BorderFor("bottom", ri == rows.Count - 1 ? "bottom" : "insideH"))}");
                cellStyles.Add($"border-left:{BorderCss(BorderFor("left", col == 0 ? "left" : "insideV"))}");
                cellStyles.Add($"border-right:{BorderCss(BorderFor("right", col + gridSpan >= colCount ? "right" : "insideV"))}");
                // 单元格边距：tcMar 覆盖表格 tblCellMar
                var tcMar = tcPr?.Element(W + "tcMar");
                var padT = MarVal(tcMar, "top", MarVal(cellMar, "top", 0));
                var padB = MarVal(tcMar, "bottom", MarVal(cellMar, "bottom", 0));
                var padL = MarVal(tcMar, "left", MarVal(cellMar, "left", 108));
                var padR = MarVal(tcMar, "right", MarVal(cellMar, "right", 108));
                cellStyles.Add($"padding:{Pt(padT)}pt {Pt(padR)}pt {Pt(padB)}pt {Pt(padL)}pt");
                var vAlign = tcPr?.Element(W + "vAlign")?.Attribute(W + "val")?.Value;
                cellStyles.Add($"vertical-align:{vAlign switch { "center" => "middle", "bottom" => "bottom", _ => "top" }}");
                var cellShd = ShdCss(tcPr?.Element(W + "shd"));
                if (cellShd != null) cellStyles.Add($"background-color:{cellShd}");
                if (rowH != null && rowspan == 1) cellStyles.Add($"height:{rowH}pt");
                var textDir = tcPr?.Element(W + "textDirection")?.Attribute(W + "val")?.Value;
                if (textDir is "tbRl" or "tbRlV") cellStyles.Add("writing-mode:vertical-rl");
                // tcPr/noWrap 在 WPS/Word 固定布局下仍会换行（出差表每格都带），
                // 预览若照搬 white-space:nowrap 会把长标签/填写值截断，故忽略并强制换行。
                cellStyles.Add("white-space:normal;word-break:break-all;overflow-wrap:anywhere;overflow:visible");
                if (gridTotal == 0)
                {
                    var tcW = tcPr?.Element(W + "tcW");
                    var tcWVal = AttrInt(tcW, "w");
                    if (tcW?.Attribute(W + "type")?.Value == "pct" && tcWVal is > 0)
                        cellStyles.Add($"width:{(tcWVal.Value / 50.0).ToString("0.##", CultureInfo.InvariantCulture)}%");
                    else if (tcWVal is > 0)
                        cellStyles.Add($"width:{Pt(tcWVal.Value)}pt");
                }

                var attrs = "";
                if (gridSpan > 1) attrs += $" colspan=\"{gridSpan}\"";
                if (rowspan > 1) attrs += $" rowspan=\"{rowspan}\"";
                sb.Append($"<td{attrs} style=\"{string.Join(";", cellStyles)}\">");
                var hasContent = false;
                foreach (var el in tc.Elements())
                {
                    if (el.Name == W + "p") { sb.Append(ParaHtml(el, ctx, tblStyleId, inCell: true)); hasContent = true; }
                    else if (el.Name == W + "tbl") { sb.Append(TableHtml(el, ctx, contentW, mLeft, pageW)); hasContent = true; }
                }
                if (!hasContent) sb.Append("&nbsp;");
                sb.Append("</td>");
                col += gridSpan;
            }
            sb.Append("</tr>");
        }
        sb.Append("</table>");
        return sb.ToString();
    }
}
