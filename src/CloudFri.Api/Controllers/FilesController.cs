using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/projects/{projectId:int}/files")]
public class FilesController : ControllerBase
{
    private readonly ProjectFileService _svc;
    public FilesController(ProjectFileService svc) => _svc = svc;

    private string CurrentUserName() =>
        User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? "";

    /// <summary>把某个历史版本设为最终版：该版本重新成为当前版本（承接后续上传），其余版本转历史。</summary>
    [HasPermission("project:edit")]
    [HttpPost("sets/{setId:int}/set-final")]
    public async Task<IActionResult> SetFinal(int projectId, int setId)
    {
        var target = await _svc.SetFinalAsync(projectId, setId);
        if (target == null) return NotFound();
        return Ok(new { target.Id, target.Version });
    }

    /// <summary>新增成果版本：当前版本（软件版/文档版/报告）整体转入历史，开启新版本承接后续上传。</summary>
    [HasPermission("project:edit")]
    [HttpPost("new-version")]
    public async Task<IActionResult> NewVersion(int projectId)
    {
        var result = await _svc.NewVersionAsync(projectId, CurrentUserName());
        if (result == null) return NotFound();
        return Ok(new { result.Value.Version, Created = result.Value.Created });
    }

    /// <summary>上传成果文件（软件版/文档版/报告）：同分类版本号自动 +1，旧版转历史。GCFX 自动触发字符串级解析。</summary>
    [HasPermission("project:edit")]
    [HttpPost("deliverables")]
    [RequestSizeLimit(300_000_000)]
    public async Task<IActionResult> UploadDeliverable(int projectId, [FromForm] string category, IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "文件为空" });
        using var stream = file.OpenReadStream();
        var (pf, parseId, filledField, filledAmount, error, projectMissing) =
            await _svc.UploadDeliverableAsync(projectId, category, file.FileName, stream, file.Length, CurrentUserName());
        if (projectMissing) return NotFound();
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { pf!.Id, pf.Version, ParseId = parseId, FilledField = filledField, FilledAmount = filledAmount });
    }

    /// <summary>重新解析已上传的 GCFX/SGCFX（解析器升级后刷新旧解析，或用户重传后手动刷新）。</summary>
    [HasPermission("project:edit")]
    [HttpPost("deliverables/{fileId:int}/reparse")]
    public async Task<IActionResult> Reparse(int projectId, int fileId)
    {
        var (parse, filledField, filledAmount, error, missing) = await _svc.ReparseAsync(projectId, fileId);
        if (missing) return NotFound();
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { parse!.Id, parse.TotalAmount, FilledField = filledField, FilledAmount = filledAmount });
    }

    /// <summary>解析/重新解析项目资料中的 GCFX/SGCFX（与成果文件同一解析器同一落库；资料解析不回填金额）。</summary>
    [HasPermission("project:edit")]
    [HttpPost("docs/{docId:int}/parse")]
    public async Task<IActionResult> ParseDoc(int projectId, int docId)
    {
        var (parse, error, missing) = await _svc.ParseDocAsync(projectId, docId);
        if (missing) return NotFound();
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { parse!.Id, parse.TotalAmount });
    }

    /// <summary>上传项目过程资料（按分类归档，只增不改版）。</summary>
    [HasPermission("project:edit")]
    [HttpPost("docs")]
    [RequestSizeLimit(300_000_000)]
    public async Task<IActionResult> UploadDoc(int projectId, [FromForm] string category, IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "文件为空" });
        using var stream = file.OpenReadStream();
        var (doc, parseId, projectMissing) =
            await _svc.UploadDocAsync(projectId, category, file.FileName, stream, file.Length, CurrentUserName());
        if (projectMissing) return NotFound();
        return Ok(new { doc!.Id, ParseId = parseId });
    }

    [HasPermission("project:view")]
    [HttpGet("deliverables/{fileId:int}/download")]
    public async Task<IActionResult> DownloadDeliverable(int projectId, int fileId)
    {
        var f = await _svc.GetDeliverableAsync(projectId, fileId);
        if (f == null || !System.IO.File.Exists(f.StoredPath)) return NotFound();
        return PhysicalFile(f.StoredPath, "application/octet-stream", f.FileName);
    }

    [HasPermission("project:view")]
    [HttpGet("docs/{docId:int}/download")]
    public async Task<IActionResult> DownloadDoc(int projectId, int docId)
    {
        var d = await _svc.GetDocAsync(projectId, docId);
        if (d == null || !System.IO.File.Exists(d.StoredPath)) return NotFound();
        return PhysicalFile(d.StoredPath, "application/octet-stream", d.FileName);
    }

    [HasPermission("project:delete")]
    [HttpDelete("deliverables/{fileId:int}")]
    public async Task<IActionResult> DeleteDeliverable(int projectId, int fileId)
    {
        var f = await _svc.DeleteDeliverableAsync(projectId, fileId);
        if (f == null) return NotFound();
        return Ok(new { f.Id });
    }

    /// <summary>更改项目资料分类（v1.1）：文件不动，只改归档分类。</summary>
    [HasPermission("project:edit")]
    [HttpPut("docs/{docId:int}/category")]
    public async Task<IActionResult> ChangeDocCategory(int projectId, int docId, ProjectFileService.DocCatReq req)
    {
        var (d, error) = await _svc.ChangeDocCategoryAsync(projectId, docId, req);
        if (error != null) return BadRequest(new { message = error });
        if (d == null) return NotFound();
        return Ok(new { d.Id, d.Category });
    }

    [HasPermission("project:delete")]
    [HttpDelete("docs/{docId:int}")]
    public async Task<IActionResult> DeleteDoc(int projectId, int docId)
    {
        var d = await _svc.DeleteDocAsync(projectId, docId);
        if (d == null) return NotFound();
        return Ok(new { d.Id });
    }
}

