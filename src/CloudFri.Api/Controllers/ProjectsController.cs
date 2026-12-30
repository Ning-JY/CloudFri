using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/projects")]
public class ProjectsController : ControllerBase
{
    private readonly ProjectService _svc;
    public ProjectsController(ProjectService svc) => _svc = svc;

    [HasPermission("project:view")]
    [HttpGet]
    public async Task<IActionResult> List(string? q = null, string? status = null, string? bizType = null, int? ownerId = null, int? year = null, int page = 1, int pageSize = 15, string? professionalType = null)
        => Ok(await _svc.ListAsync(q, status, bizType, ownerId, year, page, pageSize, professionalType));

    [HasPermission("project:view")]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Detail(int id)
    {
        var detail = await _svc.DetailAsync(id);
        if (detail == null) return NotFound();
        return Ok(detail);
    }

    [HasPermission("project:create")]
    [HttpPost]
    public async Task<IActionResult> Create(ProjectService.ProjectReq req)
    {
        var (p, error) = await _svc.CreateAsync(req, User.DisplayName());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { p!.Id, p.Code });
    }

    [HasPermission("project:edit")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ProjectService.ProjectReq req)
    {
        var (p, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (p == null) return NotFound();
        return Ok(new { p.Id });
    }

    /// <summary>获取报告编号：按 ZJ-年份-序号 自动取号并落库，返回新编号。</summary>
    [HasPermission("project:edit")]
    [HttpPost("{id:int}/report-no")]
    public async Task<IActionResult> AssignReportNo(int id)
    {
        var no = await _svc.AssignReportNoAsync(id);
        if (no == null) return NotFound();
        return Ok(new { reportNo = no });
    }

    [HasPermission("project:delete")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await _svc.DeleteAsync(id);
        if (p == null) return NotFound();
        return Ok(new { p.Id });
    }

    /// <summary>整体替换项目团队（角色 + 职责 + 占比）。</summary>
    [HasPermission("project:edit")]
    [HttpPut("{id:int}/team")]
    public async Task<IActionResult> SetTeam(int id, List<ProjectService.TeamItem> items)
    {
        if (!await _svc.SetTeamAsync(id, items)) return NotFound();
        return Ok(new { count = items.Count });
    }

    /// <summary>整体替换项目用章情况（人员 + 用章类型 + 用章角色，与团队分工分开维护）。</summary>
    [HasPermission("project:edit")]
    [HttpPut("{id:int}/seals")]
    public async Task<IActionResult> SetSeals(int id, List<ProjectService.SealItem> items)
    {
        if (!await _svc.SetSealsAsync(id, items)) return NotFound();
        return Ok(new { count = items.Count });
    }
}

[Authorize]
[ApiController]
[Route("api/projects/{projectId:int}/receipts")]
public class ReceiptsController : ControllerBase
{
    private readonly ReceiptService _svc;
    public ReceiptsController(ReceiptService svc) => _svc = svc;

    /// <summary>新增开票：登记一张发票（Date=开票日期），此时 IsReceived=false，钱还没到账。</summary>
    [HasPermission("fee:create")]
    [HttpPost]
    public async Task<IActionResult> Create(int projectId, ReceiptService.ReceiptReq req)
    {
        var (r, error, projectMissing) = await _svc.CreateAsync(projectId, req);
        if (projectMissing) return NotFound();
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { r!.Id });
    }

    /// <summary>编辑开票记录：改开票日期/金额/发票号/所属合同/方式/经办人/备注，以及收款状态与到账日期（收费台账与项目详情共用）。</summary>
    [HasPermission("fee:edit")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int projectId, int id, ReceiptService.ReceiptEditReq req)
    {
        var (r, error) = await _svc.UpdateAsync(projectId, id, req);
        if (error != null) return BadRequest(new { message = error });
        if (r == null) return NotFound();
        return Ok(new { r.Id });
    }

    /// <summary>确认收款：把一张已开票记录置为已到账（仿 EnterpriseMS 的 Received 动作）。</summary>
    [HasPermission("fee:confirm")]
    [HttpPost("{id:int}/confirm")]
    public async Task<IActionResult> Confirm(int projectId, int id, ReceiptService.ConfirmReq req)
    {
        var r = await _svc.ConfirmAsync(projectId, id, req);
        if (r == null) return NotFound();
        return Ok(new { r.Id, r.IsReceived, r.ReceivedDate });
    }

    [HasPermission("fee:delete")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int projectId, int id)
    {
        var r = await _svc.DeleteAsync(projectId, id);
        if (r == null) return NotFound();
        return Ok(new { r.Id });
    }

    // ---------- 发票文件（挂开票记录：一份，重传替换） ----------

    [HasPermission("fee:edit")]
    [HttpPost("{id:int}/invoice")]
    [RequestSizeLimit(50_000_000)]
    public async Task<IActionResult> UploadInvoice(int projectId, int id, IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "文件为空" });
        using var stream = file.OpenReadStream();
        var r = await _svc.SaveInvoiceAsync(projectId, id, file.FileName, stream, file.Length);
        if (r == null) return NotFound();
        return Ok(new { r.Id, r.InvoiceFileName });
    }

    [HasPermission("fee:view")]
    [HttpGet("{id:int}/invoice/download")]
    public async Task<IActionResult> DownloadInvoice(int projectId, int id)
    {
        var r = await _svc.GetInvoiceAsync(projectId, id);
        if (r == null || !System.IO.File.Exists(r.InvoiceStoredPath)) return NotFound();
        return PhysicalFile(r.InvoiceStoredPath!, "application/octet-stream", r.InvoiceFileName ?? "invoice");
    }

    [HasPermission("fee:delete")]
    [HttpDelete("{id:int}/invoice")]
    public async Task<IActionResult> DeleteInvoice(int projectId, int id)
    {
        var r = await _svc.DeleteInvoiceAsync(projectId, id);
        if (r == null) return NotFound();
        return Ok(new { r.Id });
    }
}
