using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>账号管理（管理员）：建号、编辑、重置密码、启停（控制器只做接参/返回）。</summary>
public class UserService
{
    private readonly AppDbContext _db;
    private readonly PasswordHasher<User> _hasher = new();
    public UserService(AppDbContext db) => _db = db;

    public record UserReq(string UserName, string Password, string DisplayName, string Role, int? MemberId);
    public record UserEditReq(string DisplayName, string Role, int? MemberId);
    public record ResetReq(string Password);

    public async Task<object> ListAsync()
    {
        return await _db.Users.OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.UserName, x.DisplayName, x.Role, x.MemberId, x.IsActive, x.CreatedAt, x.LastLoginAt, x.LastLoginIp })
            .ToListAsync();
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
        return (u, null);
    }

    /// <summary>编辑账号：校验角色合法性、最后一名管理员保护与关联成员存在性。</summary>
    public async Task<(User? User, string? Error)> UpdateAsync(int id, UserEditReq req)
    {
        var u = await _db.Users.FindAsync(id);
        if (u == null) return (null, null);
        if (req.Role != "Admin" && req.Role != "Member")
            return (null, "角色不合法");
        // 至少保留一名启用的管理员，避免把管理员全部降级后无人能进基础设置
        if (u.Role == "Admin" && req.Role != "Admin" && u.IsActive
            && !await _db.Users.AnyAsync(x => x.Id != id && x.Role == "Admin" && x.IsActive))
            return (null, "至少保留一名管理员，不能降级最后一名管理员");
        if (req.MemberId.HasValue && !await _db.Members.AnyAsync(x => x.Id == req.MemberId.Value))
            return (null, "关联成员不存在");
        u.DisplayName = req.DisplayName;
        u.Role = req.Role;
        u.MemberId = req.MemberId;
        await _db.SaveChangesAsync();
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

    /// <summary>启停切换：不存在返回 null。</summary>
    public async Task<User?> ToggleActiveAsync(int id)
    {
        var u = await _db.Users.FindAsync(id);
        if (u == null) return null;
        u.IsActive = !u.IsActive;
        await _db.SaveChangesAsync();
        return u;
    }
}
