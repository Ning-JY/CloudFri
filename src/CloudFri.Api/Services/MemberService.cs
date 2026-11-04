using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>成员名单维护（控制器只做接参/返回）。</summary>
public class MemberService
{
    private readonly AppDbContext _db;
    public MemberService(AppDbContext db) => _db = db;

    public record MemberReq(string Name, string Gender, string? Phone, int Sort, string? Department = null, string? Remark = null, string? AvatarPath = null);

    public async Task<object> ListAsync(bool includeInactive = false)
    {
        var q = _db.Members.AsQueryable();
        if (!includeInactive) q = q.Where(x => x.IsActive);
        return await q.OrderBy(x => x.Sort).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.Gender, x.Phone, x.Department, x.Remark, x.AvatarPath, x.IsActive, x.Sort })
            .ToListAsync();
    }

    public async Task<Member> CreateAsync(MemberReq req)
    {
        var m = new Member { Name = req.Name, Gender = req.Gender, Phone = req.Phone, Sort = req.Sort, Department = req.Department, Remark = req.Remark, AvatarPath = string.IsNullOrWhiteSpace(req.AvatarPath) ? null : req.AvatarPath };
        _db.Members.Add(m);
        await _db.SaveChangesAsync();
        return m;
    }

    /// <summary>更新成员：不存在返回 null。</summary>
    public async Task<Member?> UpdateAsync(int id, MemberReq req)
    {
        var m = await _db.Members.FindAsync(id);
        if (m == null) return null;
        m.Name = req.Name; m.Gender = req.Gender; m.Phone = req.Phone; m.Sort = req.Sort;
        m.Department = req.Department; m.Remark = req.Remark;
        m.AvatarPath = string.IsNullOrWhiteSpace(req.AvatarPath) ? null : req.AvatarPath;
        await _db.SaveChangesAsync();
        return m;
    }

    /// <summary>停用/启用切换：不存在返回 null。</summary>
    public async Task<Member?> ToggleActiveAsync(int id)
    {
        var m = await _db.Members.FindAsync(id);
        if (m == null) return null;
        m.IsActive = !m.IsActive;
        await _db.SaveChangesAsync();
        return m;
    }

    /// <summary>停用成员：不存在返回 null。</summary>
    public async Task<Member?> DeactivateAsync(int id)
    {
        var m = await _db.Members.FindAsync(id);
        if (m == null) return null;
        m.IsActive = false;
        await _db.SaveChangesAsync();
        return m;
    }
}
