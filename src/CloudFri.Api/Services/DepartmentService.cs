using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>部门维护（两级）：一级部门（如公司）下挂二级部门，最多两级；成员-部门多对多的部门一侧。</summary>
public class DepartmentService
{
    private readonly AppDbContext _db;
    public DepartmentService(AppDbContext db) => _db = db;

    /// <summary>ParentId 为空 = 一级部门；非空 = 该一级部门下的二级部门。</summary>
    public record DepartmentReq(string Name, int Sort, int? ParentId = null);

    /// <summary>部门列表（带层级与成员数）。includeInactive=false 时只返回启用部门（供成员表单选择）。
    /// 排序：一级部门在前、其二级部门紧随其后（前端树形展示与下拉分组共用）。</summary>
    public async Task<object> ListAsync(bool includeInactive = false)
    {
        var q = _db.Departments.AsQueryable();
        if (!includeInactive) q = q.Where(x => x.IsActive);
        var depts = await q.OrderBy(x => x.Sort).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.Sort, x.IsActive, x.ParentId }).ToListAsync();
        var counts = await _db.MemberDepartments
            .Join(_db.Members.Where(m => m.IsActive), md => md.MemberId, m => m.Id, (md, m) => md)
            .GroupBy(md => md.DepartmentId).Select(g => new { DepartmentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DepartmentId, x => x.Count);
        var byId = depts.ToDictionary(d => d.Id);
        // 树形排序：一级按 Sort，二级紧跟父级；父级被过滤掉（停用）时二级按一级位置排
        var ordered = depts
            .OrderBy(d => d.ParentId is int pid && byId.TryGetValue(pid, out var par) ? par.Sort : d.Sort)
            .ThenBy(d => d.ParentId == null ? 0 : 1)
            .ThenBy(d => d.Sort).ThenBy(d => d.Id);
        return ordered.Select(d => new
        {
            d.Id, d.Name, d.Sort, d.IsActive, d.ParentId,
            Level = d.ParentId == null ? 1 : 2,
            ParentName = d.ParentId is int pid && byId.TryGetValue(pid, out var par) ? par.Name : null,
            MemberCount = counts.TryGetValue(d.Id, out var c) ? c : 0
        }).ToList();
    }

    /// <summary>校验父级：父级须存在且为一级部门（限制最多两级）；编辑时不能挂到自己或自己的子部门下。</summary>
    private async Task<string?> ValidateParentAsync(int? selfId, int? parentId)
    {
        if (parentId == null) return null;
        if (selfId == parentId) return "上级部门不能是自己";
        var parent = await _db.Departments.FindAsync(parentId.Value);
        if (parent == null) return "上级部门不存在";
        if (parent.ParentId != null) return "部门最多两级，上级部门须为一级部门";
        if (selfId is int sid && await _db.Departments.AnyAsync(x => x.ParentId == sid))
            return "该部门下已有二级部门，不能再挂到其他部门下";
        return null;
    }

    /// <summary>新建部门：重名（与现有部门同名）返回错误信息。</summary>
    public async Task<(Department? Dept, string? Error)> CreateAsync(DepartmentReq req)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "部门名称不能为空");
        if (await _db.Departments.AnyAsync(x => x.Name == name)) return (null, "已有同名部门");
        var err = await ValidateParentAsync(null, req.ParentId);
        if (err != null) return (null, err);
        var d = new Department { Name = name, Sort = req.Sort, ParentId = req.ParentId };
        _db.Departments.Add(d);
        await _db.SaveChangesAsync();
        return (d, null);
    }

    /// <summary>编辑部门（名称/排序/上级）：不存在返回 (null, null)，重名或层级不合法返回错误信息。</summary>
    public async Task<(Department? Dept, string? Error)> UpdateAsync(int id, DepartmentReq req)
    {
        var d = await _db.Departments.FindAsync(id);
        if (d == null) return (null, null);
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "部门名称不能为空");
        if (await _db.Departments.AnyAsync(x => x.Id != id && x.Name == name)) return (null, "已有同名部门");
        var err = await ValidateParentAsync(id, req.ParentId);
        if (err != null) return (null, err);
        d.Name = name; d.Sort = req.Sort; d.ParentId = req.ParentId;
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
