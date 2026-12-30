using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>投标台账：列表/详情/增删改、投标文件（招标文件/商务部分/技术部分）、中标一键生成项目。
/// 不存我方报价（用户定：容易泄露）。</summary>
public class BidService
{
    private readonly AppDbContext _db;
    private readonly FileStorage _storage;
    private readonly ProjectService _projects;
    private readonly DataScopeService _scope;

    public BidService(AppDbContext db, FileStorage storage, ProjectService projects, DataScopeService scope)
    { _db = db; _storage = storage; _projects = projects; _scope = scope; }

    private async Task<bool> VisibleAsync([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] Bid? b)
        => b != null && (await _scope.CurrentAsync()).CanSee(b.DepartmentId);

    public record BidReq(string Name, string Client, string? Agency, string? Deadline, string? OpenDate,
        decimal? LimitAmount, decimal? Deposit, decimal? WinAmount, string Status, int? OwnerMemberId, string? Note);

    public async Task<object> ListAsync(string? q, string? status, int? year, int? ownerId, int page, int pageSize)
    {
        var scope = await _scope.CurrentAsync();
        var query = _db.Bids.AsQueryable();
        if (!scope.All) query = scope.NoDepartment ? query.Where(x => false) : query.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        var visibleQuery = query; // 汇总口径：可见范围内全部投标（不受搜索筛选影响，与原口径一致）
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(b => b.Name.Contains(q) || b.Client.Contains(q) || (b.Agency != null && b.Agency.Contains(q)));
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(b => b.Status == status);
        if (year != null) query = query.Where(b => (b.Deadline != null && b.Deadline.Value.Year == year) || (b.Deadline == null && b.CreatedAt.Year == year));
        if (ownerId != null) query = query.Where(b => b.OwnerMemberId == ownerId);
        var total = await query.CountAsync();
        var rows = await (from b in query
                          join m in _db.Members on b.OwnerMemberId equals m.Id into mj
                          from m in mj.DefaultIfEmpty()
                          orderby b.Deadline == null, b.Deadline, b.Id descending
                          select new
                          {
                              b.Id, b.Name, b.Client, b.Agency, b.Deadline, b.OpenDate,
                              b.LimitAmount, b.Deposit, b.WinAmount, b.Status, b.OwnerMemberId,
                              OwnerName = m != null ? m.Name : null,
                              b.ProjectId,
                              FileCount = _db.BidFiles.Count(f => f.BidId == b.Id)
                          }).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var all = await visibleQuery.ToListAsync();
        var won = all.Count(b => b.Status == "已中标");
        var decided = all.Count(b => b.Status == "已中标" || b.Status == "未中标");
        return new
        {
            rows, total,
            summary = new
            {
                total = all.Count,
                won,
                winRate = decided > 0 ? Math.Round((decimal)won / decided * 100, 1) : (decimal?)null,
                winAmount = all.Where(b => b.Status == "已中标").Sum(b => b.WinAmount ?? 0)
            }
        };
    }

    public async Task<object?> DetailAsync(int id)
    {
        var b = await _db.Bids.FindAsync(id);
        if (!await VisibleAsync(b)) return null;
        var ownerName = b.OwnerMemberId == null ? null
            : await _db.Members.Where(m => m.Id == b.OwnerMemberId).Select(m => m.Name).FirstOrDefaultAsync();
        var files = await _db.BidFiles.Where(f => f.BidId == id).OrderBy(f => f.Id)
            .Select(f => new { f.Id, f.Category, f.FileName, f.SizeBytes, f.UploadedBy, f.UploadedAt }).ToListAsync();
        string? projectCode = null;
        if (b.ProjectId != null)
            projectCode = await _db.Projects.Where(p => p.Id == b.ProjectId).Select(p => p.Code).FirstOrDefaultAsync();
        return new
        {
            b.Id, b.Name, b.Client, b.Agency, b.Deadline, b.OpenDate, b.LimitAmount, b.Deposit,
            b.WinAmount, b.Status, b.OwnerMemberId, OwnerName = ownerName, b.Note, b.ProjectId,
            ProjectCode = projectCode, b.CreatedBy, b.CreatedAt, files
        };
    }

