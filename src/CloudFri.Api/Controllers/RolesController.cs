using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

/// <summary>角色权限管理（设置-角色权限页；账号编辑里分配角色也读这里的角色列表）。</summary>
[Authorize]
[ApiController]
[Route("api/roles")]
public class RolesController : ControllerBase
{
    private readonly RoleService _svc;
    public RolesController(RoleService svc) => _svc = svc;

    /// <summary>角色列表：角色管理或账号管理权限均可读（账号编辑下拉要用）。</summary>
    [HasPermission("role:manage", "user:manage")]
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    /// <summary>权限码目录（分组 + 中文名），前端勾选树用。</summary>
    [HasPermission("role:manage")]
    [HttpGet("permissions")]
    public IActionResult Permissions() => Ok(_svc.Catalog());

    [HasPermission("role:manage")]
    [HttpPost]
    public async Task<IActionResult> Create(RoleService.RoleReq req)
    {
        var (role, error) = await _svc.CreateAsync(req);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { role!.Id });
    }

    [HasPermission("role:manage")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, RoleService.RoleReq req)
    {
        var (role, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (role == null) return NotFound();
        return Ok(new { role.Id });
    }

    [HasPermission("role:manage")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var error = await _svc.DeleteAsync(id);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { id });
    }
}