[Authorize]
[ApiController]
[Route("api/library")]
public class LibraryController : ControllerBase
{
    private readonly LibraryService _svc;
    public LibraryController(LibraryService svc) => _svc = svc;

    [HasPermission("library:view")]
    [HttpGet]
    public async Task<IActionResult> List(string? category = null, string? q = null, int page = 1, int pageSize = 15)
        => Ok(await _svc.ListAsync(category, q, page, pageSize));

    /// <summary>编辑资料信息（改名/改分类/描述/置顶），文件本身不变。</summary>
    [HasPermission("library:edit")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, LibraryService.LibReq req)
    {
        var d = await _svc.UpdateAsync(id, req);
        if (d == null) return NotFound();
        return Ok(new { d.Id });
    }

    [HasPermission("library:create")]
    [HttpPost]
    [RequestSizeLimit(500_000_000)]
    public async Task<IActionResult> Upload([FromForm] string category, [FromForm] string? name, IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "文件为空" });
        using var stream = file.OpenReadStream();
        var userName = User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? "";
        var doc = await _svc.UploadAsync(category, name, file.FileName, stream, file.Length, userName);
        return Ok(new { doc.Id });
    }

    [HasPermission("library:view")]
    [HttpGet("{id:int}/download")]
    public async Task<IActionResult> Download(int id)
    {
        var d = await _svc.GetAsync(id);
        if (d == null || !System.IO.File.Exists(d.StoredPath)) return NotFound();
        var ext = Path.GetExtension(d.StoredPath);
        return PhysicalFile(d.StoredPath, ContentTypeFor(ext), d.Name + ext, enableRangeProcessing: true);
    }

    [HasPermission("library:delete")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var d = await _svc.DeleteAsync(id);
        if (d == null) return NotFound();
        return Ok(new { d.Id });
    }

    private static string ContentTypeFor(string ext) => ext.ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".txt" => "text/plain",
        _ => "application/octet-stream"
    };
}
