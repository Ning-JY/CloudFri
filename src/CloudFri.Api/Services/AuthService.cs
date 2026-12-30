using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace CloudFri.Api.Services;

/// <summary>登录与个人中心：密码校验、登录留痕、JWT 签发、资料自助维护（控制器只做接参/返回）。</summary>
public class AuthService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _cfg;
    private readonly PermissionService _perm;
    private readonly DataScopeService _scope;
    private readonly PasswordHasher<User> _hasher = new();

    public AuthService(AppDbContext db, IConfiguration cfg, PermissionService perm, DataScopeService scope) { _db = db; _cfg = cfg; _perm = perm; _scope = scope; }

    public record LoginReq(string UserName, string Password);
    public record ChangePwdReq(string OldPassword, string NewPassword);
    public record ProfileReq(string DisplayName, string? Phone, string? Remark, string? AvatarPath);

    /// <summary>登录：成功返回 (用户, JWT) 并记录登录时间/IP；失败返回 (null, null)。</summary>
    public async Task<(User? User, string? Token)> LoginAsync(LoginReq req, string? clientIp)
    {
        var user = await _db.Users.FirstOrDefaultAsync(x => x.UserName == req.UserName && x.IsActive);
        if (user == null) return (null, null);
        var ok = _hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password)
            is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
        if (!ok) return (null, null);

        // 记录最后登录时间与来源 IP（IP 由控制器从请求头解析后传入）
        user.LastLoginAt = DateTime.Now;
        user.LastLoginIp = clientIp;
        await _db.SaveChangesAsync();

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_cfg["Jwt:Key"] ?? "dev-only-key-change-in-production-0123456789abcdef"));
        var token = new JwtSecurityToken(
            issuer: _cfg["Jwt:Issuer"] ?? "CloudFri",
            audience: _cfg["Jwt:Audience"] ?? "CloudFri",
            claims: new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.UserName),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim("displayName", user.DisplayName)
            },
            expires: DateTime.Now.AddDays(7),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (user, new JwtSecurityTokenHandler().WriteToken(token));
    }

    /// <summary>当前登录用户：不存在返回 null。</summary>
    public async Task<User?> FindUserAsync(int id) => await _db.Users.FindAsync(id);

    /// <summary>个人中心详情：账号信息 + 关联成员信息（未关联成员时 Member 为 null）；用户不存在返回 null。</summary>
    public async Task<object?> ProfileAsync(int id)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return null;
        object? member = null;
        if (user.MemberId is int mid)
        {
            var m = await _db.Members.FindAsync(mid);
            if (m != null)
            {
                var depts = await _db.MemberDepartments.Where(x => x.MemberId == mid)
                    .Join(_db.Departments, md => md.DepartmentId, d => d.Id,
                        (md, d) => new { d.Id, d.Name, d.Sort, d.IsActive, md.IsPrimary })
                    .ToListAsync();
                var ordered = depts.OrderByDescending(x => x.IsPrimary).ThenBy(x => x.Sort).ThenBy(x => x.Id).ToList();
                member = new
                {
                    m.Id, m.Name, m.Gender, m.Phone, m.Remark, m.AvatarPath, m.IsActive,
                    Departments = ordered.Select(d => new { d.Id, d.Name, d.IsActive, d.IsPrimary }).ToList(),
                    Department = ordered.FirstOrDefault(d => d.IsPrimary)?.Name
                };
            }
        }
        var access = await _perm.GetAccessAsync(user.Id);
        return new
        {
            user.Id, user.UserName, user.DisplayName, user.Role, user.MemberId,
            Roles = access?.RoleNames ?? Array.Empty<string>(),
            RoleIds = access?.RoleIds ?? Array.Empty<int>(),
            Permissions = access?.Permissions ?? Array.Empty<string>(),
            IsSuperAdmin = access?.IsSuperAdmin ?? false,
            HasDepartment = await _scope.PrimaryDepartmentOfUserAsync(user.Id) != null,
            NoDepartment = (await _scope.ResolveAsync(user.Id)).NoDepartment,
            user.CreatedAt, user.LastLoginAt, user.LastLoginIp,
            Member = member
        };
    }

    /// <summary>个人中心自助编辑：成功返回最新详情对象；显示名为空时返回错误信息；用户不存在时两者皆空。</summary>
    public async Task<(object? Profile, string? Error)> UpdateProfileAsync(int id, ProfileReq req)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return (null, null);
        var dn = req.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(dn)) return (null, "显示名不能为空");
        user.DisplayName = dn;
        if (user.MemberId is int mid)
        {
            var m = await _db.Members.FindAsync(mid);
            if (m != null)
            {
                m.Phone = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim();
                m.Remark = string.IsNullOrWhiteSpace(req.Remark) ? null : req.Remark.Trim();
                m.AvatarPath = string.IsNullOrWhiteSpace(req.AvatarPath) ? null : req.AvatarPath.Trim();
            }
        }
        await _db.SaveChangesAsync();
        return (await ProfileAsync(id), null);
    }

    /// <summary>改密码：用户不存在返回 (false, null)；校验失败返回错误信息；成功返回 (true, null)。</summary>
    public async Task<(bool Done, string? Error)> ChangePasswordAsync(int id, ChangePwdReq req)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return (false, null);
        var ok = _hasher.VerifyHashedPassword(user, user.PasswordHash, req.OldPassword)
            is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
        if (!ok) return (false, "原密码不正确");
        if (string.IsNullOrWhiteSpace(req.NewPassword) || req.NewPassword.Length < 6)
            return (false, "新密码至少 6 位");
        user.PasswordHash = _hasher.HashPassword(user, req.NewPassword);
        await _db.SaveChangesAsync();
        return (true, null);
    }
}
