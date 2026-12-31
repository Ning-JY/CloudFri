using System.Text.Json;
using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>流程表单业务：模板（schema 内置 + docx 上传带版本）读取/管理、记录增删改与编号生成、
/// 部门数据隔离（记录归属填写人部门，规则同 DataScopeService；无部门账号看不到）。
/// docx 记录绑定模板版本并快照字段配置与预览 HTML，模板改版不影响旧记录版式。</summary>
public class FormService
{
    private readonly AppDbContext _db;
    private readonly DataScopeService _scope;
    private readonly FileStorage _storage;
    public FormService(AppDbContext db, DataScopeService scope, FileStorage storage)
    { _db = db; _scope = scope; _storage = storage; }

    public record RecordReq(int TemplateId, Dictionary<string, JsonElement> Data, string? Status = null);
    public record RecordUpdateReq(Dictionary<string, JsonElement> Data, string? Status = null);
    public record FieldCfg(string Name, string Type = "text", bool Required = false,
        List<string>? Options = null, string? Default = null, string? Auto = null,
        FormCalc.CalcCfg? Calc = null);
    public record TemplateMetaReq(string Name, string? Code, string? Desc, int? Sort, List<FieldCfg>? Fields);
    public record DesignTemplateReq(int? TemplateId, string? Name, string? Code, string? Desc,
        string DesignJson, List<FieldCfg>? Fields);

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // ---------- 模板读取 ----------
    public async Task<object> TemplatesAsync(bool includeInactive = false)
    {
        var query = _db.FormTemplates.AsQueryable();
        if (!includeInactive) query = query.Where(x => x.IsActive);
        var tpls = await query.OrderBy(x => x.Sort).ThenBy(x => x.Id).ToListAsync();
        var versionIds = tpls.Where(t => t.CurrentVersionId != null).Select(t => t.CurrentVersionId!.Value).ToList();
        var versions = await _db.FormTemplateVersions.Where(v => versionIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id);
        // 旧版预览 HTML 格式还原不全（字体/行高等丢失）：按原模板文件重生成一次并落库
        var refreshed = false;
        foreach (var t in tpls)
            if (t.CurrentVersionId is int cvid && versions.TryGetValue(cvid, out var cv)
                && RefreshPreview(cv, t.Kind)) refreshed = true;
        if (refreshed) await _db.SaveChangesAsync();
        return tpls.Select(t =>
        {
            FormTemplateVersion? v = t.CurrentVersionId is int vid && versions.TryGetValue(vid, out var vv) ? vv : null;
            return new
            {
                t.Id, t.Key, t.Name, t.Code, t.Desc, t.SchemaJson, t.Kind, t.IsActive, t.Sort,
                Version = v?.Version, VersionId = v?.Id,
                FieldsJson = v?.FieldsJson, PreviewHtml = v?.PreviewHtml, DesignJson = v?.DesignJson,
                OriginalFileName = v?.OriginalFileName
            };
        }).ToList();
    }

