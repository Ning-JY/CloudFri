using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>角色权限管理：角色增删改、权限码勾选、用户角色分配（控制器只做接参/返回）。</summary>
public class RoleService
{
    private readonly AppDbContext _db;
    private readonly PermissionService _perm;
    public RoleService(AppDbContext db, PermissionService perm) { _db = db; _perm = perm; }

    /// <summary>DataScope：1=全部，2=本部门及下级，3=本部门；不传保持原值（新建默认本部门）。</summary>
    public record RoleReq(string Name, string? Remark, int Sort, string[]? Permissions, int? DataScope = null);

    /// <summary>权限码目录（前端勾选树）：按分组返回。</summary>
    public object Catalog() => Permissions.All
        .GroupBy(x => x.Group)
        .Select(g => new { group = g.Key, items = g.Select(x => new { code = x.Code, name = x.Name }).ToList() })
        .ToList();

    /// <summary>角色列表（带权限码与在用用户数）。</summary>
    public async Task<object> ListAsync()
    {
        var roles = await _db.Roles.OrderBy(x => x.Sort).ThenBy(x => x.Id).ToListAsync();
        var perms = await _db.RolePermissions.ToListAsync();
        var userCounts = await _db.UserRoles.GroupBy(x => x.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count);
        return roles.Select(r => new
        {
            r.Id, r.Name, r.Code, r.IsSystem, r.Sort, r.Remark,
            DataScope = r.IsSystem ? 1 : (r.DataScope ?? 3),
            Permissions = r.IsSystem ? Permissions.AllCodes
                : perms.Where(p => p.RoleId == r.Id).Select(p => p.Permission).ToArray(),
            UserCount = userCounts.TryGetValue(r.Id, out var c) ? c : 0
        }).ToList();
    }

    public async Task<(Role? Role, string? Error)> CreateAsync(RoleReq req)
    {
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "角色名称不能为空");
        if (await _db.Roles.AnyAsync(x => x.Name == name)) return (null, "已有同名角色");
        var role = new Role
        {
            Name = name, Remark = req.Remark?.Trim(), Sort = req.Sort == 0 ? 99 : req.Sort,
            DataScope = req.DataScope is >= 1 and <= 3 ? req.DataScope : 3
        };
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        await ReplacePermissionsAsync(role.Id, req.Permissions);
        return (role, null);
    }

    /// <summary>编辑角色（名称/备注/排序/权限码）。超级管理员不可改名、不可改权限。</summary>
    public async Task<(Role? Role, string? Error)> UpdateAsync(int id, RoleReq req)
    {
        var role = await _db.Roles.FindAsync(id);
        if (role == null) return (null, null);
        if (role.IsSystem) return (null, "超级管理员不可修改");
        var name = req.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "角色名称不能为空");
        if (await _db.Roles.AnyAsync(x => x.Id != id && x.Name == name)) return (null, "已有同名角色");
        role.Name = name;
        role.Remark = req.Remark?.Trim();
        if (req.Sort != 0) role.Sort = req.Sort;
        if (req.DataScope is >= 1 and <= 3) role.DataScope = req.DataScope;
        await _db.SaveChangesAsync();
        await ReplacePermissionsAsync(role.Id, req.Permissions);
        return (role, null);
    }

    /// <summary>删除角色：超级管理员不可删；有用户在用时禁止删（先在账号管理里摘掉）。</summary>
    public async Task<string?> DeleteAsync(int id)
    {
        var role = await _db.Roles.FindAsync(id);
        if (role == null) return "角色不存在";
        if (role.IsSystem) return "超级管理员不可删除";
        var used = await _db.UserRoles.CountAsync(x => x.RoleId == id);
        if (used > 0) return $"该角色还有 {used} 个账号在用，请先在账号管理中调整后再删除";
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(x => x.RoleId == id));
        _db.Roles.Remove(role);
        await _db.SaveChangesAsync();
        return null;
    }

    private async Task ReplacePermissionsAsync(int roleId, string[]? codes)
    {
        var valid = (codes ?? Array.Empty<string>()).Where(Permissions.IsValid).Distinct().ToList();
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(x => x.RoleId == roleId));
        foreach (var code in valid)
            _db.RolePermissions.Add(new RolePermission { RoleId = roleId, Permission = code });
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// 给用户分配角色（整体替换）。校验：角色须存在；至少保留一名启用的超级管理员
    /// （不能把最后一名超级管理员的角色摘掉）。同步旧 Role 字段。
    /// </summary>
    public async Task<string?> AssignUserRolesAsync(int userId, int[]? roleIds)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return "账号不存在";
        var ids = (roleIds ?? Array.Empty<int>()).Distinct().ToList();
        var roles = await _db.Roles.Where(r => ids.Contains(r.Id)).ToListAsync();
        if (roles.Count != ids.Count) return "所选角色不存在";
        var hadSuper = await _db.UserRoles.Where(x => x.UserId == userId)
            .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r).AnyAsync(r => r.IsSystem);
        var willSuper = roles.Any(r => r.IsSystem);
        if (hadSuper && !willSuper && user.IsActive)
        {
            var otherSupers = await _db.UserRoles.Where(x => x.UserId != userId)
                .Join(_db.Roles.Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (ur, r) => ur.UserId)
                .Join(_db.Users.Where(u => u.IsActive), uid => uid, u => u.Id, (uid, u) => uid)
                .Distinct().CountAsync();
            if (otherSupers == 0) return "至少保留一名超级管理员，不能摘掉最后一名超级管理员的角色";
        }
        _db.UserRoles.RemoveRange(_db.UserRoles.Where(x => x.UserId == userId));
        foreach (var rid in ids) _db.UserRoles.Add(new UserRole { UserId = userId, RoleId = rid });
        await _db.SaveChangesAsync();
        await _perm.SyncLegacyRoleAsync(userId);
        await _db.SaveChangesAsync();
        return null;
    }
}
