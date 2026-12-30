using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>项目台账业务：列表筛选、详情聚合、新建编号、团队维护与级联删除（控制器只做接参/返回）。</summary>
public class ProjectService
{
    private readonly AppDbContext _db;
    private readonly DataScopeService _scope;
    public ProjectService(AppDbContext db, DataScopeService scope) { _db = db; _scope = scope; }

    /// <summary>项目是否在当前用户数据范围内（越权与不存在同样处理，接口返回 404）。</summary>
    private async Task<bool> VisibleAsync([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] Project? p)
        => p != null && (await _scope.CurrentAsync()).CanSee(p.DepartmentId);

    public record ProjectReq(
        string Name, string Client, string? ContactName, string? ContactPhone,
        string BizType, string? Scale, string Status, int? OwnerMemberId,
        DateOnly? AcceptedDate, DateOnly? DueDate, DateOnly? ReportDate, string? ReportNo,
        decimal? SubmitAmount, decimal? ApprovedAmount, decimal Fee, string? Description,
        decimal? ReviewSubmitAmount = null, string? ProfessionalType = null, string? ArchiveNo = null);

    public record TeamItem(int MemberId, string Role, decimal Share, string? Duty = null);

    /// <summary>用章一条：人员二选一（MemberId 选成员 / PersonName 手填姓名），SealType/Role 走字典。</summary>
    public record SealItem(int? MemberId, string? PersonName, string SealType, string Role);

    /// <summary>台账列表（服务端分页）：rows 为当前页，total 为筛选后总数，sums 为筛选后全量合计（造价口径与前端 priceOf 一致）。</summary>
    public async Task<object> ListAsync(string? q = null, string? status = null, string? bizType = null, int? ownerId = null, int? year = null, int page = 1, int pageSize = 15, string? professionalType = null)
    {
        var scope = await _scope.CurrentAsync();
        var query = _db.Projects.AsQueryable();
        if (!scope.All) query = scope.NoDepartment ? query.Where(x => false) : query.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(x => x.Name.Contains(q) || x.Client.Contains(q) || x.Code.Contains(q));
        if (!string.IsNullOrEmpty(status)) query = query.Where(x => x.Status == status);
        if (!string.IsNullOrEmpty(bizType)) query = query.Where(x => x.BizType == bizType);
        if (!string.IsNullOrEmpty(professionalType)) query = query.Where(x => x.ProfessionalType == professionalType);
        if (ownerId != null) query = query.Where(x => x.OwnerMemberId == ownerId);
        if (year != null) query = query.Where(x => x.AcceptedDate.HasValue && x.AcceptedDate.Value.Year == year.Value);

        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100000);
        var total = await query.CountAsync();

        // 合计按筛选后全量算（不能只统计当前页）：轻量投影取金额字段，造价口径与前端 priceOf 保持一致
        var amounts = await query.Select(x => new { x.Id, x.BizType, x.SubmitAmount, x.ApprovedAmount, x.Fee }).ToListAsync();
        var priceOf = (string t, decimal? submit, decimal? approved) =>
            t is "结算审核" or "预算评审" ? (approved ?? submit) : submit;
        var ids = amounts.Select(a => a.Id).ToList();
        var receivedSum = await (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id where ids.Contains(a.ProjectId) && r.IsReceived select (decimal?)a.Amount).SumAsync() ?? 0;
        var sums = new
        {
            Count = total,
            Price = amounts.Sum(a => priceOf(a.BizType, a.SubmitAmount, a.ApprovedAmount) ?? 0),
            Fee = amounts.Sum(a => a.Fee),
            Received = receivedSum
        };

