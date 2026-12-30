using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>合同业务：台账、详情聚合、附件存储与项目关联。删除合同时若名下有开票/收款记录则禁删，避免收款记录悬空（修复）。</summary>
public class ContractService
{
    private readonly AppDbContext _db;
    private readonly FileStorage _storage;
    private readonly DataScopeService _scope;
    public ContractService(AppDbContext db, FileStorage storage, DataScopeService scope) { _db = db; _storage = storage; _scope = scope; }

    private async Task<bool> VisibleAsync([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] Contract? c)
        => c != null && (await _scope.CurrentAsync()).CanSee(c.DepartmentId);
    private async Task<bool> VisibleByIdAsync(int id) => await VisibleAsync(await _db.Contracts.FindAsync(id));

    public record ContractReq(string? No, string Name, string Type, string? PartyA,
        decimal? Amount, string? AmountNote, DateOnly? SignDate, string? Status);
    public record LinkReq(int ProjectId, bool IsPrimary);

    public async Task<object> ListAsync(string? q = null, string? type = null, int page = 1, int pageSize = 15)
    {
        var scope = await _scope.CurrentAsync();
        var query = _db.Contracts.AsQueryable();
        if (!scope.All) query = scope.NoDepartment ? query.Where(x => false) : query.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(x => x.Name.Contains(q) || x.No.Contains(q) || (x.PartyA != null && x.PartyA.Contains(q)));
        if (!string.IsNullOrEmpty(type)) query = query.Where(x => x.Type == type);

        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100000);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.SignDate).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new
            {
                c.Id, c.No, c.Name, c.Type, c.PartyA, c.Amount, c.AmountNote, c.SignDate, c.Status, c.CreatedBy, c.CreatedAt,
                FileCount = _db.ContractFiles.Count(f => f.ContractId == c.Id),
                ProjectCount = _db.ProjectContracts.Count(pc => pc.ContractId == c.Id),
                Projects = _db.ProjectContracts.Where(pc => pc.ContractId == c.Id)
                    .Join(_db.Projects, pc => pc.ProjectId, p => p.Id, (pc, p) => p.Name).ToList()
            }).ToListAsync();
        return new { rows, total };
    }

    /// <summary>合同详情：基本信息 + 附件 + 全部关联项目 + 该合同名下的收款；不存在返回 null。</summary>
    public async Task<object?> DetailAsync(int id)
    {
        var c = await _db.Contracts.FindAsync(id);
        if (!await VisibleAsync(c)) return null;

        var files = await _db.ContractFiles.Where(f => f.ContractId == id)
            .OrderByDescending(f => f.UploadedAt)
            .Select(f => new { f.Id, f.FileName, f.SizeBytes, f.UploadedBy, f.UploadedAt }).ToListAsync();

        var projects = await (from pc in _db.ProjectContracts
                              join p in _db.Projects on pc.ProjectId equals p.Id
                              where pc.ContractId == id
                              orderby pc.IsPrimary descending
                              select new
                              {
                                  p.Id, p.Code, p.Name, p.Client, p.BizType, p.Status, p.Fee,
                                  pc.IsPrimary,
                                  ReceivedTotal = (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id where a.ProjectId == p.Id && r.IsReceived select (decimal?)a.Amount).Sum() ?? 0,
                                  ContractReceived = (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id where a.ProjectId == p.Id && r.ContractId == id && r.IsReceived select (decimal?)a.Amount).Sum() ?? 0,
                                  ContractInvoiced = (from a in _db.ReceiptAllocations join r in _db.Receipts on a.ReceiptId equals r.Id where a.ProjectId == p.Id && r.ContractId == id select (decimal?)a.Amount).Sum() ?? 0
                              }).ToListAsync();

        var receipts = await (from r in _db.Receipts
                              join p in _db.Projects on r.ProjectId equals p.Id
                              where r.ContractId == id
                              orderby r.Date
                              select new { r.Id, r.ProjectId, ProjectCode = p.Code, ProjectName = p.Name, r.Date, r.Amount, r.Method, r.Handler, r.Note, r.InvoiceNo, r.InvoiceFileName, r.IsReceived, r.ReceivedDate }).ToListAsync();

        return new
        {
            Contract = new { c.Id, c.No, c.Name, c.Type, c.PartyA, c.Amount, c.AmountNote, c.SignDate, c.Status, c.CreatedAt, c.CreatedBy },
            Files = files,
            Projects = projects,
            Receipts = receipts,
            ReceivedTotal = receipts.Where(r => r.IsReceived).Sum(r => r.Amount),
            InvoicedTotal = receipts.Sum(r => r.Amount)
        };
    }

    /// <summary>
    /// 新建合同：编号手填时查重；留空时按 HT-年份-三位序号 自动生成
    /// （年份取签订日期，无签订日期取当前年；序号为该前缀下最大序号 + 1，撞号重试）。
    /// </summary>
    public async Task<(Contract? Contract, string? Error)> CreateAsync(ContractReq req, string createdBy)
    {
        var no = req.No?.Trim();
        if (!string.IsNullOrEmpty(no) && await _db.Contracts.AnyAsync(x => x.No == no))
            return (null, "合同编号已存在");
        var departmentId = await _scope.PrimaryDepartmentOfUserAsync(_scope.CurrentUserId);
        var autoPrefix = $"HT-{req.SignDate?.Year ?? DateTime.Now.Year}-";
        for (var attempt = 0; ; attempt++)
        {
            if (string.IsNullOrEmpty(no))
            {
                var maxNo = await _db.Contracts.Where(x => x.No.StartsWith(autoPrefix))
                    .OrderByDescending(x => x.No).Select(x => x.No).FirstOrDefaultAsync();
                var seq = maxNo != null && int.TryParse(maxNo.AsSpan(autoPrefix.Length), out var n) ? n + 1 : 1;
                no = autoPrefix + seq.ToString("D3");
            }
            var c = new Contract
            {
                No = no, Name = req.Name, Type = req.Type, PartyA = req.PartyA,
                Amount = req.Amount, AmountNote = req.AmountNote, SignDate = req.SignDate, Status = req.Status,
                DepartmentId = departmentId,
                CreatedBy = createdBy
            };
            _db.Contracts.Add(c);
            try
            {
                await _db.SaveChangesAsync();
                return (c, null);
            }
            catch (DbUpdateException) when (attempt < 4 && string.IsNullOrEmpty(req.No?.Trim()))
            {
                // 自动取号与落库非原子，并发新建撞唯一索引时重新取号
                _db.Entry(c).State = EntityState.Detached;
                no = null;
            }
        }
    }

    /// <summary>更新合同：不存在返回 (null, null)；编号为空或与其他合同重复时返回错误。</summary>
    public async Task<(Contract? Contract, string? Error)> UpdateAsync(int id, ContractReq req)
    {
        var c = await _db.Contracts.FindAsync(id);
        if (!await VisibleAsync(c)) return (null, null);
        var no = req.No?.Trim();
        if (string.IsNullOrEmpty(no)) return (null, "合同编号不能为空");
        if (await _db.Contracts.AnyAsync(x => x.No == no && x.Id != id))
            return (null, "合同编号已存在");
        c.No = no; c.Name = req.Name; c.Type = req.Type; c.PartyA = req.PartyA;
        c.Amount = req.Amount; c.AmountNote = req.AmountNote; c.SignDate = req.SignDate; c.Status = req.Status;
        await _db.SaveChangesAsync();
        return (c, null);
    }

    /// <summary>
    /// 删除合同：不存在返回 (null, null)；名下已有开票/收款记录时禁删并返回提示（修复：原先直接删，
    /// 收款记录的 ContractId 悬空成孤儿）。附件物理文件随删。
    /// </summary>
    public async Task<(Contract? Contract, string? Error)> DeleteAsync(int id)
    {
        var c = await _db.Contracts.FindAsync(id);
        if (!await VisibleAsync(c)) return (null, null);
        var receiptCount = await _db.Receipts.CountAsync(x => x.ContractId == id);
        if (receiptCount > 0)
            return (null, $"该合同名下有 {receiptCount} 条开票/收款记录，不能删除；请先删除这些记录或改挂到其他合同");
        var files = await _db.ContractFiles.Where(x => x.ContractId == id).ToListAsync();
        foreach (var f in files) FileStorage.TryDeletePhysical(f.StoredPath);
        _db.ContractFiles.RemoveRange(files);
        _db.ProjectContracts.RemoveRange(_db.ProjectContracts.Where(x => x.ContractId == id));
        _db.Contracts.Remove(c);
        await _db.SaveChangesAsync();
        return (c, null);
    }

    // ---------- 合同文件（扫描件/电子版） ----------

    public async Task<object> FilesAsync(int id)
    {
        if (!await VisibleByIdAsync(id)) return new List<object>();
        return await _db.ContractFiles.Where(f => f.ContractId == id)
            .OrderByDescending(f => f.UploadedAt)
            .Select(f => new { f.Id, f.FileName, f.SizeBytes, f.UploadedBy, f.UploadedAt }).ToListAsync();
    }

    /// <summary>保存合同附件到存储区并落库：合同不存在返回 null。</summary>
    public async Task<ContractFile?> SaveFileAsync(int id, string fileName, Stream content, long size, string uploadedBy)
    {
        if (!await VisibleByIdAsync(id)) return null;
        var stored = await _storage.SaveAsync(content, fileName, "contracts", id.ToString());
        var cf = new ContractFile
        {
            ContractId = id, FileName = fileName, StoredPath = stored,
            SizeBytes = size, UploadedBy = uploadedBy
        };
        _db.ContractFiles.Add(cf);
        await _db.SaveChangesAsync();
        return cf;
    }

    /// <summary>取附件记录（供下载）：不存在返回 null。</summary>
    public async Task<ContractFile?> GetFileAsync(int id, int fileId)
        => await VisibleByIdAsync(id)
            ? await _db.ContractFiles.FirstOrDefaultAsync(x => x.Id == fileId && x.ContractId == id)
            : null;

    /// <summary>删除附件（记录 + 物理文件）：不存在返回 null。</summary>
    public async Task<ContractFile?> DeleteFileAsync(int id, int fileId)
    {
        var f = await GetFileAsync(id, fileId);
        if (f == null) return null;
        FileStorage.TryDeletePhysical(f.StoredPath);
        _db.ContractFiles.Remove(f);
        await _db.SaveChangesAsync();
        return f;
    }

    // ---------- 项目关联 ----------

    /// <summary>关联项目：合同或项目不存在返回 (false, null, true)；已关联返回错误信息。</summary>
    public async Task<(bool Linked, string? Error, bool Missing)> LinkAsync(int id, LinkReq req)
    {
        if (!await VisibleByIdAsync(id)) return (false, null, true);
        var scope = await _scope.CurrentAsync();
        var proj = await _db.Projects.FindAsync(req.ProjectId);
        if (proj == null || !scope.CanSee(proj.DepartmentId)) return (false, null, true);
        if (await _db.ProjectContracts.AnyAsync(x => x.ContractId == id && x.ProjectId == req.ProjectId))
            return (false, "已关联该项目", false);
        _db.ProjectContracts.Add(new ProjectContract { ContractId = id, ProjectId = req.ProjectId, IsPrimary = req.IsPrimary });
        await _db.SaveChangesAsync();
        return (true, null, false);
    }

    /// <summary>取消关联：不存在返回 false。</summary>
    public async Task<bool> UnlinkAsync(int id, int projectId)
    {
        if (!await VisibleByIdAsync(id)) return false;
        var pc = await _db.ProjectContracts.FirstOrDefaultAsync(x => x.ContractId == id && x.ProjectId == projectId);
        if (pc == null) return false;
        _db.ProjectContracts.Remove(pc);
        await _db.SaveChangesAsync();
        return true;
    }
}
