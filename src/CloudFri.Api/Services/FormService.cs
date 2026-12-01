using System.Text.Json;
using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>流程表单业务：模板读取、记录增删改与编号生成（控制器只做接参/返回）。</summary>
public class FormService
{
    private readonly AppDbContext _db;
    public FormService(AppDbContext db) => _db = db;

    public record RecordReq(int TemplateId, Dictionary<string, JsonElement> Data);
    public record RecordUpdateReq(Dictionary<string, JsonElement> Data);

    public async Task<object> TemplatesAsync()
    {
        return await _db.FormTemplates.Where(x => x.IsActive).OrderBy(x => x.Sort)
            .Select(x => new { x.Id, x.Key, x.Name, x.Code, x.Desc, x.SchemaJson })
            .ToListAsync();
    }

    public async Task<object> RecordsAsync(int? templateId = null, string? q = null, int page = 1, int pageSize = 15)
    {
        var query = _db.FormRecords.AsQueryable();
        if (templateId != null) query = query.Where(x => x.TemplateId == templateId);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.No.Contains(q) || (x.FilledByName != null && x.FilledByName.Contains(q)));
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100000);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new
            {
                r.Id, r.No, r.TemplateId,
                TemplateName = _db.FormTemplates.Where(t => t.Id == r.TemplateId).Select(t => t.Name).FirstOrDefault(),
                TemplateKey = _db.FormTemplates.Where(t => t.Id == r.TemplateId).Select(t => t.Key).FirstOrDefault(),
                r.DataJson, r.FilledByName, r.CreatedAt, r.UpdatedAt
            }).ToListAsync();
        return new { rows, total };
    }

    /// <summary>取某编号前缀下的下一个序号：现有最大序号 + 1（编号补零定宽，字符串最大值即数值最大值）。不能用总数+1：删除留下的缺口会让总数小于最大序号，生成重复编号。</summary>
    private async Task<int> NextRecordSeqAsync(string prefix)
    {
        var maxNo = await _db.FormRecords.Where(x => x.No.StartsWith(prefix))
            .OrderByDescending(x => x.No).Select(x => x.No).FirstOrDefaultAsync();
        return maxNo != null && int.TryParse(maxNo.AsSpan(prefix.Length), out var n) ? n + 1 : 1;
    }

    /// <summary>新建记录：模板不存在时返回错误信息；成功返回生成的记录（含编号）。</summary>
    public async Task<(FormRecord? Rec, string? Error)> CreateAsync(RecordReq req, int? userId)
    {
        var tpl = await _db.FormTemplates.FindAsync(req.TemplateId);
        if (tpl == null) return (null, "模板不存在");
        var year = DateTime.Now.Year;
        var prefix = $"{tpl.Code}-{year}-";
        var byKey = ReadByKey(tpl.SchemaJson);
        string? filledBy = null;
        if (byKey != null && req.Data.TryGetValue(byKey, out var v) && v.ValueKind == JsonValueKind.String)
            filledBy = v.GetString();
        FormRecord rec = null!;
        // 取号口径与 ProjectService 一致（最大序号+1）；落库失败时重新取号重试，最多 5 次
        for (var attempt = 0; ; attempt++)
        {
            rec = new FormRecord
            {
                TemplateId = tpl.Id,
                No = prefix + (await NextRecordSeqAsync(prefix)).ToString("D3"),
                DataJson = JsonSerializer.Serialize(req.Data),
                FilledByName = filledBy,
                CreatedByUserId = userId
            };
            _db.FormRecords.Add(rec);
            try
            {
                await _db.SaveChangesAsync();
                break;
            }
            catch (DbUpdateException) when (attempt < 4)
            {
                _db.Entry(rec).State = EntityState.Detached;
            }
        }
        return (rec, null);
    }

    /// <summary>更新记录：不存在返回 null。</summary>
    public async Task<FormRecord?> UpdateAsync(int id, RecordUpdateReq req)
    {
        var rec = await _db.FormRecords.FindAsync(id);
        if (rec == null) return null;
        rec.DataJson = JsonSerializer.Serialize(req.Data);
        rec.UpdatedAt = DateTime.Now;
        var tpl = await _db.FormTemplates.FindAsync(rec.TemplateId);
        if (tpl != null)
        {
            var byKey = ReadByKey(tpl.SchemaJson);
            if (byKey != null && req.Data.TryGetValue(byKey, out var v) && v.ValueKind == JsonValueKind.String)
                rec.FilledByName = v.GetString();
        }
        await _db.SaveChangesAsync();
        return rec;
    }

    /// <summary>删除记录：不存在返回 null。</summary>
    public async Task<FormRecord?> DeleteAsync(int id)
    {
        var rec = await _db.FormRecords.FindAsync(id);
        if (rec == null) return null;
        _db.FormRecords.Remove(rec);
        await _db.SaveChangesAsync();
        return rec;
    }

    private static string? ReadByKey(string schemaJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            return doc.RootElement.TryGetProperty("byKey", out var bk) ? bk.GetString() : null;
        }
        catch { return null; }
    }
}
