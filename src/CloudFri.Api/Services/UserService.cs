using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>账号管理（管理员）：建号、编辑、重置密码、启停（控制器只做接参/返回）。</summary>
public class UserService
{
    private readonly AppDbContext _db;
    private readonly RoleService _roles;
    private readonly PasswordHasher<User> _hasher = new();
    public UserService(AppDbContext db, RoleService roles) { _db = db; _roles = roles; }

    /// <summary>Role 为旧字段兼容（Admin/Member）；RoleIds 为新角色多选，传入时以它为准并同步旧字段。</summary>
    public record UserReq(string UserName, string Password, string DisplayName, string Role, int? MemberId, int[]? RoleIds = null);
    public record UserEditReq(string DisplayName, string Role, int? MemberId, int[]? RoleIds = null);
    public record ResetReq(string Password);

    public async Task<object> ListAsync()
    {
        var users = await _db.Users.OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.UserName, x.DisplayName, x.Role, x.MemberId, x.IsActive, x.CreatedAt, x.LastLoginAt, x.LastLoginIp })
            .ToListAsync();
        var userRoles = await _db.UserRoles
            .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Id, r.Name, r.Sort })
            .ToListAsync();
        return users.Select(u => new
        {
            u.Id, u.UserName, u.DisplayName, u.Role, u.MemberId, u.IsActive, u.CreatedAt, u.LastLoginAt, u.LastLoginIp,
            RoleIds = userRoles.Where(x => x.UserId == u.Id).OrderBy(x => x.Sort).Select(x => x.Id).ToArray(),
            Roles = userRoles.Where(x => x.UserId == u.Id).OrderBy(x => x.Sort).Select(x => x.Name).ToArray()
        }).ToList();
    }

    /// <summary>新建账号：用户名已存在时返回错误信息。</summary>
    public async Task<(User? User, string? Error)> CreateAsync(UserReq req)
    {
        if (await _db.Users.AnyAsync(x => x.UserName == req.UserName))
            return (null, "用户名已存在");
        var u = new User { UserName = req.UserName, DisplayName = req.DisplayName, Role = req.Role, MemberId = req.MemberId };
        u.PasswordHash = _hasher.HashPassword(u, req.Password);
        _db.Users.Add(u);
        await _db.SaveChangesAsync();
        // 分配角色：传了 RoleIds 以它为准；没传则按旧 Role 映射预置角色（Admin→超级管理员，否则普通成员）
        var roleIds = req.RoleIds;
        if (roleIds == null)
        {
            var code = req.Role == "Admin" ? "super_admin" : "member";
            var preset = await _db.Roles.FirstOrDefaultAsync(r => r.Code == code);
            roleIds = preset == null ? Array.Empty<int>() : new[] { preset.Id };
        }
        var err = await _roles.AssignUserRolesAsync(u.Id, roleIds);
        if (err != null) return (null, err);
        return (u, null);
    }

    /// <summary>编辑账号：校验角色合法性、最后一名管理员保护与关联成员存在性。</summary>
    public async Task<(User? User, string? Error)> UpdateAsync(int id, UserEditReq req)
    {
        var u = await _db.Users.FindAsync(id);
        if (u == null) return (null, null);
        if (req.MemberId.HasValue && !await _db.Members.AnyAsync(x => x.Id == req.MemberId.Value))
            return (null, "关联成员不存在");
        u.DisplayName = req.DisplayName;
        u.MemberId = req.MemberId;
        await _db.SaveChangesAsync();
        // 分配角色：传了 RoleIds 以它为准（含最后一名超级管理员保护）；没传则按旧 Role 映射
        var roleIds = req.RoleIds;
        if (roleIds == null)
        {
            if (req.Role != "Admin" && req.Role != "Member") return (null, "角色不合法");
            var code = req.Role == "Admin" ? "super_admin" : "member";
            var preset = await _db.Roles.FirstOrDefaultAsync(r => r.Code == code);
            roleIds = preset == null ? Array.Empty<int>() : new[] { preset.Id };
        }
        var err = await _roles.AssignUserRolesAsync(id, roleIds);
        if (err != null) return (null, err);
        return (u, null);
    }

    /// <summary>重置密码：不存在返回 null。</summary>
    public async Task<User?> ResetPasswordAsync(int id, ResetReq req)
    {
        var u = await _db.Users.FindAsync(id);
        if (u == null) return null;
        u.PasswordHash = _hasher.HashPassword(u, req.Password);
        await _db.SaveChangesAsync();
        return u;
    }

    /// <summary>启停切换：不存在返回 null。停用最后一名启用的超级管理员时返回错误。</summary>
    public async Task<(User? User, string? Error)> ToggleActiveAsync(int id)
    {
        var u = await _db.Users.FindAsync(id);
        if (u == null) return (null, null);
        if (u.IsActive)
        {
            var isSuper = await _db.UserRoles.Where(x => x.UserId == id)
                .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r).AnyAsync(r => r.IsSystem);
            if (isSuper)
            {
                var otherSupers = await _db.UserRoles.Where(x => x.UserId != id)
                    .Join(_db.Roles.Where(r => r.IsSystem), ur => ur.RoleId, r => r.Id, (ur, r) => ur.UserId)
                    .Join(_db.Users.Where(x => x.IsActive), uid => uid, x => x.Id, (uid, x) => uid)
                    .Distinct().CountAsync();
                if (otherSupers == 0) return (null, "至少保留一名超级管理员，不能停用最后一名超级管理员");
            }
        }
        u.IsActive = !u.IsActive;
        await _db.SaveChangesAsync();
        return (u, null);
    }
}