        var rows = await query.OrderByDescending(x => x.AcceptedDate).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id, x.Code, x.Name, x.Client, x.BizType, x.ProfessionalType, x.Status, x.OwnerMemberId,
                x.AcceptedDate, x.SubmitAmount, x.ApprovedAmount, x.Fee, x.CreatedBy, x.CreatedAt,
                Received = (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id where a.ProjectId == x.Id && r.IsReceived select (decimal?)a.Amount).Sum() ?? 0,
                Invoiced = (from a in _db.ReceiptAllocations where a.ProjectId == x.Id select (decimal?)a.Amount).Sum() ?? 0,
                OwnerName = _db.Members.Where(m => m.Id == x.OwnerMemberId).Select(m => m.Name).FirstOrDefault()
            }).ToListAsync();
        return new { rows, total, sums };
    }

    /// <summary>项目详情聚合：不存在返回 null。</summary>
    public async Task<object?> DetailAsync(int id)
    {
        var p = await _db.Projects.FindAsync(id);
        if (!await VisibleAsync(p)) return null;

        var team = await (from pm in _db.ProjectMembers
                          join m in _db.Members on pm.MemberId equals m.Id
                          where pm.ProjectId == id
                          orderby pm.Share descending
                          select new { pm.Id, pm.MemberId, m.Name, m.Gender, m.AvatarPath, pm.Role, pm.Duty, pm.Share }).ToListAsync();

        // 参与人员为空时默认展示项目负责人：角色「项目负责人」、职责「整体项目管理」（在「编辑分工」里保存后落库）
        object teamOut = team;
        if (team.Count == 0 && p.OwnerMemberId is int ownerId)
        {
            var om = await _db.Members.Where(m => m.Id == ownerId).Select(m => new { m.Name, m.Gender, m.AvatarPath }).FirstOrDefaultAsync();
            if (om != null)
                teamOut = new[] { new { Id = 0, MemberId = ownerId, om.Name, om.Gender, om.AvatarPath, Role = "项目负责人", Duty = (string?)"整体项目管理", Share = 100m } };
        }

        // 用章情况（与团队分工分开维护）：成员姓名优先，手填姓名兜底
        var seals = await (from s in _db.ProjectSeals
                           join m in _db.Members on s.MemberId equals m.Id into gj
                           from m in gj.DefaultIfEmpty()
                           where s.ProjectId == id
                           orderby s.Sort, s.Id
                           select new
                           {
                               s.Id, s.MemberId, s.PersonName,
                               Name = m != null ? m.Name : s.PersonName,
                               Gender = m != null ? m.Gender : null,
                               AvatarPath = m != null ? m.AvatarPath : null,
                               s.SealType, s.Role
                           }).ToListAsync();

        var contracts = await (from pc in _db.ProjectContracts
                               join c in _db.Contracts on pc.ContractId equals c.Id
                               where pc.ProjectId == id
                               orderby pc.IsPrimary descending
                               select new
                               {
                                   c.Id, c.No, c.Name, c.Type, c.PartyA, c.Amount, c.AmountNote,
                                   c.SignDate, c.Status, pc.IsPrimary,
                                   Files = _db.ContractFiles.Where(f => f.ContractId == c.Id)
                                       .OrderByDescending(f => f.UploadedAt)
                                       .Select(f => new { f.Id, f.FileName, f.SizeBytes, f.UploadedAt }).ToList()
                               }).ToListAsync();

        var receipts = await (from r in _db.Receipts
                              where _db.ReceiptAllocations.Any(a => a.ReceiptId == r.Id && a.ProjectId == id)
                              orderby r.Date
                              join c in _db.Contracts on r.ContractId equals c.Id into gj
                              from c in gj.DefaultIfEmpty()
                              select new
                              {
                                  r.Id, r.Date, r.Amount, r.Method, r.Handler, r.Note, r.ContractId, r.InvoiceNo, r.Issuer, r.InvoiceFileName, r.IsReceived, r.ReceivedDate,
                                  AllocAmount = _db.ReceiptAllocations.Where(a => a.ReceiptId == r.Id && a.ProjectId == id).Select(a => a.Amount).FirstOrDefault(),
                                  Allocations = (from a in _db.ReceiptAllocations join pp in _db.Projects on a.ProjectId equals pp.Id
                                                 where a.ReceiptId == r.Id
                                                 select new { a.ProjectId, ProjectCode = pp.Code, ProjectName = pp.Name, a.Amount }).ToList(),
                                  ContractNo = c != null ? c.No : null,
                                  ContractName = c != null ? c.Name : null
                              }).ToListAsync();

        var files = await _db.ProjectFiles.Where(f => f.ProjectId == id)
            .OrderBy(f => f.Category).ThenByDescending(f => f.Version)
            .Select(f => new { f.Id, f.Category, f.FileName, f.SizeBytes, f.Version, f.SetId, f.UploadedBy, f.UploadedAt }).ToListAsync();

        var sets = await _db.DeliverableSets.Where(s => s.ProjectId == id)
            .OrderBy(s => s.Version)
            .Select(s => new { s.Id, s.Version, s.IsFinal, s.CreatedAt }).ToListAsync();

        var docs = await _db.ProjectDocs.Where(d => d.ProjectId == id)
            .OrderBy(d => d.Category).ThenByDescending(d => d.UploadedAt)
            .Select(d => new { d.Id, d.Category, d.FileName, d.SizeBytes, d.UploadedBy, d.UploadedAt }).ToListAsync();

        var ownerName = p.OwnerMemberId == null ? null
            : await _db.Members.Where(m => m.Id == p.OwnerMemberId).Select(m => m.Name).FirstOrDefaultAsync();

        var gcfxFileIds = files.Select(f => f.Id).ToList();
        var gcfxDocIds = docs.Select(x => x.Id).ToList();
        var parses = await _db.GcfxParses.Where(g =>
                (g.ProjectFileId != null && gcfxFileIds.Contains(g.ProjectFileId.Value)) ||
                (g.ProjectDocId != null && gcfxDocIds.Contains(g.ProjectDocId.Value)))
            .Select(g => new { g.Id, g.ProjectFileId, g.ProjectDocId, g.ProjectName, g.TotalAmount, g.AmountCn, g.Basis, g.Region, g.UnitsJson, g.ItemsJson, g.Note, g.ParsedAt })
            .ToListAsync();

        return new
        {
            Project = new
            {
                p.Id, p.Code, p.Name, p.Client, p.ContactName, p.ContactPhone, p.BizType, p.ProfessionalType, p.Scale,
                p.Status, p.OwnerMemberId, OwnerName = ownerName, p.AcceptedDate, p.DueDate, p.ReportDate, p.ReportNo, p.ArchiveNo,
                p.SubmitAmount, p.ApprovedAmount, p.ReviewSubmitAmount, p.Fee, p.Description, p.CreatedAt, p.UpdatedAt, p.CreatedBy
            },
            Team = teamOut,
            Seals = seals,
            Contracts = contracts,
            Receipts = receipts,
            ReceivedTotal = receipts.Where(r => r.IsReceived).Sum(r => r.AllocAmount ?? 0),
            InvoicedTotal = receipts.Sum(r => r.AllocAmount ?? 0),
            Files = files,
            DeliverableSets = sets,
            Docs = docs,
            GcfxParses = parses
        };
    }

    /// <summary>取某编号前缀下的下一个序号：现有最大序号 + 1（编号补零定宽，字符串最大值即数值最大值）。不能用总数+1：删除留下的缺口会让总数小于最大序号，生成已存在的编号撞唯一索引。</summary>
    private async Task<int> NextProjectSeqAsync(string prefix)
    {
        var maxCode = await _db.Projects.Where(x => x.Code.StartsWith(prefix))
            .OrderByDescending(x => x.Code).Select(x => x.Code).FirstOrDefaultAsync();
        return maxCode != null && int.TryParse(maxCode.AsSpan(prefix.Length), out var n) ? n + 1 : 1;
    }

    /// <summary>报告编号重复检测：非空编号不允许与其他项目重复（手动填写/修改时校验；excludeId 为自身）。</summary>
    private async Task<bool> ReportNoDuplicatedAsync(string? reportNo, int? excludeId = null)
    {
        var no = reportNo?.Trim();
        if (string.IsNullOrEmpty(no)) return false;
        return await _db.Projects.AnyAsync(x => x.ReportNo == no && (excludeId == null || x.Id != excludeId));
    }

    /// <summary>新建项目：生成 ZJ-年份-序号 编号，并默认落库负责人分工行。报告编号重复时返回错误。</summary>
    /// <summary>departmentIdOverride：中标生成项目时继承投标归属部门；为空则填创建人主部门，再为空填负责人主部门。</summary>
    public async Task<(Project? Project, string? Error)> CreateAsync(ProjectReq req, string createdBy, int? departmentIdOverride = null)
    {
        var departmentId = departmentIdOverride
            ?? await _scope.PrimaryDepartmentOfUserAsync(_scope.CurrentUserId)
            ?? await _scope.PrimaryDepartmentOfMemberAsync(req.OwnerMemberId);
        if (await ReportNoDuplicatedAsync(req.ReportNo))
            return (null, $"报告编号「{req.ReportNo!.Trim()}」已被其他项目使用，不能重复");
        var year = (req.AcceptedDate?.Year ?? DateTime.Now.Year);
        var prefix = $"ZJ-{year}-";
        Project p = null!;
        // 取号与落库不是原子操作，并发新建可能撞唯一索引：撞号后重新取号重试，最多 5 次
        for (var attempt = 0; ; attempt++)
        {
            p = new Project
            {
                Code = prefix + (await NextProjectSeqAsync(prefix)).ToString("D3"),
                Name = req.Name, Client = req.Client, ContactName = req.ContactName, ContactPhone = req.ContactPhone,
                BizType = req.BizType, ProfessionalType = req.ProfessionalType, Scale = req.Scale, Status = req.Status, OwnerMemberId = req.OwnerMemberId,
                AcceptedDate = req.AcceptedDate, DueDate = req.DueDate, ReportDate = req.ReportDate,
                ReportNo = string.IsNullOrWhiteSpace(req.ReportNo) ? null : req.ReportNo.Trim(),
                ArchiveNo = string.IsNullOrWhiteSpace(req.ArchiveNo) ? null : req.ArchiveNo.Trim(),
                SubmitAmount = req.SubmitAmount, ApprovedAmount = req.ApprovedAmount, Fee = req.Fee, Description = req.Description,
                ReviewSubmitAmount = req.ReviewSubmitAmount,
                DepartmentId = departmentId,
                CreatedBy = createdBy
            };
            _db.Projects.Add(p);
            try
            {
                await _db.SaveChangesAsync();
                break;
            }
            catch (DbUpdateException) when (attempt < 4)
            {
                _db.Entry(p).State = EntityState.Detached;
            }
        }
        // 参与人员默认添加项目负责人：角色「项目负责人」、职责「整体项目管理」
        if (p.OwnerMemberId is int ownerId)
        {
            _db.ProjectMembers.Add(new ProjectMember { ProjectId = p.Id, MemberId = ownerId, Role = "项目负责人", Duty = "整体项目管理", Share = 100 });
            await _db.SaveChangesAsync();
        }
        return (p, null);
    }

    /// <summary>更新项目：不存在返回 (null, null)；报告编号与其他项目重复时返回错误、不落库。</summary>
    public async Task<(Project? Project, string? Error)> UpdateAsync(int id, ProjectReq req)
    {
        var p = await _db.Projects.FindAsync(id);
        if (!await VisibleAsync(p)) return (null, null);
        if (await ReportNoDuplicatedAsync(req.ReportNo, id))
            return (null, $"报告编号「{req.ReportNo!.Trim()}」已被其他项目使用，不能重复");
        p.Name = req.Name; p.Client = req.Client; p.ContactName = req.ContactName; p.ContactPhone = req.ContactPhone;
        p.BizType = req.BizType; p.ProfessionalType = req.ProfessionalType; p.Scale = req.Scale; p.Status = req.Status; p.OwnerMemberId = req.OwnerMemberId;
        p.AcceptedDate = req.AcceptedDate; p.DueDate = req.DueDate; p.ReportDate = req.ReportDate;
        p.ReportNo = string.IsNullOrWhiteSpace(req.ReportNo) ? null : req.ReportNo.Trim();
        p.ArchiveNo = string.IsNullOrWhiteSpace(req.ArchiveNo) ? null : req.ArchiveNo.Trim();
        p.SubmitAmount = req.SubmitAmount; p.ApprovedAmount = req.ApprovedAmount; p.Fee = req.Fee;
        p.ReviewSubmitAmount = req.ReviewSubmitAmount;
        p.Description = req.Description; p.UpdatedAt = DateTime.Now;
        // 归属部门为空的存量项目，编辑时按负责人主部门补齐（已有归属不随负责人变动漂移）
        p.DepartmentId ??= await _scope.PrimaryDepartmentOfMemberAsync(req.OwnerMemberId);
        await _db.SaveChangesAsync();
        return (p, null);
    }

    /// <summary>
    /// 获取报告编号：按 ZJ-年份-三位序号 自动取号（年份取报告日期，无报告日期取当前年；
    /// 序号为该前缀下现有报告编号最大序号 + 1），直接落库。项目不存在返回 null。
    /// </summary>
    public async Task<string?> AssignReportNoAsync(int id)
    {
        var p = await _db.Projects.FindAsync(id);
        if (!await VisibleAsync(p)) return null;
        var prefix = $"ZJ-{p.ReportDate?.Year ?? DateTime.Now.Year}-";
        // 取号后复查重复（并发取号可能拿到同一序号）：撞号则顺延一位再试
        for (var attempt = 0; attempt < 20; attempt++)
        {
            // 含自身现有编号一起算最大值：重复取号永远拿新号，不回头复用旧号
            var maxNo = await _db.Projects.Where(x => x.ReportNo != null && x.ReportNo.StartsWith(prefix))
                .OrderByDescending(x => x.ReportNo).Select(x => x.ReportNo).FirstOrDefaultAsync();
            var seq = maxNo != null && int.TryParse(maxNo.AsSpan(prefix.Length), out var n) ? n + 1 : 1;
            var candidate = prefix + seq.ToString("D3");
            if (await ReportNoDuplicatedAsync(candidate, id)) continue;
            p.ReportNo = candidate;
            p.UpdatedAt = DateTime.Now;
            await _db.SaveChangesAsync();
            return candidate;
        }
        return p.ReportNo;
    }

    /// <summary>删除项目（级联清理解析/团队/关联/收款/文件/版本/资料并删物理文件）：不存在返回 null。</summary>
    public async Task<Project?> DeleteAsync(int id)
    {
        var p = await _db.Projects.FindAsync(id);
        if (!await VisibleAsync(p)) return null;
        var files = await _db.ProjectFiles.Where(x => x.ProjectId == id).ToListAsync();
        var docs = await _db.ProjectDocs.Where(x => x.ProjectId == id).ToListAsync();
        var invoicePaths = await _db.Receipts.Where(x => x.ProjectId == id && x.InvoiceStoredPath != null)
            .Select(x => x.InvoiceStoredPath!).ToListAsync();
        var fileIds = files.Select(f => f.Id).ToList();
        var docIds = docs.Select(x => x.Id).ToList();
        _db.GcfxParses.RemoveRange(_db.GcfxParses.Where(g =>
            (g.ProjectFileId != null && fileIds.Contains(g.ProjectFileId.Value)) ||
            (g.ProjectDocId != null && docIds.Contains(g.ProjectDocId.Value))));
        _db.ProjectMembers.RemoveRange(_db.ProjectMembers.Where(x => x.ProjectId == id));
        _db.ProjectSeals.RemoveRange(_db.ProjectSeals.Where(x => x.ProjectId == id));
        _db.ProjectContracts.RemoveRange(_db.ProjectContracts.Where(x => x.ProjectId == id));
        _db.ReceiptAllocations.RemoveRange(_db.ReceiptAllocations.Where(x => x.ProjectId == id));
        _db.Receipts.RemoveRange(_db.Receipts.Where(x => x.ProjectId == id));
        _db.ProjectFiles.RemoveRange(files);
        _db.DeliverableSets.RemoveRange(_db.DeliverableSets.Where(x => x.ProjectId == id));
        _db.ProjectDocs.RemoveRange(docs);
        _db.Projects.Remove(p);
        await _db.SaveChangesAsync();
        foreach (var f in files) FileStorage.TryDeletePhysical(f.StoredPath);
        foreach (var d in docs) FileStorage.TryDeletePhysical(d.StoredPath);
        foreach (var ip in invoicePaths) FileStorage.TryDeletePhysical(ip);
        return p;
    }

    /// <summary>整体替换项目团队（角色 + 职责 + 占比）：项目不存在返回 false。</summary>
    public async Task<bool> SetTeamAsync(int id, List<TeamItem> items)
    {
        if (!await VisibleAsync(await _db.Projects.FindAsync(id))) return false;
        _db.ProjectMembers.RemoveRange(_db.ProjectMembers.Where(x => x.ProjectId == id));
        foreach (var it in items)
            _db.ProjectMembers.Add(new ProjectMember { ProjectId = id, MemberId = it.MemberId, Role = it.Role, Duty = string.IsNullOrWhiteSpace(it.Duty) ? null : it.Duty.Trim(), Share = it.Share });
        await _db.SaveChangesAsync();
        return true;
    }

    /// <summary>整体替换项目用章情况（人员 + 用章类型 + 用章角色）：项目不存在返回 false。
    /// 无人员（未选成员且未填姓名）的行直接丢弃；顺序按提交顺序落 Sort。</summary>
    public async Task<bool> SetSealsAsync(int id, List<SealItem> items)
    {
        if (!await VisibleAsync(await _db.Projects.FindAsync(id))) return false;
        _db.ProjectSeals.RemoveRange(_db.ProjectSeals.Where(x => x.ProjectId == id));
        var sort = 0;
        foreach (var it in items)
        {
            var personName = string.IsNullOrWhiteSpace(it.PersonName) ? null : it.PersonName.Trim();
            if (it.MemberId == null && personName == null) continue;
            _db.ProjectSeals.Add(new ProjectSeal
            {
                ProjectId = id,
                MemberId = it.MemberId,
                PersonName = it.MemberId == null ? personName : null,
                SealType = it.SealType,
                Role = it.Role,
                Sort = ++sort
            });
        }
        await _db.SaveChangesAsync();
        return true;
    }
}