    // ---------- 模板管理（form:template） ----------
    /// <summary>上传 .docx/.xlsx 新建模板（templateId 为空）或给现有同类模板发新版本。返回 (模板Id, 错误, 提示)。</summary>
    public async Task<(int? Id, string? Error, string? Note)> UploadTemplateAsync(
        int? templateId, string? name, string? code, string? desc, IFormFile file, int userId)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext == ".doc") return (null, "不支持 .doc 旧格式，请在 Word 中另存为 .docx 后再上传", null);
        if (ext == ".xls") return (null, "不支持 .xls 旧格式，请在 Excel 中另存为 .xlsx 后再上传", null);
        if (ext is not (".docx" or ".xlsx")) return (null, "只支持上传 .docx / .xlsx 模板文件", null);
        if (file.Length == 0 || file.Length > 20 * 1024 * 1024) return (null, "模板文件为空或超过 20MB", null);
        var kind = ext == ".xlsx" ? "xlsx" : "docx";

        byte[] bytes;
        using (var ms = new MemoryStream()) { await file.CopyToAsync(ms); bytes = ms.ToArray(); }
        List<string> fieldNames;
        string preview;
        string? note = null;
        try
        {
            if (kind == "xlsx")
            {
                var parsed = XlsxTemplate.Parse(bytes);
                fieldNames = parsed.Fields;
                preview = parsed.PreviewHtml;
                note = parsed.Note;
            }
            else
            {
                fieldNames = DocxTemplate.ExtractFields(bytes);
                preview = DocxTemplate.PreviewHtml(bytes);
            }
        }
        catch { return (null, $"无法解析该文件，请确认是有效的 {ext} 且占位符为 {{{{字段名}}}} 格式", null); }
        if (fieldNames.Count == 0) return (null, "模板中没有找到 {{字段名}} 占位符，请把要填写处写成 {{字段名}}", null);

        FormTemplate tpl;
        if (templateId is int tid)
        {
            var found = await _db.FormTemplates.FindAsync(tid);
            if (found == null) return (null, "模板不存在", null);
            if (found.Kind != kind)
                return (null, found.Kind is "docx" or "xlsx"
                    ? $"该模板是{(found.Kind == "xlsx" ? " Excel" : " Word")} 模板，改版请上传同类文件"
                    : "内置/在线设计模板不能上传改版，请新建上传模板", null);
            tpl = found;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(name)) return (null, "请填写模板名称", null);
            tpl = new FormTemplate
            {
                Key = kind + "-" + Guid.NewGuid().ToString("N")[..8],
                Name = name.Trim(),
                Code = string.IsNullOrWhiteSpace(code) ? "LC" : code.Trim().ToUpperInvariant(),
                Desc = desc, Kind = kind, SchemaJson = "{}",
                Sort = (await _db.FormTemplates.MaxAsync(x => (int?)x.Sort) ?? 0) + 1
            };
            _db.FormTemplates.Add(tpl);
            await _db.SaveChangesAsync();
        }

        // 新版本字段配置：沿用上一版同名字段的配置，新字段给默认文本型
        var prevFields = new List<FieldCfg>();
        if (tpl.CurrentVersionId is int prevId)
        {
            var prev = await _db.FormTemplateVersions.FindAsync(prevId);
            if (prev != null) prevFields = ParseFields(prev.FieldsJson);
        }
        var fields = fieldNames.Select(n =>
            prevFields.FirstOrDefault(f => f.Name == n) ?? new FieldCfg(n)).ToList();

        var stored = await _storage.SaveAsync(new MemoryStream(bytes), file.FileName, "form-templates");
        var versionNo = (await _db.FormTemplateVersions.Where(v => v.TemplateId == tpl.Id)
            .MaxAsync(v => (int?)v.Version) ?? 0) + 1;
        var ver = new FormTemplateVersion
        {
            TemplateId = tpl.Id, Version = versionNo, StoredPath = stored,
            OriginalFileName = file.FileName,
            FieldsJson = JsonSerializer.Serialize(fields, JsonOpts),
            PreviewHtml = preview, CreatedByUserId = userId
        };
        _db.FormTemplateVersions.Add(ver);
        await _db.SaveChangesAsync();
        tpl.CurrentVersionId = ver.Id;
        tpl.IsActive = true;
        await _db.SaveChangesAsync();
        return (tpl.Id, null, note);
    }

    /// <summary>改模板名称/编号/说明/排序与当前版字段配置（不发新版本；旧记录有快照不受影响）。</summary>
    public async Task<string?> UpdateTemplateAsync(int id, TemplateMetaReq req)
    {
        var tpl = await _db.FormTemplates.FindAsync(id);
        if (tpl == null) return "模板不存在";
        if (!string.IsNullOrWhiteSpace(req.Name)) tpl.Name = req.Name.Trim();
        if (!string.IsNullOrWhiteSpace(req.Code)) tpl.Code = req.Code.Trim().ToUpperInvariant();
        tpl.Desc = req.Desc;
        if (req.Sort is int s) tpl.Sort = s;
        if (req.Fields != null && tpl.Kind is "docx" or "design" or "xlsx" && tpl.CurrentVersionId is int vid)
        {
            var ver = await _db.FormTemplateVersions.FindAsync(vid);
            if (ver != null)
            {
                var fields = NormalizeFields(req.Fields, req.Fields.Select(f => f.Name).ToList());
                ver.FieldsJson = JsonSerializer.Serialize(fields, JsonOpts);
            }
        }
        await _db.SaveChangesAsync();
        return null;
    }

    private static List<FieldCfg> NormalizeFields(List<FieldCfg>? fields, List<string> fieldNames,
        List<FieldCfg>? prev = null)
    {
        var validTypes = new[] { "text", "textarea", "date", "number", "select", "calc" };
        var validAuto = new[] { "user", "department", "today" };
        var given = (fields ?? new()).GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First());
        return fieldNames.Select(n =>
        {
            var f = given.TryGetValue(n, out var g) ? g
                : prev?.FirstOrDefault(x => x.Name == n) ?? new FieldCfg(n);
            var type = validTypes.Contains(f.Type) ? f.Type : "text";
            // 计算字段：sum 求和指定字段 / upper 金额大写（引用字段须在模板字段内）
            FormCalc.CalcCfg? calc = null;
            if (type == "calc" && f.Calc != null)
            {
                if (f.Calc.Kind == "sum")
                    calc = new FormCalc.CalcCfg("sum",
                        (f.Calc.Fields ?? new()).Where(x => fieldNames.Contains(x) && x != n).ToList());
                else if (f.Calc.Kind == "upper" && f.Calc.Field != null && fieldNames.Contains(f.Calc.Field))
                    calc = new FormCalc.CalcCfg("upper", null, f.Calc.Field);
                if (calc == null || (calc.Kind == "sum" && calc.Fields!.Count == 0)) type = "text";
            }
            else if (type == "calc") type = "text";
            return f with
            {
                Type = type,
                Calc = calc,
                Required = type == "calc" ? false : f.Required,
                Auto = type != "calc" && f.Auto != null && validAuto.Contains(f.Auto) ? f.Auto : null,
                Options = type == "select"
                    ? (f.Options ?? new()).Where(o => !string.IsNullOrWhiteSpace(o)).ToList() : null
            };
        }).ToList();
    }

    /// <summary>在线设计新建模板（templateId 为空）或给现有 design 模板发布新版本。返回 (模板Id, 错误)。</summary>
    public async Task<(int? Id, string? Error)> SaveDesignTemplateAsync(DesignTemplateReq req, int userId)
    {
        var fieldNames = FormDesign.ExtractFields(req.DesignJson);
        if (fieldNames == null) return (null, "设计结构不合法或没有表格行");
        if (fieldNames.Count == 0) return (null, "设计里没有字段单元格，请至少放一个字段");
        FormTemplate tpl;
        List<FieldCfg> prevFields = new();
        if (req.TemplateId is int tid)
        {
            var found = await _db.FormTemplates.FindAsync(tid);
            if (found == null) return (null, "模板不存在");
            if (found.Kind != "design") return (null, "该模板不是在线设计版，不能用设计器改版");
            tpl = found;
            if (!string.IsNullOrWhiteSpace(req.Name)) tpl.Name = req.Name.Trim();
            if (!string.IsNullOrWhiteSpace(req.Code)) tpl.Code = req.Code.Trim().ToUpperInvariant();
            if (req.Desc != null) tpl.Desc = req.Desc;
            if (tpl.CurrentVersionId is int prevId)
            {
                var prev = await _db.FormTemplateVersions.FindAsync(prevId);
                if (prev != null) prevFields = ParseFields(prev.FieldsJson);
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(req.Name)) return (null, "请填写模板名称");
            tpl = new FormTemplate
            {
                Key = "design-" + Guid.NewGuid().ToString("N")[..8],
                Name = req.Name.Trim(),
                Code = string.IsNullOrWhiteSpace(req.Code) ? "LC" : req.Code.Trim().ToUpperInvariant(),
                Desc = req.Desc, Kind = "design", SchemaJson = "{}",
                Sort = (await _db.FormTemplates.MaxAsync(x => (int?)x.Sort) ?? 0) + 1
            };
            _db.FormTemplates.Add(tpl);
            await _db.SaveChangesAsync();
        }
        var fields = NormalizeFields(req.Fields, fieldNames, prevFields);
        var versionNo = (await _db.FormTemplateVersions.Where(v => v.TemplateId == tpl.Id)
            .MaxAsync(v => (int?)v.Version) ?? 0) + 1;
        var ver = new FormTemplateVersion
        {
            TemplateId = tpl.Id, Version = versionNo, StoredPath = "", PreviewHtml = "",
            FieldsJson = JsonSerializer.Serialize(fields, JsonOpts),
            DesignJson = req.DesignJson, CreatedByUserId = userId
        };
        _db.FormTemplateVersions.Add(ver);
        await _db.SaveChangesAsync();
        tpl.CurrentVersionId = ver.Id;
        tpl.IsActive = true;
        await _db.SaveChangesAsync();
        return (tpl.Id, null);
    }

    /// <summary>把 Word/Excel 模板复制为在线设计版（解析表格结构转设计，字段配置含计算字段沿用），原模板不动。</summary>
    public async Task<(int? Id, string? Error)> CopyAsDesignAsync(int id, int userId)
    {
        var src = await _db.FormTemplates.FindAsync(id);
        if (src == null) return (null, "模板不存在");
        if (src.Kind is not ("docx" or "xlsx") || src.CurrentVersionId is not int vid)
            return (null, "只有 Word/Excel 模板可以复制为在线设计版");
        var sv = await _db.FormTemplateVersions.FindAsync(vid);
        if (sv == null || !File.Exists(sv.StoredPath)) return (null, "模板文件已丢失");
        string designJson;
        try
        {
            var bytes = await File.ReadAllBytesAsync(sv.StoredPath);
            designJson = src.Kind == "xlsx" ? XlsxTemplate.ToDesignJson(bytes) : FormDesign.FromDocx(bytes);
        }
        catch { return (null, $"无法解析该 {(src.Kind == "xlsx" ? "Excel" : "Word")} 模板的表格结构"); }
        var fieldNames = FormDesign.ExtractFields(designJson) ?? new List<string>();
        var fields = NormalizeFields(null, fieldNames, ParseFields(sv.FieldsJson));
        var tpl = new FormTemplate
        {
            Key = "design-" + Guid.NewGuid().ToString("N")[..8],
            Name = src.Name + "（在线设计版）", Code = src.Code, Desc = src.Desc,
            SchemaJson = "{}", Kind = "design",
            Sort = (await _db.FormTemplates.MaxAsync(x => (int?)x.Sort) ?? 0) + 1
        };
        _db.FormTemplates.Add(tpl);
        await _db.SaveChangesAsync();
        var ver = new FormTemplateVersion
        {
            TemplateId = tpl.Id, Version = 1, StoredPath = "", PreviewHtml = "",
            FieldsJson = JsonSerializer.Serialize(fields, JsonOpts),
            DesignJson = designJson, CreatedByUserId = userId
        };
        _db.FormTemplateVersions.Add(ver);
        await _db.SaveChangesAsync();
        tpl.CurrentVersionId = ver.Id;
        await _db.SaveChangesAsync();
        return (tpl.Id, null);
    }

    public async Task<bool> SetTemplateActiveAsync(int id, bool active)
    {
        var tpl = await _db.FormTemplates.FindAsync(id);
        if (tpl == null) return false;
        tpl.IsActive = active;
        await _db.SaveChangesAsync();
        return true;
    }

    /// <summary>复制模板：docx 模板复制当前版文件为新模板 v1；schema 模板复制 SchemaJson。</summary>
    public async Task<int?> CopyTemplateAsync(int id, int userId)
    {
        var src = await _db.FormTemplates.FindAsync(id);
        if (src == null) return null;
        var tpl = new FormTemplate
        {
            Key = (src.Kind is "docx" or "xlsx" or "design" ? src.Kind + "-" : "copy-") + Guid.NewGuid().ToString("N")[..8],
            Name = src.Name + "（副本）", Code = src.Code, Desc = src.Desc,
            SchemaJson = src.SchemaJson, Kind = src.Kind,
            Sort = (await _db.FormTemplates.MaxAsync(x => (int?)x.Sort) ?? 0) + 1
        };
        _db.FormTemplates.Add(tpl);
        await _db.SaveChangesAsync();
        if (src.Kind == "design" && src.CurrentVersionId is int dvid)
        {
            var sv = await _db.FormTemplateVersions.FindAsync(dvid);
            if (sv != null)
            {
                var ver = new FormTemplateVersion
                {
                    TemplateId = tpl.Id, Version = 1, StoredPath = "", FieldsJson = sv.FieldsJson,
                    PreviewHtml = "", DesignJson = sv.DesignJson, CreatedByUserId = userId
                };
                _db.FormTemplateVersions.Add(ver);
                await _db.SaveChangesAsync();
                tpl.CurrentVersionId = ver.Id;
                await _db.SaveChangesAsync();
            }
        }
        if (src.Kind is "docx" or "xlsx" && src.CurrentVersionId is int vid)
        {
            var sv = await _db.FormTemplateVersions.FindAsync(vid);
            if (sv != null && File.Exists(sv.StoredPath))
            {
                await using var fs = File.OpenRead(sv.StoredPath);
                var stored = await _storage.SaveAsync(fs,
                    sv.OriginalFileName ?? ("template" + (src.Kind == "xlsx" ? ".xlsx" : ".docx")), "form-templates");
                var ver = new FormTemplateVersion
                {
                    TemplateId = tpl.Id, Version = 1, StoredPath = stored,
                    OriginalFileName = sv.OriginalFileName, FieldsJson = sv.FieldsJson,
                    PreviewHtml = sv.PreviewHtml, CreatedByUserId = userId
                };
                _db.FormTemplateVersions.Add(ver);
                await _db.SaveChangesAsync();
                tpl.CurrentVersionId = ver.Id;
                await _db.SaveChangesAsync();
            }
        }
        return tpl.Id;
    }

    // ---------- 记录 ----------
    public async Task<object> RecordsAsync(int? templateId = null, string? q = null,
        string? from = null, string? to = null, string? filledBy = null, int page = 1, int pageSize = 15)
    {
        var scope = await _scope.CurrentAsync();
        var query = _db.FormRecords.AsQueryable();
        if (scope.NoDepartment) query = query.Where(x => false);
        else if (!scope.All) query = query.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        if (templateId != null) query = query.Where(x => x.TemplateId == templateId);
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(x => x.No.Contains(q) || (x.FilledByName != null && x.FilledByName.Contains(q)) || x.DataJson.Contains(q));
        if (!string.IsNullOrWhiteSpace(filledBy))
            query = query.Where(x => x.FilledByName != null && x.FilledByName.Contains(filledBy));
        if (DateTime.TryParse(from, out var f)) query = query.Where(x => x.CreatedAt >= f.Date);
        if (DateTime.TryParse(to, out var t)) query = query.Where(x => x.CreatedAt < t.Date.AddDays(1));
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100000);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new
            {
                r.Id, r.No, r.TemplateId, r.TemplateVersionId, r.Status, r.DepartmentId,
                TemplateName = _db.FormTemplates.Where(t => t.Id == r.TemplateId).Select(t => t.Name).FirstOrDefault(),
                TemplateKey = _db.FormTemplates.Where(t => t.Id == r.TemplateId).Select(t => t.Key).FirstOrDefault(),
                TemplateKind = _db.FormTemplates.Where(t => t.Id == r.TemplateId).Select(t => t.Kind).FirstOrDefault(),
                r.DataJson, r.FilledByName, r.CreatedAt, r.UpdatedAt
            }).ToListAsync();
        return new { rows, total };
    }

    /// <summary>docx 版本预览若为旧版解析生成（缺当前版本标记，如没读 trHeight 行高），
    /// 按原文件重生成。返回是否刷新。解析升级时改 DocxTemplate.PreviewMarker 即全量刷新存量。</summary>
    private static bool RefreshPreview(FormTemplateVersion v, string? kind = null)
    {
        if (string.IsNullOrEmpty(v.StoredPath) || !File.Exists(v.StoredPath)) return false;
        var isXlsx = kind == "xlsx" || v.StoredPath.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
            || (v.OriginalFileName?.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ?? false);
        var marker = isXlsx ? XlsxTemplate.PreviewMarker : DocxTemplate.PreviewMarker;
        if ((v.PreviewHtml ?? "").Contains(marker)) return false;
        try
        {
            var bytes = File.ReadAllBytes(v.StoredPath);
            v.PreviewHtml = isXlsx ? XlsxTemplate.PreviewHtml(bytes) : DocxTemplate.PreviewHtml(bytes);
            return true;
        }
        catch { return false; }
    }

    /// <summary>按字段配置复算计算字段（求和/大写），写回 Data 字典（字符串值）。</summary>
    private static Dictionary<string, JsonElement> ApplyCalc(
        Dictionary<string, JsonElement> data, List<FieldCfg> fields)
    {
        if (!fields.Any(f => f.Type == "calc" && f.Calc != null)) return data;
        var values = data.Keys.ToDictionary(k => k, k => DataValue(data, k));
        FormCalc.Apply(fields.Select(f => (f.Name, f.Type == "calc" ? f.Calc : null)), values);
        foreach (var f in fields.Where(f => f.Type == "calc"))
            data[f.Name] = JsonSerializer.SerializeToElement(values.GetValueOrDefault(f.Name, ""));
        return data;
    }

    /// <summary>记录详情（含快照，供查看/再次编辑/打印）；越权或不存在返回 null（404）。</summary>
    public async Task<object?> RecordDetailAsync(int id)
    {
        var rec = await VisibleRecordAsync(id);
        if (rec == null) return null;
        var tpl = await _db.FormTemplates.FindAsync(rec.TemplateId);
        // 旧记录快照预览同样格式不全：按其模板版本原文件重生成快照预览（只修格式还原，不改版式内容）
        if (tpl?.Kind is "docx" or "xlsx" && rec.TemplateVersionId is int vid)
        {
            var marker = tpl.Kind == "xlsx" ? XlsxTemplate.PreviewMarker : DocxTemplate.PreviewMarker;
            if (!(rec.PreviewSnapshotHtml ?? "").Contains(marker))
            {
                var ver = await _db.FormTemplateVersions.FindAsync(vid);
                if (ver != null && (RefreshPreview(ver, tpl.Kind)
                    || (ver.PreviewHtml ?? "").Contains(marker)))
                {
                    rec.PreviewSnapshotHtml = ver.PreviewHtml;
                    await _db.SaveChangesAsync();
                }
            }
        }
        return new
        {
            rec.Id, rec.No, rec.TemplateId, rec.TemplateVersionId, rec.Status, rec.DepartmentId,
            TemplateName = tpl?.Name, TemplateKey = tpl?.Key, TemplateKind = tpl?.Kind,
            SchemaJson = tpl?.SchemaJson,
            FieldsJson = rec.FieldsSnapshotJson, PreviewHtml = rec.PreviewSnapshotHtml, DesignJson = rec.DesignSnapshotJson,
            rec.DataJson, rec.FilledByName, rec.CreatedAt, rec.UpdatedAt
        };
    }

    private async Task<FormRecord?> VisibleRecordAsync(int id)
    {
        var rec = await _db.FormRecords.FindAsync(id);
        if (rec == null) return null;
        var scope = await _scope.CurrentAsync();
        return scope.CanSee(rec.DepartmentId) ? rec : null;
    }

    private async Task<int> NextRecordSeqAsync(string prefix)
    {
        var maxNo = await _db.FormRecords.Where(x => x.No.StartsWith(prefix))
            .OrderByDescending(x => x.No).Select(x => x.No).FirstOrDefaultAsync();
        return maxNo != null && int.TryParse(maxNo.AsSpan(prefix.Length), out var n) ? n + 1 : 1;
    }

    private static List<FieldCfg> ParseFields(string? json)
    {
        try { return JsonSerializer.Deserialize<List<FieldCfg>>(json ?? "[]", JsonOpts) ?? new(); }
        catch { return new(); }
    }

    private static string DataValue(Dictionary<string, JsonElement> data, string key) =>
        data.TryGetValue(key, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()
            : "";

    /// <summary>新建记录：模板不存在/停用、无部门账号（非全部范围）返回错误；成功返回记录（含编号）。</summary>
    public async Task<(FormRecord? Rec, string? Error)> CreateAsync(RecordReq req, int? userId)
    {
        var tpl = await _db.FormTemplates.FindAsync(req.TemplateId);
        if (tpl == null) return (null, "模板不存在");
        if (!tpl.IsActive) return (null, "该模板已停用，不能再填写");
        var scope = await _scope.CurrentAsync();
        if (scope.NoDepartment) return (null, "账号未关联部门，暂不能填写，请联系管理员在成员管理中挂部门");
        var deptId = userId is int uid ? await _scope.PrimaryDepartmentOfUserAsync(uid) : null;
        var user = userId is int u2 ? await _db.Users.FindAsync(u2) : null;

        string? filledBy = user?.DisplayName;
        if (tpl.Kind != "docx")
        {
            var byKey = ReadByKey(tpl.SchemaJson);
            if (byKey != null && req.Data.TryGetValue(byKey, out var v) && v.ValueKind == JsonValueKind.String)
                filledBy = v.GetString();
        }

        FormTemplateVersion? ver = null;
        if (tpl.Kind is "docx" or "design" or "xlsx" && tpl.CurrentVersionId is int vid)
        {
            ver = await _db.FormTemplateVersions.FindAsync(vid);
            if (ver != null && RefreshPreview(ver, tpl.Kind)) await _db.SaveChangesAsync();
        }
        var data = ver != null ? ApplyCalc(req.Data, ParseFields(ver.FieldsJson)) : req.Data;

        var year = DateTime.Now.Year;
        var prefix = $"{tpl.Code}-{year}-";
        FormRecord rec = null!;
        for (var attempt = 0; ; attempt++)
        {
            rec = new FormRecord
            {
                TemplateId = tpl.Id,
                No = prefix + (await NextRecordSeqAsync(prefix)).ToString("D3"),
                DataJson = JsonSerializer.Serialize(data),
                FilledByName = filledBy,
                CreatedByUserId = userId,
                DepartmentId = deptId,
                Status = req.Status == "草稿" ? "草稿" : "已保存",
                TemplateVersionId = ver?.Id,
                FieldsSnapshotJson = ver?.FieldsJson,
                PreviewSnapshotHtml = ver?.PreviewHtml,
                DesignSnapshotJson = ver?.DesignJson
            };
            _db.FormRecords.Add(rec);
            try { await _db.SaveChangesAsync(); break; }
            catch (DbUpdateException) when (attempt < 4) { _db.Entry(rec).State = EntityState.Detached; }
        }
        return (rec, null);
    }

    /// <summary>更新记录（再次编辑）：不存在/越权返回 null。快照与归属部门不随编辑变化。</summary>
    public async Task<FormRecord?> UpdateAsync(int id, RecordUpdateReq req)
    {
        var rec = await VisibleRecordAsync(id);
        if (rec == null) return null;
        rec.DataJson = JsonSerializer.Serialize(
            ApplyCalc(req.Data, ParseFields(rec.FieldsSnapshotJson)));
        rec.UpdatedAt = DateTime.Now;
        if (req.Status != null) rec.Status = req.Status == "草稿" ? "草稿" : "已保存";
        var tpl = await _db.FormTemplates.FindAsync(rec.TemplateId);
        if (tpl != null && tpl.Kind != "docx")
        {
            var byKey = ReadByKey(tpl.SchemaJson);
            if (byKey != null && req.Data.TryGetValue(byKey, out var v) && v.ValueKind == JsonValueKind.String)
                rec.FilledByName = v.GetString();
        }
        await _db.SaveChangesAsync();
        return rec;
    }

    public async Task<FormRecord?> DeleteAsync(int id)
    {
        var rec = await VisibleRecordAsync(id);
        if (rec == null) return null;
        _db.FormRecords.Remove(rec);
        await _db.SaveChangesAsync();
        return rec;
    }

    /// <summary>下载填充后的文件：docx/xlsx 用记录绑定的模板版本文件替换占位符，版式与原模板一致；
    /// 在线设计版按设计快照生成 docx。</summary>
    public async Task<(byte[]? Bytes, string? FileName, string? Error)> DownloadDocxAsync(int id)
    {
        var rec = await VisibleRecordAsync(id);
        if (rec == null) return (null, null, "记录不存在");
        var tpl = await _db.FormTemplates.FindAsync(rec.TemplateId);
        var data = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(rec.DataJson) ?? new();
        var values = data.Keys.ToDictionary(k => k, k => DataValue(data, k));
        // 在线设计版：按记录的设计快照生成 docx，版式与设计一致
        if (!string.IsNullOrWhiteSpace(rec.DesignSnapshotJson))
            return (FormDesign.GenerateDocx(rec.DesignSnapshotJson, values),
                $"{rec.No}-{tpl?.Name ?? "流程表单"}.docx", null);
        if (rec.TemplateVersionId is not int vid) return (null, null, "该记录不是上传模板填写的");
        var ver = await _db.FormTemplateVersions.FindAsync(vid);
        if (ver == null || !File.Exists(ver.StoredPath)) return (null, null, "模板文件已丢失，无法下载");
        var fileBytes = await File.ReadAllBytesAsync(ver.StoredPath);
        if (tpl?.Kind == "xlsx")
        {
            // 下载前按快照字段复算计算字段，保证合计/大写与明细一致
            var fields = ParseFields(rec.FieldsSnapshotJson);
            FormCalc.Apply(fields.Select(f => (f.Name, f.Type == "calc" ? f.Calc : null)), values);
            var types = fields.ToDictionary(f => f.Name, f => f.Type);
            return (XlsxTemplate.Fill(fileBytes, values, types),
                $"{rec.No}-{tpl.Name}.xlsx", null);
        }
        var bytes = DocxTemplate.Fill(fileBytes, values);
        return (bytes, $"{rec.No}-{tpl?.Name ?? "流程表单"}.docx", null);
    }

    /// <summary>当前用户自动带入信息（姓名/部门/日期），填写页预填用。</summary>
    public async Task<object> FillContextAsync(int userId)
    {
        var user = await _db.Users.FindAsync(userId);
        var deptId = await _scope.PrimaryDepartmentOfUserAsync(userId);
        var deptName = deptId is int d
            ? await _db.Departments.Where(x => x.Id == d).Select(x => x.Name).FirstOrDefaultAsync()
            : null;
        return new
        {
            userName = user?.DisplayName ?? "",
            department = deptName ?? "",
            today = DateTime.Now.ToString("yyyy-MM-dd")
        };
    }

    private static string? ReadByKey(string schemaJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            return doc.RootElement.TryGetProperty("byKey", out var bk) ? bk.GetString() : null;
        }
        catch { return null; }
    }
}
