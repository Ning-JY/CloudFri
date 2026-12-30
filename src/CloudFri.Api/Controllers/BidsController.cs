using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/bids")]
public class BidsController : ControllerBase
{
    private readonly BidService _svc;
    public BidsController(BidService svc) => _svc = svc;

    [HasPermission("bid:view")]
    [HttpGet]
    public async Task<IActionResult> List(string? q = null, string? status = null, int? year = null, int? ownerId = null, int page = 1, int pageSize = 15)
        => Ok(await _svc.ListAsync(q, status, year, ownerId, page, pageSize));

    [HasPermission("bid:view")]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Detail(int id)
    {
        var detail = await _svc.DetailAsync(id);
        if (detail == null) return NotFound();
        return Ok(detail);
    }

    [HasPermission("bid:create")]
    [HttpPost]
    public async Task<IActionResult> Create(BidService.BidReq req)
    {
        var (b, error) = await _svc.CreateAsync(req, User.DisplayName());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { b!.Id });
    }

    [HasPermission("bid:edit")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, BidService.BidReq req)
    {
        var (b, error) = await _svc.UpdateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        if (b == null) return NotFound();
        return Ok(new { b.Id });
    }

    [HasPermission("bid:delete")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var (b, error) = await _svc.DeleteAsync(id);
        if (error != null) return BadRequest(new { message = error });
        if (b == null) return NotFound();
        return Ok(new { b.Id });
    }

    // ---------- 投标文件：招标文件 / 商务部分 / 技术部分 ----------
    [HasPermission("bid:edit")]
    [HttpPost("{id:int}/files")]
    [RequestSizeLimit(524288000)]
    public async Task<IActionResult> UploadFile(int id, [FromForm] string category, IFormFile file)
    {
        var (f, error) = await _svc.UploadAsync(id, category, file, User.DisplayName());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { f!.Id, f.FileName });
    }

    [HasPermission("bid:view")]
    [HttpGet("{id:int}/files/{fileId:int}/download")]
    public async Task<IActionResult> DownloadFile(int id, int fileId)
    {
        var f = await _svc.GetFileAsync(id, fileId);
        if (f == null || !System.IO.File.Exists(f.StoredPath)) return NotFound();
        return PhysicalFile(f.StoredPath, "application/octet-stream", f.FileName);
    }

    [HasPermission("bid:delete")]
    [HttpDelete("{id:int}/files/{fileId:int}")]
    public async Task<IActionResult> DeleteFile(int id, int fileId)
    {
        if (!await _svc.DeleteFileAsync(id, fileId)) return NotFound();
        return Ok(new { id = fileId });
    }

    // ---------- 中标一键生成项目 ----------
    [HasPermission("bid:edit")]
    [HttpPost("{id:int}/generate-project")]
    public async Task<IActionResult> GenerateProject(int id, BidService.GenerateProjectReq req)
    {
        var (projectId, code, error) = await _svc.GenerateProjectAsync(id, req, User.DisplayName());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { projectId, code });
    }
}
