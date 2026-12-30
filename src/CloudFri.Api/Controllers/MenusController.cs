using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

/// <summary>菜单表：侧栏菜单树（按权限过滤）+ 设置-菜单管理（menu:manage）。</summary>
[Authorize]
[ApiController]
[Route("api/menus")]
public class MenusController : ControllerBase
{
    private readonly MenuService _svc;
    public MenusController(MenuService svc) => _svc = svc;

    /// <summary>当前用户可见菜单树（登录即可读，服务端按权限码与显隐过滤）。</summary>
    [HttpGet("tree")]
    public async Task<IActionResult> Tree() => Ok(await _svc.TreeAsync(User.UserId()));

    /// <summary>全部菜单（含隐藏，菜单管理页用）。</summary>
    [HasPermission("menu:manage")]
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    /// <summary>新增目录分组。</summary>
    [HasPermission("menu:manage")]
    [HttpPost]
    public async Task<IActionResult> Create(MenuService.MenuReq req)
    {
        var (m, error) = await _svc.CreateDirectoryAsync(req);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { m!.Id });
    }

    [HasPermission("menu:manage")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, MenuService.MenuReq req)
    {
        var (m, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (m == null) return NotFound();
        return Ok(new { m.Id });
    }

    [HasPermission("menu:manage")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var error = await _svc.DeleteAsync(id);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { id });
    }
}
