using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>成员名单维护（控制器只做接参/返回）。部门为多对多：DepartmentIds 为所属部门集合，PrimaryDepartmentId 为主部门（须在集合内）。</summary>
public class MemberService
{
    private readonly AppDbContext _db;
    public MemberService(AppDbContext db) => _db = db;

    public record MemberReq(string Name, string Gender, string? Phone, int Sort, string? Remark = null, string? AvatarPath = null, int[]? DepartmentIds = null, int? PrimaryDepartmentId = null, string? Title = null);

    private record DeptInfo(int Id, string Name, bool IsActive, bool IsPrimary, int Sort, int? ParentId = null, string? ParentName = null);

    /// <summary>成员→部门明细映射：每名成员的部门列表（主部门排第一，其余按部门排序）。</summary>
    private async Task<Dictionary<int, List<DeptInfo>>> DeptMapAsync(IEnumerable<int> memberIds)
    {
        var ids = memberIds.ToList();
        var rows = await _db.MemberDepartments.Where(x => ids.Contains(x.MemberId))
            .Join(_db.Departments, md => md.DepartmentId, d => d.Id,
                (md, d) => new { md.MemberId, Info = new DeptInfo(d.Id, d.Name, d.IsActive, md.IsPrimary, d.Sort, d.ParentId, null) })
            .ToListAsync();
        // 补上级部门名（人员详情展示「公司 / 部门」用）
        var parentIds = rows.Where(x => x.Info.ParentId != null).Select(x => x.Info.ParentId!.Value).Distinct().ToList();
        if (parentIds.Count > 0)
        {
            var parentNames = await _db.Departments.Where(d => parentIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, d => d.Name);
            rows = rows.Select(x => x.Info.ParentId is int pid && parentNames.TryGetValue(pid, out var pn)
                ? new { x.MemberId, Info = x.Info with { ParentName = pn } } : x).ToList();
        }
        return rows.GroupBy(x => x.MemberId).ToDictionary(g => g.Key, g => g
            .OrderByDescending(x => x.Info.IsPrimary).ThenBy(x => x.Info.Sort).ThenBy(x => x.Info.Id)
            .Select(x => x.Info).ToList());
    }

    public async Task<object> ListAsync(bool includeInactive = false)
    {
        var q = _db.Members.AsQueryable();
        if (!includeInactive) q = q.Where(x => x.IsActive);
        var members = await q.OrderBy(x => x.Sort).ThenBy(x => x.Id).ToListAsync();
        var map = await DeptMapAsync(members.Select(x => x.Id));
        return members.Select(x =>
        {
            var depts = map.TryGetValue(x.Id, out var list) ? list : new List<DeptInfo>();
            return new
            {
                x.Id, x.Name, x.Gender, x.Title, x.Phone, x.Remark, x.AvatarPath, x.IsActive, x.Sort,
                Departments = depts.Select(d => new { d.Id, d.Name, d.IsActive, d.IsPrimary, d.ParentId, d.ParentName }).ToList(),
                Department = depts.FirstOrDefault(d => d.IsPrimary)?.Name
            };
        }).ToList();
    }

    /// <summary>同步成员的部门关联：集合外的旧关联删除；主部门不在集合内时取集合第一个；集合为空则无部门。</summary>
    private async Task SyncDepartmentsAsync(int memberId, int[]? departmentIds, int? primaryDepartmentId)
    {
        var ids = (departmentIds ?? Array.Empty<int>()).Distinct().ToList();
        if (ids.Count > 0)
        {
            var existing = await _db.Departments.Where(d => ids.Contains(d.Id)).Select(d => d.Id).ToListAsync();
            ids = ids.Where(existing.Contains).ToList();
        }
        int? primary = ids.Count == 0 ? null
            : primaryDepartmentId is int p && ids.Contains(p) ? p : ids[0];
        var old = await _db.MemberDepartments.Where(x => x.MemberId == memberId).ToListAsync();
        _db.MemberDepartments.RemoveRange(old);
        foreach (var did in ids)
            _db.MemberDepartments.Add(new MemberDepartment { MemberId = memberId, DepartmentId = did, IsPrimary = did == primary });
    }

    public async Task<Member> CreateAsync(MemberReq req)
    {
        var m = new Member { Name = req.Name, Gender = req.Gender, Title = string.IsNullOrWhiteSpace(req.Title) ? null : req.Title.Trim(), Phone = req.Phone, Sort = req.Sort, Remark = req.Remark, AvatarPath = string.IsNullOrWhiteSpace(req.AvatarPath) ? null : req.AvatarPath };
        _db.Members.Add(m);
        await _db.SaveChangesAsync();
        await SyncDepartmentsAsync(m.Id, req.DepartmentIds, req.PrimaryDepartmentId);
        await _db.SaveChangesAsync();
        return m;
    }

    /// <summary>更新成员：不存在返回 null。</summary>
    public async Task<Member?> UpdateAsync(int id, MemberReq req)
    {
        var m = await _db.Members.FindAsync(id);
        if (m == null) return null;
        m.Name = req.Name; m.Gender = req.Gender; m.Phone = req.Phone; m.Sort = req.Sort;
        m.Title = string.IsNullOrWhiteSpace(req.Title) ? null : req.Title.Trim();
        m.Remark = req.Remark;
        m.AvatarPath = string.IsNullOrWhiteSpace(req.AvatarPath) ? null : req.AvatarPath;
        await SyncDepartmentsAsync(id, req.DepartmentIds, req.PrimaryDepartmentId);
        await _db.SaveChangesAsync();
        return m;
    }

    /// <summary>人员详情：基本信息 + 部门（含上级）+ 关联账号与角色；不存在返回 null。证件走 MemberCertService。</summary>
    public async Task<object?> DetailAsync(int id)
    {
        var m = await _db.Members.FindAsync(id);
        if (m == null) return null;
        var map = await DeptMapAsync(new[] { id });
        var depts = map.TryGetValue(id, out var list) ? list : new List<DeptInfo>();
        var user = await _db.Users.Where(u => u.MemberId == id).OrderBy(u => u.Id).FirstOrDefaultAsync();
        object? account = null;
        if (user != null)
        {
            var roleNames = await _db.UserRoles.Where(x => x.UserId == user.Id)
                .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { r.Name, r.Sort })
                .OrderBy(x => x.Sort).Select(x => x.Name).ToListAsync();
            account = new
            {
                user.Id, user.UserName, user.DisplayName, user.IsActive,
                Roles = roleNames, user.LastLoginAt, user.LastLoginIp, user.CreatedAt
            };
        }
        return new
        {
            m.Id, m.Name, m.Gender, m.Title, m.Phone, m.Remark, m.AvatarPath, m.IsActive, m.Sort, m.CreatedAt,
            Departments = depts.Select(d => new { d.Id, d.Name, d.IsActive, d.IsPrimary, d.ParentId, d.ParentName }).ToList(),
            Department = depts.FirstOrDefault(d => d.IsPrimary)?.Name,
            Account = account
        };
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
