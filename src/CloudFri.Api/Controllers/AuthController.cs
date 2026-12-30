using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _svc;
    private readonly PermissionService _perm;
    private readonly DataScopeService _scope;
    public AuthController(AuthService svc, PermissionService perm, DataScopeService scope) { _svc = svc; _perm = perm; _scope = scope; }

    /// <summary>当前用户摘要（含角色名/角色 Id/权限码集合，前端菜单与按钮显隐用）。</summary>
    private async Task<object> UserSummary(Entities.User user)
    {
        var access = await _perm.GetAccessAsync(user.Id);
        var scope = await _scope.ResolveAsync(user.Id);
        return new
        {
            user.Id, user.UserName, user.DisplayName, user.Role, user.MemberId,
            Roles = access?.RoleNames ?? Array.Empty<string>(),
            RoleIds = access?.RoleIds ?? Array.Empty<int>(),
            Permissions = access?.Permissions ?? Array.Empty<string>(),
            IsSuperAdmin = access?.IsSuperAdmin ?? false,
            // 是否已挂部门；NoDepartment=true 表示因未挂部门看不到业务数据（前端提示用，全部范围角色为 false）
            HasDepartment = await _scope.PrimaryDepartmentOfUserAsync(user.Id) != null,
            NoDepartment = scope.NoDepartment
        };
    }

    // JwtBearer 默认会把 JWT 的 sub 映射为 NameIdentifier，FindFirstValue("sub") 取不到会抛错（改密码 500 的根因）
    private int CurrentUserId() =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    [HttpPost("login")]
    public async Task<IActionResult> Login(AuthService.LoginReq req)
    {
        // 来源 IP：优先反向代理 X-Forwarded-For 的首段
        var xff = Request.Headers["X-Forwarded-For"].FirstOrDefault();
        var ip = !string.IsNullOrWhiteSpace(xff) ? xff.Split(',')[0].Trim() : HttpContext.Connection.RemoteIpAddress?.ToString();
        var (user, token) = await _svc.LoginAsync(req, ip);
        if (user == null) return Unauthorized(new { message = "用户名或密码不正确" });
        return Ok(new { token, user = await UserSummary(user) });
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = await _svc.FindUserAsync(CurrentUserId());
        if (user == null) return Unauthorized();
        return Ok(await UserSummary(user));
    }

    /// <summary>个人中心详情：账号信息 + 关联成员信息（未关联成员时 Member 为 null）。</summary>
    [Authorize]
    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        var profile = await _svc.ProfileAsync(CurrentUserId());
        if (profile == null) return Unauthorized();
        return Ok(profile);
    }

    /// <summary>个人中心自助编辑：显示名 + 关联成员的电话/备注/头像（姓名/性别/部门为组织信息，只读）。</summary>
    [Authorize]
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile(AuthService.ProfileReq req)
    {
        var (profile, error) = await _svc.UpdateProfileAsync(CurrentUserId(), req);
        if (error != null) return BadRequest(new { message = error });
        if (profile == null) return Unauthorized();
        return Ok(profile);
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(AuthService.ChangePwdReq req)
    {
        var (done, error) = await _svc.ChangePasswordAsync(CurrentUserId(), req);
        if (error != null) return BadRequest(new { message = error });
        if (!done) return Unauthorized();
        return Ok(new { message = "密码已修改" });
    }
}
