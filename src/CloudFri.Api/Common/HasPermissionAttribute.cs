using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CloudFri.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CloudFri.Api;

/// <summary>
/// 权限拦截（仿 EnterpriseMS 的 HasPermission）：挂在控制器动作上，
/// 当前用户拥有任一所列权限码即放行（多码为“或”关系），否则 403 中文提示。
/// 超级管理员在 PermissionService 里全放行。
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class HasPermissionAttribute : TypeFilterAttribute
{
    public HasPermissionAttribute(params string[] permissions) : base(typeof(PermissionFilter))
    {
        Arguments = new object[] { permissions };
    }
}

/// <summary>同时实现授权过滤器：授权阶段先于模型绑定校验，无权限时稳定返回 403（而不是先报参数 400）。</summary>
public class PermissionFilter : IAsyncAuthorizationFilter, IAsyncActionFilter
{
    private readonly PermissionService _perm;
    private readonly string[] _required;

    public PermissionFilter(PermissionService perm, string[] required)
    {
        _perm = perm;
        _required = required;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var result = await CheckAsync(context.HttpContext);
        if (result != null) context.Result = result;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await CheckAsync(context.HttpContext);
        if (result != null) { context.Result = result; return; }
        await next();
    }

    private async Task<IActionResult?> CheckAsync(HttpContext http)
    {
        var user = http.User;
        var idStr = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!int.TryParse(idStr, out var userId))
            return new ObjectResult(new { message = "未登录或登录已失效" }) { StatusCode = 401 };
        if (!await _perm.HasAnyAsync(userId, _required))
            return new ObjectResult(new { message = "无操作权限，请联系管理员开通" }) { StatusCode = 403 };
        return null;
    }
}
