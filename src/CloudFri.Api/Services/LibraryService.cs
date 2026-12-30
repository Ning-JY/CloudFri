using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>资料库业务：规范/图集/模板等公共资料的归档与维护（控制器只做接参/返回）。</summary>
public class LibraryService
{
    private readonly AppDbContext _db;
    private readonly FileStorage _storage;
    private readonly DataScopeService _scope;
    public LibraryService(AppDbContext db, FileStorage storage, DataScopeService scope) { _db = db; _storage = storage; _scope = scope; }

    private async Task<bool> VisibleAsync([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] LibraryDoc? d)
        => d != null && (await _scope.CurrentAsync()).CanSee(d.DepartmentId);

    public record LibReq(string Name, string Category, string? Description, bool IsPinned);

    public async Task<object> ListAsync(string? category = null, string? q = null, int page = 1, int pageSize = 15)
    {
        var scope = await _scope.CurrentAsync();
        var query = _db.LibraryDocs.AsQueryable();
        if (!scope.All) query = scope.NoDepartment ? query.Where(x => false) : query.Where(x => x.DepartmentId == null || scope.DeptIds.Contains(x.DepartmentId.Value));
        if (!string.IsNullOrEmpty(category)) query = query.Where(x => x.Category == category);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.Name.Contains(q));
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100000);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.IsPinned).ThenByDescending(x => x.UploadedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.Name, x.Category, x.Format, x.SizeBytes, x.UploadedBy, x.UploadedAt, x.IsPinned, x.Description })
            .ToListAsync();
        return new { rows, total };
    }

    /// <summary>编辑资料信息（改名/改分类/描述/置顶），文件本身不变：不存在返回 null。</summary>
    public async Task<LibraryDoc?> UpdateAsync(int id, LibReq req)
    {
        var d = await _db.LibraryDocs.FindAsync(id);
        if (!await VisibleAsync(d)) return null;
        d.Name = req.Name; d.Category = req.Category;
        d.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description;
        d.IsPinned = req.IsPinned;
        await _db.SaveChangesAsync();
        return d;
    }

    /// <summary>上传资料到存储区并落库。</summary>
    public async Task<LibraryDoc> UploadAsync(string category, string? name, string fileName, Stream content, long size, string userName)
    {
        var stored = await _storage.SaveAsync(content, fileName, "library");
        var doc = new LibraryDoc
        {
            Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(fileName) : name,
            Category = category,
            Format = Path.GetExtension(fileName).TrimStart('.').ToUpperInvariant(),
            StoredPath = stored, SizeBytes = size,
            DepartmentId = await _scope.PrimaryDepartmentOfUserAsync(_scope.CurrentUserId),
            UploadedBy = userName
        };
        _db.LibraryDocs.Add(doc);
        await _db.SaveChangesAsync();
        return doc;
    }

    /// <summary>取资料记录（供下载）：不存在返回 null。</summary>
    public async Task<LibraryDoc?> GetAsync(int id)
    {
        var d = await _db.LibraryDocs.FindAsync(id);
        return await VisibleAsync(d) ? d : null;
    }

    /// <summary>删除资料（记录 + 物理文件）：不存在返回 null。</summary>
    public async Task<LibraryDoc?> DeleteAsync(int id)
    {
        var d = await _db.LibraryDocs.FindAsync(id);
        if (!await VisibleAsync(d)) return null;
        _db.LibraryDocs.Remove(d);
        await _db.SaveChangesAsync();
        FileStorage.TryDeletePhysical(d.StoredPath);
        return d;
    }
}
