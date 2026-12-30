using System.Text.Json;
using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>
/// 项目文件业务：成果文件（整体版本）与项目资料的上传/下载/删除、GCFX 解析落库与金额回填。
/// 解析与回填规则均在此一处实现，成果与资料共用（控制器只做接参/返回）。
/// </summary>
public class ProjectFileService
{
    private readonly AppDbContext _db;
    private readonly FileStorage _storage;
    private readonly DataScopeService _scope;
    public ProjectFileService(AppDbContext db, FileStorage storage, DataScopeService scope) { _db = db; _storage = storage; _scope = scope; }

    /// <summary>项目是否在当前用户数据范围内（文件操作跟随项目归属，越权按不存在处理）。</summary>
    private async Task<bool> ProjectVisibleAsync(int projectId)
    {
        var deptId = await _db.Projects.Where(x => x.Id == projectId).Select(x => x.DepartmentId).FirstOrDefaultAsync();
        var exists = await _db.Projects.AnyAsync(x => x.Id == projectId);
        return exists && (await _scope.CurrentAsync()).CanSee(deptId);
    }

    public record DocCatReq(string Category);

    private static string ParseNote(GcfxService.GcfxResult r)
    {
        var fee = r.Units.Any(u => u.Total.HasValue)
            ? "费用汇总已按单位工程费用表提取（分部分项/措施/税前/增值税/总价）且勾稽一致"
            : "费用汇总未提取到（文件无自洽的费用表）";
        return $"工程信息为字符串级提取（工程树/大写金额/计价依据）；清单明细已锚定逐行提取（编码/名称/单位/工程量/综合单价/合价，共 {r.Items.Count} 条）；{fee}；工料机汇总尚未可靠提取，暂不显示。";
    }

