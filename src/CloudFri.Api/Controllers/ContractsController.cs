using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/contracts")]
public class ContractsController : ControllerBase
{
    private readonly ContractService _svc;
    public ContractsController(ContractService svc) => _svc = svc;

    private string CurrentUserName() =>
        User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? "";

    [HasPermission("contract:view")]
    [HttpGet]
    public async Task<IActionResult> List(string? q = null, string? type = null, int page = 1, int pageSize = 15)
        => Ok(await _svc.ListAsync(q, type, page, pageSize));

    /// <summary>合同详情：基本信息 + 附件 + 全部关联项目 + 该合同名下的收款（Receipt.ContractId 标记）。</summary>
    [HasPermission("contract:view")]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Detail(int id)
    {
        var detail = await _svc.DetailAsync(id);
        if (detail == null) return NotFound();
        return Ok(detail);
    }

    [HasPermission("contract:create")]
    [HttpPost]
    public async Task<IActionResult> Create(ContractService.ContractReq req)
    {
        var (c, error) = await _svc.CreateAsync(req, User.DisplayName());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { c!.Id, c.No });
    }

    [HasPermission("contract:edit")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ContractService.ContractReq req)
    {
        var (c, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (c == null) return NotFound();
        return Ok(new { c.Id });
    }

    [HasPermission("contract:delete")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var (c, error) = await _svc.DeleteAsync(id);
        if (error != null) return BadRequest(new { message = error });
        if (c == null) return NotFound();
        return Ok(new { c.Id });
    }

    // ---------- 合同文件（扫描件/电子版）：上传、预览/下载、删除 ----------

    [HasPermission("contract:view")]
    [HttpGet("{id:int}/files")]
    public async Task<IActionResult> Files(int id) => Ok(await _svc.FilesAsync(id));

    [HasPermission("contract:edit")]
    [HttpPost("{id:int}/files")]
    [RequestSizeLimit(300_000_000)]
    public async Task<IActionResult> UploadFile(int id, IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "文件为空" });
        using var stream = file.OpenReadStream();
        var cf = await _svc.SaveFileAsync(id, file.FileName, stream, file.Length, CurrentUserName());
        if (cf == null) return NotFound();
        return Ok(new { cf.Id });
    }

    [HasPermission("contract:view")]
    [HttpGet("{id:int}/files/{fileId:int}/download")]
    public async Task<IActionResult> DownloadFile(int id, int fileId)
    {
        var f = await _svc.GetFileAsync(id, fileId);
        if (f == null || !System.IO.File.Exists(f.StoredPath)) return NotFound();
        return PhysicalFile(f.StoredPath, "application/octet-stream", f.FileName);
    }

    [HasPermission("contract:delete")]
    [HttpDelete("{id:int}/files/{fileId:int}")]
    public async Task<IActionResult> DeleteFile(int id, int fileId)
    {
        var f = await _svc.DeleteFileAsync(id, fileId);
        if (f == null) return NotFound();
        return Ok(new { f.Id });
    }

    [HasPermission("contract:edit")]
    [HttpPost("{id:int}/link")]
    public async Task<IActionResult> Link(int id, ContractService.LinkReq req)
    {
        var (linked, error, missing) = await _svc.LinkAsync(id, req);
        if (missing) return NotFound();
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { ok = linked });
    }

    [HasPermission("contract:edit")]
    [HttpDelete("{id:int}/link/{projectId:int}")]
    public async Task<IActionResult> Unlink(int id, int projectId)
    {
        if (!await _svc.UnlinkAsync(id, projectId)) return NotFound();
        return Ok(new { ok = true });
    }
}

[Authorize]
[ApiController]
[Route("api/fees")]
public class FeesController : ControllerBase
{
    private readonly FeeService _svc;
    public FeesController(FeeService svc) => _svc = svc;

    /// <summary>收费台账：每项目的应收/已收/待收与最近收款。</summary>
    [HasPermission("fee:view")]
    [HttpGet]
    public async Task<IActionResult> Overview(int page = 1, int pageSize = 15) => Ok(await _svc.OverviewAsync(page, pageSize));

    /// <summary>收费台账按合同维度：每合同一行 + 关联项目分摊明细。</summary>
    [HasPermission("fee:view")]
    [HttpGet("by-contract")]
    public async Task<IActionResult> ByContract() => Ok(await _svc.ByContractAsync());

    /// <summary>收款明细多维查看：可按项目、按合同筛选，或按项目名/合同号搜索。</summary>
    [HasPermission("fee:view")]
    [HttpGet("receipts")]
    public async Task<IActionResult> Receipts(int? projectId = null, int? contractId = null, string? q = null, int page = 1, int pageSize = 15)
        => Ok(await _svc.ReceiptsAsync(projectId, contractId, q, page, pageSize));
}
