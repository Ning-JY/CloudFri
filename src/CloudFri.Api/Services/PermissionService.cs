using CloudFri.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>
/// 当前用户权限解析：用户多角色权限取并集；超级管理员（IsSystem 角色或旧 Role=Admin）全放行。
/// 旧 Role 字段保留兼容：种子把 Admin 映射超级管理员、Member 映射普通成员；
/// 之后分配角色时同步维护（挂超级管理员 → Admin，否则 Member）。
/// </summary>
public class PermissionService
{
    private readonly AppDbContext _db;
    public PermissionService(AppDbContext db) => _db = db;

    public record UserAccess(bool IsSuperAdmin, string[] RoleNames, int[] RoleIds, string[] Permissions);

    public async Task<UserAccess?> GetAccessAsync(int userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null || !user.IsActive) return null;
        var roles = await _db.UserRoles.Where(x => x.UserId == userId)
            .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r)
            .OrderBy(r => r.Sort).ThenBy(r => r.Id).ToListAsync();
        var isSuper = user.Role == "Admin" || roles.Any(r => r.IsSystem);
        string[] perms;
        if (isSuper)
        {
            perms = Permissions.AllCodes;
        }
        else
        {
            var roleIds = roles.Select(r => r.Id).ToList();
            perms = await _db.RolePermissions.Where(x => roleIds.Contains(x.RoleId))
                .Select(x => x.Permission).Distinct().ToArrayAsync();
            // 只保留目录内仍存在的权限码（目录调整后旧码自动失效）
            perms = perms.Where(Permissions.IsValid).ToArray();
        }
        return new UserAccess(isSuper, roles.Select(r => r.Name).ToArray(), roles.Select(r => r.Id).ToArray(), perms);
    }

    public async Task<bool> HasAnyAsync(int userId, string[] required)
    {
        var access = await GetAccessAsync(userId);
        if (access == null) return false;
        if (access.IsSuperAdmin) return true;
        return required.Any(access.Permissions.Contains);
    }

    /// <summary>同步旧 Role 字段：挂了超级管理员为 Admin，否则 Member（JWT 旧 claim 与存量逻辑兼容）。</summary>
    public async Task SyncLegacyRoleAsync(int userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return;
        var isSuper = await _db.UserRoles.Where(x => x.UserId == userId)
            .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r)
            .AnyAsync(r => r.IsSystem);
        user.Role = isSuper ? "Admin" : "Member";
    }
}
