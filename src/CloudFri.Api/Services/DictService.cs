using CloudFri.Api.Data;
using CloudFri.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CloudFri.Api.Services;

/// <summary>字典项维护：全站下拉/枚举的动态来源（控制器只做接参/返回）。</summary>
public class DictService
{
    private readonly AppDbContext _db;
    public DictService(AppDbContext db) => _db = db;

    public record DictReq(string Group, string Name, int Sort);
    public record ReorderReq(string Group, int[] Ids);

    public async Task<object> ListAsync(string? group = null)
    {
        var q = _db.DictItems.Where(x => x.IsActive);
        if (!string.IsNullOrEmpty(group)) q = q.Where(x => x.Group == group);
        return await q.OrderBy(x => x.Group).ThenBy(x => x.Sort)
            .Select(x => new { x.Id, x.Group, x.Name, x.Sort }).ToListAsync();
    }

    public async Task<DictItem> CreateAsync(DictReq req)
    {
        var d = new DictItem { Group = req.Group, Name = req.Name, Sort = req.Sort };
        _db.DictItems.Add(d);
        await _db.SaveChangesAsync();
        return d;
    }

    /// <summary>拖动排序：按传入的 ID 顺序重写该组的 Sort（1..n），返回实际命中的条数。</summary>
    public async Task<int> ReorderAsync(ReorderReq req)
    {
        var items = await _db.DictItems.Where(x => x.Group == req.Group && req.Ids.Contains(x.Id)).ToListAsync();
        for (int i = 0; i < req.Ids.Length; i++)
        {
            var d = items.FirstOrDefault(x => x.Id == req.Ids[i]);
            if (d != null) d.Sort = i + 1;
        }
        await _db.SaveChangesAsync();
        return items.Count;
    }

    /// <summary>停用字典项：不存在返回 null。</summary>
    public async Task<DictItem?> DeactivateAsync(int id)
    {
        var d = await _db.DictItems.FindAsync(id);
        if (d == null) return null;
        d.IsActive = false;
        await _db.SaveChangesAsync();
        return d;
    }
}
