using CloudFri.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CloudFri.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/forms")]
public class FormsController : ControllerBase
{
    private readonly FormService _svc;
    public FormsController(FormService svc) => _svc = svc;

    [HasPermission("form:view")]
    [HttpGet("templates")]
    public async Task<IActionResult> Templates() => Ok(await _svc.TemplatesAsync());

    /// <summary>模板管理列表（含停用）。</summary>
    [HasPermission("form:template")]
    [HttpGet("templates/all")]
    public async Task<IActionResult> TemplatesAll() => Ok(await _svc.TemplatesAsync(includeInactive: true));

    /// <summary>上传 .docx/.xlsx 新建模板（不带 templateId）或给现有同类模板发新版本（带 templateId）。</summary>
    [HasPermission("form:template")]
    [HttpPost("templates/upload")]
    [RequestSizeLimit(30_000_000)]
    public async Task<IActionResult> UploadTemplate([FromForm] int? templateId, [FromForm] string? name,
        [FromForm] string? code, [FromForm] string? desc, IFormFile file)
    {
        if (file == null) return BadRequest(new { message = "请选择要上传的 .docx / .xlsx 模板文件" });
        var (id, error, note) = await _svc.UploadTemplateAsync(templateId, name, code, desc, file, User.UserId());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { id, note });
    }

    /// <summary>在线设计新建模板（不带 templateId）或给现有设计模板发布新版本（带 templateId）。</summary>
    [HasPermission("form:template")]
    [HttpPost("templates/design")]
    public async Task<IActionResult> SaveDesign(FormService.DesignTemplateReq req)
    {
        var (id, error) = await _svc.SaveDesignTemplateAsync(req, User.UserId());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { id });
    }

    /// <summary>把 Word/Excel 模板复制为在线设计版。</summary>
    [HasPermission("form:template")]
    [HttpPost("templates/{id:int}/copy-as-design")]
    public async Task<IActionResult> CopyAsDesign(int id)
    {
        var (newId, error) = await _svc.CopyAsDesignAsync(id, User.UserId());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { id = newId });
    }

    [HasPermission("form:template")]
    [HttpPut("templates/{id:int}")]
    public async Task<IActionResult> UpdateTemplate(int id, FormService.TemplateMetaReq req)
    {
        var error = await _svc.UpdateTemplateAsync(id, req);
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { id });
    }

    [HasPermission("form:template")]
    [HttpPost("templates/{id:int}/active")]
    public async Task<IActionResult> SetActive(int id, [FromBody] ActiveReq req)
        => await _svc.SetTemplateActiveAsync(id, req.Active) ? Ok(new { id }) : NotFound();

    public record ActiveReq(bool Active);

    [HasPermission("form:template")]
    [HttpPost("templates/{id:int}/copy")]
    public async Task<IActionResult> CopyTemplate(int id)
    {
        var newId = await _svc.CopyTemplateAsync(id, User.UserId());
        return newId == null ? NotFound() : Ok(new { id = newId });
    }

    /// <summary>填写自动带入信息（姓名/部门/日期）。</summary>
    [HasPermission("form:view")]
    [HttpGet("fill-context")]
    public async Task<IActionResult> FillContext() => Ok(await _svc.FillContextAsync(User.UserId()));

    [HasPermission("form:view")]
    [HttpGet("records")]
    public async Task<IActionResult> Records(int? templateId = null, string? q = null,
        string? from = null, string? to = null, string? filledBy = null, int page = 1, int pageSize = 15)
        => Ok(await _svc.RecordsAsync(templateId, q, from, to, filledBy, page, pageSize));

    [HasPermission("form:view")]
    [HttpGet("records/{id:int}")]
    public async Task<IActionResult> RecordDetail(int id)
    {
        var rec = await _svc.RecordDetailAsync(id);
        return rec == null ? NotFound() : Ok(rec);
    }

    [HasPermission("form:view")]
    [HttpGet("records/{id:int}/download")]
    public async Task<IActionResult> Download(int id)
    {
        var (bytes, fileName, error) = await _svc.DownloadDocxAsync(id);
        if (error != null) return BadRequest(new { message = error });
        var contentType = fileName!.EndsWith(".xlsx")
            ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            : "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        return File(bytes!, contentType, fileName);
    }

    [HasPermission("form:create")]
    [HttpPost("records")]
    public async Task<IActionResult> Create(FormService.RecordReq req)
    {
        var (rec, error) = await _svc.CreateAsync(req, User.UserId());
        if (error != null) return BadRequest(new { message = error });
        return Ok(new { rec!.Id, rec.No });
    }

    [HasPermission("form:edit")]
    [HttpPut("records/{id:int}")]
    public async Task<IActionResult> Update(int id, FormService.RecordUpdateReq req)
    {
        var rec = await _svc.UpdateAsync(id, req);
        if (rec == null) return NotFound();
        return Ok(new { rec.Id });
    }

    [HasPermission("form:delete")]
    [HttpDelete("records/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var rec = await _svc.DeleteAsync(id);
        if (rec == null) return NotFound();
        return Ok(new { rec.Id });
    }
}

[Authorize]
[ApiController]
[Route("api/stats")]
public class StatsController : ControllerBase
{
    private readonly StatsService _svc;
    public StatsController(StatsService svc) => _svc = svc;

    /// <summary>工作台与统计页聚合数据。</summary>
    [HasPermission("stats:view")]
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard() => Ok(await _svc.DashboardAsync());
}
