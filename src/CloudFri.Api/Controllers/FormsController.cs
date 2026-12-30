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

    [HasPermission("form:view")]
    [HttpGet("records")]
    public async Task<IActionResult> Records(int? templateId = null, string? q = null, int page = 1, int pageSize = 15)
        => Ok(await _svc.RecordsAsync(templateId, q, page, pageSize));

    [HasPermission("form:create")]
    [HttpPost("records")]
    public async Task<IActionResult> Create(FormService.RecordReq req)
    {
        var userId = int.TryParse(User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value, out var uid) ? uid : (int?)null;
        var (rec, error) = await _svc.CreateAsync(req, userId);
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
