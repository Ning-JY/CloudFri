using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>部门维护：成员-部门多对多的部门一侧（控制器只做接参/返回）。</summary>
public class DepartmentService
{
    private readonly AppDbContext _db;
    public DepartmentService(AppDbContext db) => _db = db;

    public record DepartmentReq(string Name, int Sort);

    /// <summary>部门列表（带成员数：在职成员中挂了该部门的人数）。includeInactive=false 时只返回启用部门（供成员表单选择）。</summary>
    public async Task<object> ListAsync(bool includeInactive = false)
    {
        var q = _db.Departments.AsQueryable();
        if (!includeInactive) q = q.Where(x => x.IsActive);
        var depts = await q.OrderBy(x => x.Sort).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.Sort, x.IsActive }).ToListAsync();
        var counts = await _db.MemberDepartments
            .Join(_db.Members.Where(m => m.IsActive), md => md.MemberId, m => m.Id, (md, m) => md)
            .GroupBy(md => md.DepartmentId).Select(g => new { DepartmentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DepartmentId, x => x.Count);
        return depts.Select(d => new
        {
            d.Id, d.Name, d.Sort, d.IsActive,
            MemberCount = counts.TryGetValue(d.Id, out var c) ? c : 0
        }).ToList();
    }

    /// <summary>新建部门：重名（与现有部门同名）返回错误信息。</summary>
    public async Task<(Department? Dept, string? Error)> CreateAsync(DepartmentReq req)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "部门名称不能为空");
        if (await _db.Departments.AnyAsync(x => x.Name == name)) return (null, "已有同名部门");
        var d = new Department { Name = name, Sort = req.Sort };
        _db.Departments.Add(d);
        await _db.SaveChangesAsync();
        return (d, null);
    }

    /// <summary>编辑部门（名称/排序）：不存在返回 (null, null)，重名返回错误信息。</summary>
    public async Task<(Department? Dept, string? Error)> UpdateAsync(int id, DepartmentReq req)
    {
        var d = await _db.Departments.FindAsync(id);
        if (d == null) return (null, null);
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "部门名称不能为空");
        if (await _db.Departments.AnyAsync(x => x.Id != id && x.Name == name)) return (null, "已有同名部门");
        d.Name = name; d.Sort = req.Sort;
        await _db.SaveChangesAsync();
        return (d, null);
    }

    /// <summary>停用/启用切换：不存在返回 null。停用不解除成员关联，只是不能再被新选。</summary>
    public async Task<Department?> ToggleActiveAsync(int id)
    {
        var d = await _db.Departments.FindAsync(id);
        if (d == null) return null;
        d.IsActive = !d.IsActive;
        await _db.SaveChangesAsync();
        return d;
    }
}
