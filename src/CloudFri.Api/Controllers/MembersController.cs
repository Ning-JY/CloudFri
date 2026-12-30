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

    [HasPermission("member:view")]
    [HttpGet]
    public async Task<IActionResult> List(bool includeInactive = false)
        => Ok(await _svc.ListAsync(includeInactive));

    /// <summary>人员详情（基本信息 + 部门 + 账号角色）；证件列表走 /members/{id}/certs。</summary>
    [HasPermission("member:view")]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Detail(int id)
    {
        var detail = await _svc.DetailAsync(id);
        if (detail == null) return NotFound();
        return Ok(detail);
    }

    [HasPermission("member:manage")]
    [HttpPost]
    public async Task<IActionResult> Create(MemberService.MemberReq req)
    {
        var m = await _svc.CreateAsync(req);
        return Ok(new { m.Id });
    }

    [HasPermission("member:manage")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, MemberService.MemberReq req)
    {
        var m = await _svc.UpdateAsync(id, req);
        if (m == null) return NotFound();
        return Ok(new { m.Id });
    }

    /// <summary>停用/启用切换（停用后可再启用，成员名单一直可见）。</summary>
    [HasPermission("member:manage")]
    [HttpPost("{id:int}/toggle-active")]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var m = await _svc.ToggleActiveAsync(id);
        if (m == null) return NotFound();
        return Ok(new { m.Id, m.IsActive });
    }

    [HasPermission("member:manage")]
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
[Route("api/members")]
public class MemberCertsController : ControllerBase
{
    private readonly MemberCertService _svc;
    public MemberCertsController(MemberCertService svc) => _svc = svc;

    private string CurrentUserName() =>
        User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? "";

    /// <summary>全员证件汇总（成员名单证件角标用）。</summary>
    [HasPermission("member:view")]
    [HttpGet("cert-summary")]
    public async Task<IActionResult> Summary() => Ok(await _svc.SummaryAsync());

    [HasPermission("member:view")]
    [HttpGet("{memberId:int}/certs")]
    public async Task<IActionResult> List(int memberId) => Ok(await _svc.ListAsync(memberId));

    [HasPermission("member:manage")]
    [HttpPost("{memberId:int}/certs")]
    public async Task<IActionResult> Create(int memberId, MemberCertService.CertReq req)
    {
        var (c, error) = await _svc.CreateAsync(memberId, req);
        if (error != null) return BadRequest(new { message = error });
        if (c == null) return NotFound();
        return Ok(new { c.Id });
    }

    [HasPermission("member:manage")]
    [HttpPut("{memberId:int}/certs/{certId:int}")]
    public async Task<IActionResult> Update(int memberId, int certId, MemberCertService.CertReq req)
    {
        var (c, error) = await _svc.UpdateAsync(memberId, certId, req);
        if (error != null) return BadRequest(new { message = error });
        if (c == null) return NotFound();
        return Ok(new { c.Id });
    }

    [HasPermission("member:manage")]
    [HttpDelete("{memberId:int}/certs/{certId:int}")]
    public async Task<IActionResult> Delete(int memberId, int certId)
    {
        var c = await _svc.DeleteAsync(memberId, certId);
        if (c == null) return NotFound();
        return Ok(new { c.Id });
    }

    // ---------- 扫描件文件（一份证件一份，重传替换，与发票文件同一套路） ----------

    [HasPermission("member:manage")]
    [HttpPost("{memberId:int}/certs/{certId:int}/file")]
    [RequestSizeLimit(50_000_000)]
    public async Task<IActionResult> UploadFile(int memberId, int certId, IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "文件为空" });
        using var stream = file.OpenReadStream();
        var c = await _svc.SaveFileAsync(memberId, certId, file.FileName, stream, file.Length, CurrentUserName());
        if (c == null) return NotFound();
        return Ok(new { c.Id, c.FileName });
    }

    [HasPermission("member:view")]
    [HttpGet("{memberId:int}/certs/{certId:int}/file/download")]
    public async Task<IActionResult> DownloadFile(int memberId, int certId)
    {
        var c = await _svc.GetFileAsync(memberId, certId);
        if (c == null || !System.IO.File.Exists(c.StoredPath)) return NotFound();
        return PhysicalFile(c.StoredPath!, "application/octet-stream", c.FileName ?? "cert");
    }

    [HasPermission("member:manage")]
    [HttpDelete("{memberId:int}/certs/{certId:int}/file")]
    public async Task<IActionResult> DeleteFile(int memberId, int certId)
    {
        var c = await _svc.DeleteFileAsync(memberId, certId);
        if (c == null) return NotFound();
        return Ok(new { c.Id });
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

    [HasPermission("dept:manage")]
    [HttpPost]
    public async Task<IActionResult> Create(DepartmentService.DepartmentReq req)
    {
        var (d, error) = await _svc.CreateAsync(req);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { d!.Id });
    }

    [HasPermission("dept:manage")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, DepartmentService.DepartmentReq req)
    {
        var (d, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (d == null) return NotFound();
        return Ok(new { d.Id });
    }

    [HasPermission("dept:manage")]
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

    [HasPermission("settings:dict")]
    [HttpPost]
    public async Task<IActionResult> Create(DictService.DictReq req)
    {
        var d = await _svc.CreateAsync(req);
        return Ok(new { d.Id });
    }

    /// <summary>拖动排序：按传入的 ID 顺序重写该组的 Sort（1..n）。</summary>
    [HasPermission("settings:dict")]
    [HttpPost("reorder")]
    public async Task<IActionResult> Reorder(DictService.ReorderReq req)
        => Ok(new { count = await _svc.ReorderAsync(req) });

    [HasPermission("settings:dict")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Deactivate(int id)
    {
        var d = await _svc.DeactivateAsync(id);
        if (d == null) return NotFound();
        return Ok(new { d.Id });
    }
}

[ApiController]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private readonly UserService _svc;
    public UsersController(UserService svc) => _svc = svc;

    [HasPermission("user:manage")]
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    [HasPermission("user:manage")]
    [HttpPost]
    public async Task<IActionResult> Create(UserService.UserReq req)
    {
        var (u, error) = await _svc.CreateAsync(req);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { u!.Id });
    }

    [HasPermission("user:manage")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UserService.UserEditReq req)
    {
        var (u, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (u == null) return NotFound();
        return Ok(new { u.Id });
    }

    [HasPermission("user:manage")]
    [HttpPost("{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, UserService.ResetReq req)
    {
        var u = await _svc.ResetPasswordAsync(id, req);
        if (u == null) return NotFound();
        return Ok(new { u.Id });
    }

    [HasPermission("user:manage")]
    [HttpPost("{id:int}/toggle-active")]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var (u, error) = await _svc.ToggleActiveAsync(id);
        if (error != null) return BadRequest(new { message = error });
        if (u == null) return NotFound();
        return Ok(new { u.Id, u.IsActive });
    }
}
