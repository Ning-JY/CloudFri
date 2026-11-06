using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/members")]
public class MembersController : ControllerBase
{
    private readonly MemberService _svc;
    public MembersController(MemberService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> List(bool includeInactive = false)
        => Ok(await _svc.ListAsync(includeInactive));

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(MemberService.MemberReq req)
    {
        var m = await _svc.CreateAsync(req);
        return Ok(new { m.Id });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, MemberService.MemberReq req)
    {
        var m = await _svc.UpdateAsync(id, req);
        if (m == null) return NotFound();
        return Ok(new { m.Id });
    }

    /// <summary>停用/启用切换（停用后可再启用，成员名单一直可见）。</summary>
    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/toggle-active")]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var m = await _svc.ToggleActiveAsync(id);
        if (m == null) return NotFound();
        return Ok(new { m.Id, m.IsActive });
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Deactivate(int id)
    {
        var m = await _svc.DeactivateAsync(id);
        if (m == null) return NotFound();
        return Ok(new { m.Id });
    }
}

[Authorize]
[ApiController]
[Route("api/departments")]
public class DepartmentsController : ControllerBase
{
    private readonly DepartmentService _svc;
    public DepartmentsController(DepartmentService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> List(bool includeInactive = false)
        => Ok(await _svc.ListAsync(includeInactive));

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(DepartmentService.DepartmentReq req)
    {
        var (d, error) = await _svc.CreateAsync(req);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { d!.Id });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, DepartmentService.DepartmentReq req)
    {
        var (d, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (d == null) return NotFound();
        return Ok(new { d.Id });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/toggle-active")]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var d = await _svc.ToggleActiveAsync(id);
        if (d == null) return NotFound();
        return Ok(new { d.Id, d.IsActive });
    }
}

[Authorize]
[ApiController]
[Route("api/dicts")]
public class DictsController : ControllerBase
{
    private readonly DictService _svc;
    public DictsController(DictService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> List(string? group = null)
        => Ok(await _svc.ListAsync(group));

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(DictService.DictReq req)
    {
        var d = await _svc.CreateAsync(req);
        return Ok(new { d.Id });
    }

    /// <summary>拖动排序：按传入的 ID 顺序重写该组的 Sort（1..n）。</summary>
    [Authorize(Roles = "Admin")]
    [HttpPost("reorder")]
    public async Task<IActionResult> Reorder(DictService.ReorderReq req)
        => Ok(new { count = await _svc.ReorderAsync(req) });

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Deactivate(int id)
    {
        var d = await _svc.DeactivateAsync(id);
        if (d == null) return NotFound();
        return Ok(new { d.Id });
    }
}

[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private readonly UserService _svc;
    public UsersController(UserService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    [HttpPost]
    public async Task<IActionResult> Create(UserService.UserReq req)
    {
        var (u, error) = await _svc.CreateAsync(req);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { u!.Id });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UserService.UserEditReq req)
    {
        var (u, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (u == null) return NotFound();
        return Ok(new { u.Id });
    }

    [HttpPost("{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, UserService.ResetReq req)
    {
        var u = await _svc.ResetPasswordAsync(id, req);
        if (u == null) return NotFound();
        return Ok(new { u.Id });
    }

    [HttpPost("{id:int}/toggle-active")]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var u = await _svc.ToggleActiveAsync(id);
        if (u == null) return NotFound();
        return Ok(new { u.Id, u.IsActive });
    }
}