    private static string? Validate(BidReq req)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return "请填写项目名称";
        if (string.IsNullOrWhiteSpace(req.Client)) return "请填写招标人";
        return null;
    }

    private static DateTime? ParseDt(string? s)
        => DateTime.TryParse(s, out var d) ? d : null;

    private static void Apply(Bid b, BidReq req)
    {
        b.Name = req.Name.Trim(); b.Client = req.Client.Trim(); b.Agency = req.Agency;
        b.Deadline = ParseDt(req.Deadline); b.OpenDate = ParseDt(req.OpenDate);
        b.LimitAmount = req.LimitAmount; b.Deposit = req.Deposit; b.WinAmount = req.WinAmount;
        b.Status = req.Status; b.OwnerMemberId = req.OwnerMemberId; b.Note = req.Note;
        b.UpdatedAt = DateTime.Now;
    }

    public async Task<(Bid? Bid, string? Error)> CreateAsync(BidReq req, string createdBy)
    {
        var err = Validate(req); if (err != null) return (null, err);
        var b = new Bid
        {
            CreatedBy = createdBy,
            DepartmentId = await _scope.PrimaryDepartmentOfUserAsync(_scope.CurrentUserId)
                ?? await _scope.PrimaryDepartmentOfMemberAsync(req.OwnerMemberId)
        };
        Apply(b, req);
        _db.Bids.Add(b);
        await _db.SaveChangesAsync();
        return (b, null);
    }

    public async Task<(Bid? Bid, string? Error)> UpdateAsync(int id, BidReq req)
    {
        var err = Validate(req); if (err != null) return (null, err);
        var b = await _db.Bids.FindAsync(id);
        if (!await VisibleAsync(b)) return (null, null);
        Apply(b, req);
        b.DepartmentId ??= await _scope.PrimaryDepartmentOfMemberAsync(req.OwnerMemberId);
        await _db.SaveChangesAsync();
        return (b, null);
    }

    public async Task<(Bid? Bid, string? Error)> DeleteAsync(int id)
    {
        var b = await _db.Bids.FindAsync(id);
        if (!await VisibleAsync(b)) return (null, null);
        var files = await _db.BidFiles.Where(f => f.BidId == id).ToListAsync();
        foreach (var f in files) FileStorage.TryDeletePhysical(f.StoredPath);
        _db.BidFiles.RemoveRange(files);
        _db.Bids.Remove(b);
        await _db.SaveChangesAsync();
        return (b, null);
    }

    // ---------- 投标文件 ----------
    public static readonly string[] Categories = { "招标文件", "商务部分", "技术部分", "中标通知书" };

    public async Task<(BidFile? File, string? Error)> UploadAsync(int bidId, string category, IFormFile file, string uploadedBy)
    {
        if (!Categories.Contains(category)) return (null, "文件类别不正确");
        if (!await VisibleAsync(await _db.Bids.FindAsync(bidId))) return (null, "投标记录不存在");
        var stored = await _storage.SaveAsync(file.OpenReadStream(), file.FileName, "bids", bidId.ToString());
        var bf = new BidFile
        {
            BidId = bidId, Category = category, FileName = file.FileName,
            StoredPath = stored, SizeBytes = file.Length, UploadedBy = uploadedBy
        };
        _db.BidFiles.Add(bf);
        await _db.SaveChangesAsync();
        return (bf, null);
    }

    public async Task<BidFile?> GetFileAsync(int bidId, int fileId)
        => await VisibleAsync(await _db.Bids.FindAsync(bidId))
            ? await _db.BidFiles.FirstOrDefaultAsync(f => f.Id == fileId && f.BidId == bidId)
            : null;

    public async Task<bool> DeleteFileAsync(int bidId, int fileId)
    {
        var f = await GetFileAsync(bidId, fileId);
        if (f == null) return false;
        FileStorage.TryDeletePhysical(f.StoredPath);
        _db.BidFiles.Remove(f);
        await _db.SaveChangesAsync();
        return true;
    }

    // ---------- 中标一键生成项目 ----------
    public record GenerateProjectReq(string BizType, string? ProfessionalType);

    public async Task<(int? ProjectId, string? Code, string? Error)> GenerateProjectAsync(int bidId, GenerateProjectReq req, string createdBy)
    {
        var b = await _db.Bids.FindAsync(bidId);
        if (!await VisibleAsync(b)) return (null, null, "投标记录不存在");
        if (b.Status != "已中标") return (null, null, "只有已中标的投标才能生成项目");
        if (b.ProjectId != null) return (null, null, "已生成过项目，不能重复生成");
        var (p, error) = await _projects.CreateAsync(new ProjectService.ProjectReq(
            b.Name, b.Client, null, null, req.BizType, null, "编制中", b.OwnerMemberId,
            DateOnly.FromDateTime(DateTime.Now), null, null, null,
            null, null, b.WinAmount ?? 0, b.Note, null, req.ProfessionalType, null), createdBy, b.DepartmentId);
        if (error != null || p == null) return (null, null, error ?? "生成项目失败");
        b.ProjectId = p.Id;
        b.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return (p.Id, p.Code, null);
    }
}