    public static bool IsGcfx(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return ext.Equals(".gcfx", StringComparison.OrdinalIgnoreCase) || ext.Equals(".sgcfx", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>解析结果落库（成果文件与项目资料共用同一实现）：按 fileId 或 docId 查找已有记录更新，没有则新建。</summary>
    private async Task<GcfxParse> UpsertParseAsync(int? fileId, int? docId, GcfxService.GcfxResult r)
    {
        var parse = fileId != null
            ? await _db.GcfxParses.FirstOrDefaultAsync(g => g.ProjectFileId == fileId)
            : await _db.GcfxParses.FirstOrDefaultAsync(g => g.ProjectDocId == docId);
        if (parse == null) { parse = new GcfxParse { ProjectFileId = fileId, ProjectDocId = docId }; _db.GcfxParses.Add(parse); }
        parse.ProjectName = r.ProjectName;
        parse.TotalAmount = r.TotalAmount;
        parse.AmountCn = r.AmountCn;
        parse.Basis = r.Basis;
        parse.Region = r.Region;
        parse.UnitsJson = JsonSerializer.Serialize(r.Units);
        parse.ItemsJson = JsonSerializer.Serialize(r.Items);
        parse.Note = ParseNote(r);
        parse.ParsedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return parse;
    }

    /// <summary>取项目当前成果版本集合；没有则建 V1，并把旧文件（SetId 为空，整体版本功能上线前上传的）归入最早的版本集合。</summary>
    private async Task<DeliverableSet> EnsureCurrentSetAsync(int projectId, string userName)
    {
        var sets = await _db.DeliverableSets.Where(s => s.ProjectId == projectId).OrderBy(s => s.Version).ToListAsync();
        if (sets.Count == 0)
        {
            var s1 = new DeliverableSet { ProjectId = projectId, Version = 1, CreatedBy = userName };
            _db.DeliverableSets.Add(s1);
            await _db.SaveChangesAsync();
            sets.Add(s1);
        }
        var legacy = await _db.ProjectFiles.Where(f => f.ProjectId == projectId && f.SetId == null).ToListAsync();
        if (legacy.Count > 0)
        {
            foreach (var f in legacy) f.SetId = sets[0].Id;
            await _db.SaveChangesAsync();
        }
        // 当前版本：被「设为最终版」标记的集合优先，否则取版本号最大者
        return sets.FirstOrDefault(s => s.IsFinal) ?? sets[^1];
    }

    /// <summary>把某个历史版本设为最终版：该版本重新成为当前版本（承接后续上传），其余版本转历史；不存在返回 null。</summary>
    public async Task<DeliverableSet?> SetFinalAsync(int projectId, int setId)
    {
        if (!await ProjectVisibleAsync(projectId)) return null;
        var sets = await _db.DeliverableSets.Where(s => s.ProjectId == projectId).ToListAsync();
        var target = sets.FirstOrDefault(s => s.Id == setId);
        if (target == null) return null;
        foreach (var s in sets) s.IsFinal = s.Id == setId;
        await _db.SaveChangesAsync();
        return target;
    }

    /// <summary>新增成果版本：当前版本整体转入历史，开启新版本承接后续上传；当前版本无文件时不新建。项目不存在返回 null。</summary>
    public async Task<(int Version, bool Created)?> NewVersionAsync(int projectId, string userName)
    {
        if (!await ProjectVisibleAsync(projectId)) return null;
        var cur = await EnsureCurrentSetAsync(projectId, userName);
        var hasFiles = await _db.ProjectFiles.AnyAsync(f => f.ProjectId == projectId && f.SetId == cur.Id);
        if (!hasFiles) return (cur.Version, false);
        // 新版本成为当前版本：清除既有「最终版」标记
        var marked = await _db.DeliverableSets.Where(s => s.ProjectId == projectId && s.IsFinal).ToListAsync();
        foreach (var s in marked) s.IsFinal = false;
        var maxVersion = await _db.DeliverableSets.Where(s => s.ProjectId == projectId).MaxAsync(s => s.Version);
        var next = new DeliverableSet { ProjectId = projectId, Version = maxVersion + 1, CreatedBy = userName };
        _db.DeliverableSets.Add(next);
        await _db.SaveChangesAsync();
        return (next.Version, true);
    }

    /// <summary>上传成果文件（软件版/文档版/报告）：同分类版本号自动 +1，GCFX 自动触发解析与（软件版）金额回填。</summary>
    public async Task<(ProjectFile? File, int? ParseId, string? FilledField, decimal? FilledAmount, string? Error, bool ProjectMissing)>
        UploadDeliverableAsync(int projectId, string category, string fileName, Stream content, long size, string userName)
    {
        if (!await ProjectVisibleAsync(projectId)) return (null, null, null, null, null, true);
        if (category is not ("Software" or "Document" or "Report"))
            return (null, null, null, null, "成果分类不正确", false);

        var set = await EnsureCurrentSetAsync(projectId, userName);
        var stored = await _storage.SaveAsync(content, fileName, "projects", projectId.ToString(), "deliverables");
        var maxVer = await _db.ProjectFiles
            .Where(f => f.ProjectId == projectId && f.Category == category && f.SetId == set.Id)
            .MaxAsync(f => (int?)f.Version) ?? 0;
        var pf = new ProjectFile
        {
            ProjectId = projectId, Category = category, FileName = fileName,
            StoredPath = stored, SizeBytes = size, Version = maxVer + 1, SetId = set.Id,
            UploadedBy = userName
        };
        _db.ProjectFiles.Add(pf);
        await _db.SaveChangesAsync();

        GcfxParse? parse = null;
        if (IsGcfx(fileName))
        {
            try { parse = await UpsertParseAsync(pf.Id, null, GcfxService.Parse(stored)); }
            catch { /* 解析失败不阻塞上传 */ }
        }

        string? filledField = null;
        decimal? filledAmount = null;
        if (parse?.TotalAmount is > 0 && category == "Software")
            (filledField, filledAmount) = await ApplyAmountFillAsync(projectId, parse.TotalAmount.Value);
        return (pf, parse?.Id, filledField, filledAmount, null, false);
    }

    /// <summary>
    /// 金额回填：GCFX 文件内只有一个文件总造价（无送审/审定区分字段），按业务类型回填到对应栏位，
    /// 仅在栏位为空时回填，绝不覆盖用户手填值。审核类成果文件即审定成果 → 审定金额；其余 → 送审栏（预算/控制价/建安）。
    /// </summary>
    private async Task<(string? Field, decimal? Amount)> ApplyAmountFillAsync(int projectId, decimal totalYuan)
    {
        try
        {
            var proj = await _db.Projects.FindAsync(projectId);
            if (proj == null) return (null, null);
            var amount = Math.Round(totalYuan, 2); // 金额口径为元，直接回填
            string? field = null;
            if (proj.BizType is "结算审核" or "预算评审")
            {
                if (proj.ApprovedAmount == null) { proj.ApprovedAmount = amount; field = "审定金额"; }
            }
            else if (proj.SubmitAmount == null)
            {
                proj.SubmitAmount = amount;
                field = proj.BizType switch
                {
                    "预算编制" => "预算金额",
                    "跟踪审计" or "全过程咨询" => "建安造价",
                    _ => "送审金额"
                };
            }
            if (field == null) return (null, null);
            proj.UpdatedAt = DateTime.Now;
            await _db.SaveChangesAsync();
            return (field, amount);
        }
        catch { return (null, null); /* 回填失败不阻塞主流程 */ }
    }

    /// <summary>重新解析已上传的成果 GCFX/SGCFX：文件缺失返回 Missing；非 GCFX 或解析失败返回错误信息。</summary>
    public async Task<(GcfxParse? Parse, string? FilledField, decimal? FilledAmount, string? Error, bool Missing)>
        ReparseAsync(int projectId, int fileId)
    {
        if (!await ProjectVisibleAsync(projectId)) return (null, null, null, null, true);
        var f = await _db.ProjectFiles.FirstOrDefaultAsync(x => x.Id == fileId && x.ProjectId == projectId);
        if (f == null || !File.Exists(f.StoredPath)) return (null, null, null, null, true);
        if (!IsGcfx(f.FileName))
            return (null, null, null, "只有 GCFX / SGCFX 文件可以解析", false);
        GcfxService.GcfxResult r;
        try { r = GcfxService.Parse(f.StoredPath); }
        catch { return (null, null, null, "解析失败：文件无法读取", false); }
        var parse = await UpsertParseAsync(f.Id, null, r);
        string? filledField = null;
        decimal? filledAmount = null;
        if (r.TotalAmount is > 0 && f.Category == "Software")
            (filledField, filledAmount) = await ApplyAmountFillAsync(projectId, r.TotalAmount.Value);
        return (parse, filledField, filledAmount, null, false);
    }

    /// <summary>解析/重新解析项目资料中的 GCFX/SGCFX（与成果文件同一解析器同一落库；资料解析不回填金额）。</summary>
    public async Task<(GcfxParse? Parse, string? Error, bool Missing)> ParseDocAsync(int projectId, int docId)
    {
        var d = await _db.ProjectDocs.FirstOrDefaultAsync(x => x.Id == docId && x.ProjectId == projectId);
        if (d == null || !File.Exists(d.StoredPath)) return (null, null, true);
        if (!IsGcfx(d.FileName)) return (null, "只有 GCFX / SGCFX 文件可以解析", false);
        GcfxService.GcfxResult r;
        try { r = GcfxService.Parse(d.StoredPath); }
        catch { return (null, "解析失败：文件无法读取", false); }
        var parse = await UpsertParseAsync(null, d.Id, r);
        return (parse, null, false);
    }

    /// <summary>上传项目过程资料（按分类归档，只增不改版）：GCFX 自动触发解析。项目不存在返回 ProjectMissing。</summary>
    public async Task<(ProjectDoc? Doc, int? ParseId, bool ProjectMissing)>
        UploadDocAsync(int projectId, string category, string fileName, Stream content, long size, string userName)
    {
        if (!await ProjectVisibleAsync(projectId)) return (null, null, true);
        var stored = await _storage.SaveAsync(content, fileName, "projects", projectId.ToString(), "docs");
        var doc = new ProjectDoc
        {
            ProjectId = projectId, Category = category, FileName = fileName,
            StoredPath = stored, SizeBytes = size, UploadedBy = userName
        };
        _db.ProjectDocs.Add(doc);
        await _db.SaveChangesAsync();
        GcfxParse? parse = null;
        if (IsGcfx(fileName))
        {
            try { parse = await UpsertParseAsync(null, doc.Id, GcfxService.Parse(stored)); }
            catch { /* 解析失败不阻塞上传 */ }
        }
        return (doc, parse?.Id, false);
    }

    /// <summary>取成果文件记录（供下载）：不存在返回 null。</summary>
    public async Task<ProjectFile?> GetDeliverableAsync(int projectId, int fileId)
        => await ProjectVisibleAsync(projectId)
            ? await _db.ProjectFiles.FirstOrDefaultAsync(x => x.Id == fileId && x.ProjectId == projectId)
            : null;

    /// <summary>取项目资料记录（供下载）：不存在返回 null。</summary>
    public async Task<ProjectDoc?> GetDocAsync(int projectId, int docId)
        => await ProjectVisibleAsync(projectId)
            ? await _db.ProjectDocs.FirstOrDefaultAsync(x => x.Id == docId && x.ProjectId == projectId)
            : null;

    /// <summary>删除成果文件（连带解析记录与物理文件）：不存在返回 null。</summary>
    public async Task<ProjectFile?> DeleteDeliverableAsync(int projectId, int fileId)
    {
        var f = await GetDeliverableAsync(projectId, fileId);
        if (f == null) return null;
        _db.GcfxParses.RemoveRange(_db.GcfxParses.Where(g => g.ProjectFileId == f.Id));
        _db.ProjectFiles.Remove(f);
        await _db.SaveChangesAsync();
        FileStorage.TryDeletePhysical(f.StoredPath);
        return f;
    }

    /// <summary>更改项目资料分类（v1.1）：文件不动，只改归档分类；分类为空返回错误信息。</summary>
    public async Task<(ProjectDoc? Doc, string? Error)> ChangeDocCategoryAsync(int projectId, int docId, DocCatReq req)
    {
        var d = await GetDocAsync(projectId, docId);
        if (d == null) return (null, null);
        if (string.IsNullOrWhiteSpace(req.Category)) return (null, "分类不能为空");
        d.Category = req.Category.Trim();
        await _db.SaveChangesAsync();
        return (d, null);
    }

    /// <summary>删除项目资料（连带解析记录与物理文件）：不存在返回 null。</summary>
    public async Task<ProjectDoc?> DeleteDocAsync(int projectId, int docId)
    {
        var d = await GetDocAsync(projectId, docId);
        if (d == null) return null;
        _db.GcfxParses.RemoveRange(_db.GcfxParses.Where(g => g.ProjectDocId == docId));
        _db.ProjectDocs.Remove(d);
        await _db.SaveChangesAsync();
        FileStorage.TryDeletePhysical(d.StoredPath);
        return d;
    }
}
